using System.Diagnostics;
using Elsfk.Core;
using Elsfk.Core.Scores;
using Elsfk.TestSupport;
using Microsoft.Data.Sqlite;
using Xunit;
using Xunit.Abstractions;

namespace Elsfk.Data.Tests;

/// <summary>SQLite 持久化、排序、异常分类、损坏恢复、并发与性能测试。</summary>
public class SqliteScoreRepositoryTests : IDisposable
{
    private readonly TestDirectory _directory = new();
    private readonly ITestOutputHelper _output;

    public SqliteScoreRepositoryTests(ITestOutputHelper output)
    {
        _output = output;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _directory.Dispose();
    }

    private string DatabasePath => _directory.File("scores.db");

    [Fact]
    public void EnsureCreated_IsIdempotent_AndPersistsAcrossInstances()
    {
        var first = new SqliteScoreRepository(DatabasePath);
        first.EnsureCreated();
        first.EnsureCreated();

        long id = first.Add(new GameRecord
        {
            PlayerName = "张三",
            Score = 1234,
            Level = 4,
            Lines = 23,
            DurationSeconds = 321,
            PlayedAt = new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.FromHours(8))
        });
        Assert.True(id > 0);

        var second = new SqliteScoreRepository(DatabasePath);
        var top = second.GetTop(10);

