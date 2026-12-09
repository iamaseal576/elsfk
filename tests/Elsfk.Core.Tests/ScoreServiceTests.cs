using Elsfk.Core;
using Elsfk.Core.Scores;
using Elsfk.TestSupport;
using Xunit;

namespace Elsfk.Core.Tests;

/// <summary>成绩应用服务与降级逻辑测试。</summary>
public class ScoreServiceTests : IDisposable
{
    private readonly TestDirectory _directory = new();
    private readonly string _xmlPath;

    public ScoreServiceTests()
    {
        _xmlPath = _directory.File("highscore.xml");
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Submit_NewHighScore_UpdatesXmlAndMemory()
    {
        var service = new ScoreService(new HighScoreStore(_xmlPath), new InMemoryScoreRepository());

        var result = service.Submit(new GameRecord
        {
            PlayerName = "Alice",
            Score = 300,
            Level = 2,
            Lines = 3,
            DurationSeconds = 45
        });

        Assert.True(result.IsNewHighScore);
        Assert.True(result.XmlSaved);
        Assert.True(result.DatabaseSaved);
        Assert.Equal(300, service.HighScore);
        Assert.Equal(300, new HighScoreStore(_xmlPath).Load().HighScore);
        Assert.Single(service.GetLeaderboard(10));
        Assert.Equal(1, service.GetTotalGames());
    }

    [Fact]
    public void Submit_LowerScore_DoesNotOverwriteXmlButStillStoresHistory()
    {
        var repository = new InMemoryScoreRepository();
        var service = new ScoreService(new HighScoreStore(_xmlPath), repository);
        service.Submit(new GameRecord { PlayerName = "A", Score = 500 });
        service.Submit(new GameRecord { PlayerName = "B", Score = 200 });

        Assert.Equal(500, service.HighScore);
        Assert.Equal(500, new HighScoreStore(_xmlPath).Load().HighScore);
        Assert.Equal(2, service.GetLeaderboard(10).Count);
    }

    [Fact]
    public void Submit_WhenDatabaseFails_StillSavesXmlAndFallsBackToMemory()
    {
        var service = new ScoreService(new HighScoreStore(_xmlPath), new AlwaysFailingRepository());

        var result = service.Submit(new GameRecord { PlayerName = "Alice", Score = 300 });

        Assert.True(result.IsNewHighScore);
        Assert.True(result.XmlSaved);
        Assert.False(result.DatabaseSaved);
        Assert.NotNull(result.Warning);
        Assert.Contains("数据库", result.Warning);
        Assert.Equal(300, service.HighScore);
        Assert.False(service.StorageStatus.IsAvailable);
        Assert.Single(service.GetLeaderboard(10)); // 会话内存兜底
    }

    [Fact]
    public void Submit_WhenXmlSaveFails_StillStoresDatabaseRecordAndKeepsMemoryHighScore()
    {
        Directory.CreateDirectory(_xmlPath); // 让 XML 写入必然失败
        var service = new ScoreService(new HighScoreStore(_xmlPath), new InMemoryScoreRepository());

        var result = service.Submit(new GameRecord { PlayerName = "Alice", Score = 300 });

        Assert.True(result.IsNewHighScore);
        Assert.False(result.XmlSaved);
        Assert.True(result.DatabaseSaved);
        Assert.Equal(300, service.HighScore);
        Assert.Contains("最高分文件", result.Warning);
        Assert.Single(service.GetLeaderboard(10));
    }

    [Fact]
    public void Constructor_RecoversHighScoreFromDatabaseWhenXmlIsMissing()
    {
        var repository = new InMemoryScoreRepository();
        repository.Add(new GameRecord { PlayerName = "A", Score = 700, Level = 3, Lines = 20 });

        var service = new ScoreService(new HighScoreStore(_xmlPath), repository);

        Assert.Equal(700, service.HighScore);
        Assert.True(File.Exists(_xmlPath));
        Assert.Equal(700, new HighScoreStore(_xmlPath).Load().HighScore);
    }

    [Fact]
    public void Submit_ClampsInvalidValuesAndSanitizesName()
    {
        var service = new ScoreService(new HighScoreStore(_xmlPath), new InMemoryScoreRepository());

        var result = service.Submit(new GameRecord
        {
            PlayerName = "   ",
            Score = -10,
            Level = 0,
            Lines = -2,
            DurationSeconds = -3,
            PlayedAt = default
        });

        Assert.Equal("Player", result.Record.PlayerName);
        Assert.Equal(0, result.Record.Score);
        Assert.Equal(1, result.Record.Level);
        Assert.Equal(0, result.Record.Lines);
        Assert.Equal(0, result.Record.DurationSeconds);
        Assert.NotEqual(default, result.Record.PlayedAt);
    }

    [Fact]
    public void ResilientRepository_DegradesOnceAndUsesFallback()
    {
        var repository = new ResilientScoreRepository(new AlwaysFailingRepository());
        repository.EnsureCreated();

        Assert.False(repository.Status.IsAvailable);
        Assert.Equal(ScoreStorageFailure.Unavailable, repository.Status.Failure);

        repository.Add(new GameRecord { PlayerName = "A", Score = 100 });
        repository.Add(new GameRecord { PlayerName = "B", Score = 300 });

        Assert.Equal(2, repository.Count());
        Assert.Equal(300, repository.GetBestScore());
        Assert.Equal("B", repository.GetTop(10)[0].PlayerName);
    }

    [Fact]
    public void InMemoryRepository_OrdersByScoreThenTimeThenId()
    {
        var repository = new InMemoryScoreRepository();
        var time = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        repository.Add(new GameRecord { PlayerName = "late", Score = 100, PlayedAt = time.AddMinutes(1) });
        repository.Add(new GameRecord { PlayerName = "early", Score = 100, PlayedAt = time });
        repository.Add(new GameRecord { PlayerName = "top", Score = 200, PlayedAt = time.AddMinutes(2) });

        var top = repository.GetTop(10);

        Assert.Equal("top", top[0].PlayerName);
        Assert.Equal("early", top[1].PlayerName);
        Assert.Equal("late", top[2].PlayerName);
    }

    [Fact]
    public void GetLeaderboard_ZeroOrNegativeCount_ReturnsEmpty()
    {
        var repository = new InMemoryScoreRepository();
        repository.Add(new GameRecord { Score = 100 });

        Assert.Empty(repository.GetTop(0));
        Assert.Empty(repository.GetTop(-5));
    }

    private sealed class AlwaysFailingRepository : IScoreRepository
    {
        public void EnsureCreated() =>
            throw new ScoreStorageException(ScoreStorageFailure.Unavailable, "模拟数据库不可用");

        public long Add(GameRecord record) =>
            throw new ScoreStorageException(ScoreStorageFailure.Unavailable, "模拟数据库不可用");

        public IReadOnlyList<GameRecord> GetTop(int count) =>
            throw new ScoreStorageException(ScoreStorageFailure.Unavailable, "模拟数据库不可用");

        public int GetBestScore() =>
            throw new ScoreStorageException(ScoreStorageFailure.Unavailable, "模拟数据库不可用");

        public int Count() =>
            throw new ScoreStorageException(ScoreStorageFailure.Unavailable, "模拟数据库不可用");
    }
}