        var record = Assert.Single(top);
        Assert.Equal("张三", record.PlayerName);
        Assert.Equal(1234, record.Score);
        Assert.Equal(4, record.Level);
        Assert.Equal(23, record.Lines);
        Assert.Equal(321, record.DurationSeconds);
        Assert.Equal(TimeSpan.Zero, record.PlayedAt.Offset); // 统一按 UTC 存储
    }

    [Fact]
    public void GetTop_OrdersByScoreThenPlayedAtThenId()
    {
        var repository = new SqliteScoreRepository(DatabasePath);
        repository.EnsureCreated();
        var time = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        repository.Add(new GameRecord { PlayerName = "low", Score = 100, PlayedAt = time });
        repository.Add(new GameRecord { PlayerName = "late-tie", Score = 500, PlayedAt = time.AddMinutes(2) });
        repository.Add(new GameRecord { PlayerName = "early-tie", Score = 500, PlayedAt = time.AddMinutes(1) });
        repository.Add(new GameRecord { PlayerName = "top", Score = 900, PlayedAt = time.AddMinutes(3) });

        var top = repository.GetTop(10);

        Assert.Equal(new[] { "top", "early-tie", "late-tie", "low" },
            top.Select(record => record.PlayerName).ToArray());
    }

    [Fact]
    public void GetTop_ClampsCountToSafeRange()
    {
        var repository = new SqliteScoreRepository(DatabasePath);
        repository.EnsureCreated();
        for (int i = 0; i < 5; i++)
            repository.Add(new GameRecord { PlayerName = $"P{i}", Score = i * 100 });

        Assert.Empty(repository.GetTop(0));
        Assert.Empty(repository.GetTop(-1));
        Assert.Equal(2, repository.GetTop(2).Count);
        Assert.Equal(5, repository.GetTop(10_000).Count);
    }

    [Fact]
    public void Add_NormalizesInvalidValuesInsteadOfThrowing()
    {
        var repository = new SqliteScoreRepository(DatabasePath);
        repository.EnsureCreated();

        long id = repository.Add(new GameRecord
        {
            PlayerName = "   ",
            Score = -100,
            Level = 0,
            Lines = -1,
            DurationSeconds = -2,
            PlayedAt = default
        });

        var record = Assert.Single(repository.GetTop(10));
        Assert.Equal(id, record.Id);
        Assert.Equal("Player", record.PlayerName);
        Assert.Equal(0, record.Score);
        Assert.Equal(1, record.Level);
        Assert.Equal(0, record.Lines);
        Assert.Equal(0, record.DurationSeconds);
        Assert.NotEqual(default, record.PlayedAt);
    }

    [Fact]
    public void CountAndGetBestScore_ReflectAllRecords()
    {
        var repository = new SqliteScoreRepository(DatabasePath);
        repository.EnsureCreated();
        Assert.Equal(0, repository.Count());
        Assert.Equal(0, repository.GetBestScore());

        repository.Add(new GameRecord { Score = 400 });
        repository.Add(new GameRecord { Score = 900 });
        repository.Add(new GameRecord { Score = 100 });

        Assert.Equal(3, repository.Count());
        Assert.Equal(900, repository.GetBestScore());
    }

    [Fact]
    public void CorruptDatabase_IsQuarantinedAndRecreated()
    {
        File.WriteAllText(DatabasePath, "this is definitely not a sqlite database");

        var repository = new SqliteScoreRepository(DatabasePath);
        repository.EnsureCreated();

        Assert.NotNull(repository.DiagnosticMessage);
        Assert.Contains("损坏", repository.DiagnosticMessage);
        Assert.NotEmpty(Directory.GetFiles(_directory.DirectoryPath, "scores.db.corrupt-*"));

        repository.Add(new GameRecord { PlayerName = "after-recovery", Score = 600 });
        Assert.Equal(1, repository.Count());
        Assert.Equal(600, repository.GetBestScore());
    }

    [Fact]
    public void FutureSchemaVersion_IsRejected()
    {
        var repository = new SqliteScoreRepository(DatabasePath);
        repository.EnsureCreated();

        using (var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 99;";
            command.ExecuteNonQuery();
        }

        var reopened = new SqliteScoreRepository(DatabasePath);
        var exception = Assert.Throws<ScoreStorageException>(() => reopened.EnsureCreated());
        Assert.Equal(ScoreStorageFailure.InvalidData, exception.Failure);
    }

    [Fact]
    public void BusyDatabase_ReportsBusy_ThenRecoversAfterLockIsReleased()
    {
        var repository = new SqliteScoreRepository(DatabasePath, new SqliteScoreRepositoryOptions
        {
            BusyTimeoutMilliseconds = 100,
            MaxBusyRetries = 0,
            RetryDelayMilliseconds = 10
        });
        repository.EnsureCreated();

        using var locker = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        locker.Open();
        using (var begin = locker.CreateCommand())
        {
            begin.CommandText = "BEGIN EXCLUSIVE;";
            begin.ExecuteNonQuery();
        }

        var exception = Assert.Throws<ScoreStorageException>(
            () => repository.Add(new GameRecord { PlayerName = "blocked", Score = 100 }));
        Assert.Equal(ScoreStorageFailure.Busy, exception.Failure);

        using (var commit = locker.CreateCommand())
        {
            commit.CommandText = "COMMIT;";
            commit.ExecuteNonQuery();
        }

        repository.Add(new GameRecord { PlayerName = "after-lock", Score = 200 });
        Assert.Equal(1, repository.Count());
    }

    [Fact]
    public async Task ConcurrentWriters_AllRecordsArePersisted()
    {
        var repository = new SqliteScoreRepository(DatabasePath, new SqliteScoreRepositoryOptions
        {
            BusyTimeoutMilliseconds = 5_000,
            MaxBusyRetries = 3
        });
        repository.EnsureCreated();

        var tasks = Enumerable.Range(0, 24).Select(index => Task.Run(() =>
            repository.Add(new GameRecord { PlayerName = $"P{index}", Score = index * 10 })));
        await Task.WhenAll(tasks);

        Assert.Equal(24, repository.Count());
        Assert.Equal(230, repository.GetBestScore());
    }

    [Fact]
    public void InvalidPath_MapsToFriendlyStorageException()
    {
        string asDirectory = _directory.File("a-directory");
        Directory.CreateDirectory(asDirectory);

        var repository = new SqliteScoreRepository(asDirectory);
        var exception = Assert.Throws<ScoreStorageException>(() => repository.EnsureCreated());

        Assert.Contains(exception.Failure,
            new[] { ScoreStorageFailure.Unavailable, ScoreStorageFailure.ReadOnly });
    }

    [Fact]
    public void ScoreService_WithSqlite_PersistsAcrossServiceRestart()
    {
        string xmlPath = _directory.File("highscore.xml");

        var first = new ScoreService(new HighScoreStore(xmlPath), new SqliteScoreRepository(DatabasePath));
        var submission = first.Submit(new GameRecord
        {
            PlayerName = "integration",
            Score = 800,
            Level = 3,
            Lines = 21
        });

        Assert.True(submission.DatabaseSaved);
        Assert.True(submission.IsNewHighScore);

        // 模拟程序重启：新的仓储、新的 XML 存储，只共享磁盘文件。
        var second = new ScoreService(new HighScoreStore(xmlPath), new SqliteScoreRepository(DatabasePath));

        Assert.True(second.StorageStatus.IsAvailable);
        Assert.Equal(800, second.HighScore);
        var record = Assert.Single(second.GetLeaderboard(10));
        Assert.Equal("integration", record.PlayerName);
        Assert.Equal(800, record.Score);
    }

    [Fact]
    public void Performance_Insert200AndQuery100_StaysWithinBudget()
    {
        var repository = new SqliteScoreRepository(DatabasePath, new SqliteScoreRepositoryOptions
        {
            BusyTimeoutMilliseconds = 5_000
        });
        repository.EnsureCreated();

        var insertWatch = Stopwatch.StartNew();
        for (int i = 0; i < 200; i++)
        {
            repository.Add(new GameRecord
            {
                PlayerName = "benchmark",
                Score = i * 10,
                Level = 1 + i / 10,
                Lines = i,
                DurationSeconds = i * 3
            });
        }
        insertWatch.Stop();

        var queryWatch = Stopwatch.StartNew();
        for (int i = 0; i < 100; i++)
            _ = repository.GetTop(10);
        queryWatch.Stop();

        // WAL 模式下新数据可能还在 -wal 文件里；先 checkpoint 再分别统计主库和 WAL，
        // 避免报告里出现“200 条记录只有 4KB”的误导数字。
        SqliteConnection.ClearAllPools();
        using (var checkpoint = new SqliteConnection($"Data Source={DatabasePath};Pooling=False"))
        {
            checkpoint.Open();
            using var command = checkpoint.CreateCommand();
            command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            command.ExecuteNonQuery();
        }

        long mainSize = new FileInfo(DatabasePath).Length;
        long walSize = File.Exists(DatabasePath + "-wal") ? new FileInfo(DatabasePath + "-wal").Length : 0;
        _output.WriteLine(
            $"200 inserts: {insertWatch.Elapsed.TotalMilliseconds:F1} ms; " +
            $"100 leaderboard queries: {queryWatch.Elapsed.TotalMilliseconds:F1} ms; " +
            $"db: {mainSize / 1024.0:F1} KB; wal: {walSize / 1024.0:F1} KB");

        Assert.Equal(200, repository.Count());
        Assert.True(insertWatch.Elapsed < TimeSpan.FromSeconds(10), "200 次插入耗时过长");
        Assert.True(queryWatch.Elapsed < TimeSpan.FromSeconds(3), "100 次排行榜查询耗时过长");
    }
}
