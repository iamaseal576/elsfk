using System.Globalization;
using Elsfk.Core.Scores;
using Microsoft.Data.Sqlite;

namespace Elsfk.Data;

/// <summary>
/// 基于 Microsoft.Data.Sqlite 的成绩仓储。
/// 设计要点：
///  - 每次操作独立打开连接，天然支持多线程；
///  - 所有 SQL 使用参数，避免注入并正确处理中文；
///  - WAL + busy_timeout + 有限重试，降低“数据库被占用”的失败率；
///  - 启动时 quick_check，损坏文件先备份再重建；
///  - 所有 SQLite 异常都翻译成带分类的 <see cref="ScoreStorageException"/>。
/// </summary>
public sealed class SqliteScoreRepository : IScoreRepository, IStorageDiagnostics
{
    private const int SqliteBusy = 5;
    private const int SqliteLocked = 6;
    private const int SqliteReadOnly = 8;
    private const int SqliteCorrupt = 11;
    private const int SqliteFull = 13;
    private const int SqliteCantOpen = 14;
    private const int SqliteConstraint = 19;
    private const int SqliteNotADatabase = 26;

    private readonly string _databasePath;
    private readonly string _connectionString;
    private readonly int _busyTimeout;
    private readonly int _maxBusyRetries;
    private readonly int _retryDelay;
    private readonly bool _useWal;
    private readonly int _maxTopCount;
    private readonly object _initGate = new();

    private volatile bool _initialized;
    private string? _diagnosticMessage;

    public SqliteScoreRepository(string databasePath, SqliteScoreRepositoryOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(databasePath))
            throw new ArgumentException("数据库路径不能为空。", nameof(databasePath));

        _databasePath = Path.GetFullPath(databasePath);
        var settings = options ?? new SqliteScoreRepositoryOptions();
        _busyTimeout = Math.Clamp(settings.BusyTimeoutMilliseconds, 50, 30_000);
        _maxBusyRetries = Math.Clamp(settings.MaxBusyRetries, 0, 5);
        _retryDelay = Math.Clamp(settings.RetryDelayMilliseconds, 10, 2_000);
        _useWal = settings.UseWal;
        _maxTopCount = Math.Clamp(settings.MaxTopCount, 1, 1_000);

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Default,
            Pooling = true,
            DefaultTimeout = Math.Max(1, _busyTimeout / 1000)
        }.ToString();
    }

    /// <summary>数据库文件绝对路径。</summary>
    public string DatabasePath => _databasePath;

    /// <summary>初始化成功但仍需告知用户的信息（例如“损坏后已重建”）。</summary>
    public string? DiagnosticMessage => _diagnosticMessage;

    public void EnsureCreated()
    {
        lock (_initGate)
        {
            if (_initialized)
                return;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    string? directory = Path.GetDirectoryName(_databasePath);
                    if (!string.IsNullOrEmpty(directory))
                        Directory.CreateDirectory(directory);

                    using var connection = OpenConnection();
                    ConfigureConnection(connection);
                    CheckIntegrity(connection);
                    if (_useWal)
                        EnableWal(connection);
                    InitializeSchema(connection);

                    _initialized = true;
                    return;
                }
                catch (ScoreStorageException ex) when (ex.Failure == ScoreStorageFailure.Corrupt && attempt == 0)
                {
                    QuarantineCorruptDatabase();
                }
                catch (SqliteException ex) when (IsCorruption(ex) && attempt == 0)
                {
                    QuarantineCorruptDatabase();
                }
                catch (SqliteException ex) when (IsBusy(ex) && attempt < 2)
                {
                    Thread.Sleep(_retryDelay * (attempt + 1));
                }
                catch (SqliteException ex)
                {
                    throw Map(ex);
                }
                catch (ScoreStorageException)
                {
                    throw;
                }
                catch (UnauthorizedAccessException ex)
                {
                    throw new ScoreStorageException(
                        ScoreStorageFailure.ReadOnly,
                        "没有权限创建或写入成绩数据库，请检查目录权限。", ex);
                }
                catch (IOException ex)
                {
                    throw new ScoreStorageException(
                        ScoreStorageFailure.Unavailable,
                        "成绩数据库路径不可用或磁盘已满。", ex);
                }
            }

            throw new ScoreStorageException(
                ScoreStorageFailure.Corrupt,
                "成绩数据库损坏，且自动重建失败。");
        }
    }

    public long Add(GameRecord record)
    {
        var normalized = ScoreRecordNormalizer.Normalize(record);
        EnsureInitialized();

        return ExecuteWithRetry(() =>
        {
            using var connection = OpenConnection();
            ConfigureConnection(connection);
            using var transaction = connection.BeginTransaction();

            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO game_records
                    (player_name, score, level, lines, duration_seconds, played_at_utc)
                VALUES
                    ($player_name, $score, $level, $lines, $duration_seconds, $played_at_utc);
                """;
            insert.Parameters.AddWithValue("$player_name", normalized.PlayerName);
            insert.Parameters.AddWithValue("$score", normalized.Score);
            insert.Parameters.AddWithValue("$level", normalized.Level);
            insert.Parameters.AddWithValue("$lines", normalized.Lines);
            insert.Parameters.AddWithValue("$duration_seconds", normalized.DurationSeconds);
            insert.Parameters.AddWithValue("$played_at_utc",
                normalized.PlayedAt.ToString("O", CultureInfo.InvariantCulture));
            insert.ExecuteNonQuery();

            using var lastId = connection.CreateCommand();
            lastId.Transaction = transaction;
            lastId.CommandText = "SELECT last_insert_rowid();";
            long id = Convert.ToInt64(lastId.ExecuteScalar(), CultureInfo.InvariantCulture);

            transaction.Commit();
            return id;
        });
    }

    public IReadOnlyList<GameRecord> GetTop(int count)
    {
        int limit = Math.Clamp(count, 0, _maxTopCount);
        if (limit == 0)
            return Array.Empty<GameRecord>();

        EnsureInitialized();
        return ExecuteWithRetry(() =>
        {
            using var connection = OpenConnection();
            ConfigureConnection(connection);

            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT id, player_name, score, level, lines, duration_seconds, played_at_utc
                FROM game_records
                ORDER BY score DESC, played_at_utc ASC, id ASC
                LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", limit);

            var result = new List<GameRecord>(limit);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                string playedAtText = reader.IsDBNull(6) ? string.Empty : reader.GetString(6);
                var playedAt = DateTimeOffset.TryParse(
                    playedAtText,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var parsed)
                    ? parsed
                    : DateTimeOffset.MinValue;

                result.Add(new GameRecord
                {
                    Id = reader.GetInt64(0),
                    PlayerName = reader.IsDBNull(1) ? "Player" : reader.GetString(1),
                    Score = reader.GetInt32(2),
                    Level = reader.GetInt32(3),
                    Lines = reader.GetInt32(4),
                    DurationSeconds = reader.GetInt32(5),
                    PlayedAt = playedAt
                });
            }

            return result;
        });
    }

    public int GetBestScore()
    {
        EnsureInitialized();
        return ExecuteWithRetry(() =>
        {
            using var connection = OpenConnection();
            ConfigureConnection(connection);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COALESCE(MAX(score), 0) FROM game_records;";
            long value = Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            return (int)Math.Clamp(value, 0, int.MaxValue);
        });
    }

    public int Count()
    {
        EnsureInitialized();
        return ExecuteWithRetry(() =>
        {
            using var connection = OpenConnection();
            ConfigureConnection(connection);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM game_records;";
            long value = Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            return (int)Math.Clamp(value, 0, int.MaxValue);
        });
    }

    private void EnsureInitialized()
    {
        if (!_initialized)
            EnsureCreated();
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void ConfigureConnection(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            PRAGMA busy_timeout = {_busyTimeout};
            PRAGMA foreign_keys = ON;
            PRAGMA synchronous = NORMAL;
            """;
        command.ExecuteNonQuery();
    }

    private static void CheckIntegrity(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA quick_check;";
        string? result = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
        {
            throw new ScoreStorageException(
                ScoreStorageFailure.Corrupt,
                "成绩数据库完整性检查未通过。");
        }
    }

    private static void EnableWal(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = WAL;";
        // 返回 "wal" 表示成功；某些文件系统不支持 WAL 时会退回 delete 模式，
        // 这不是错误，只是并发能力稍弱。
        _ = command.ExecuteScalar();
    }

    private static void InitializeSchema(SqliteConnection connection)
    {
        long version = Convert.ToInt64(
            ExecuteScalar(connection, "PRAGMA user_version;"), CultureInfo.InvariantCulture);

        if (version == 0)
        {
            using var create = connection.CreateCommand();
            create.CommandText = ScoreDatabaseSchema.CreateSql;
            create.ExecuteNonQuery();

            using var setVersion = connection.CreateCommand();
            setVersion.CommandText = $"PRAGMA user_version = {ScoreDatabaseSchema.Version};";
            setVersion.ExecuteNonQuery();
            return;
        }

        if (version == ScoreDatabaseSchema.Version)
        {
            // 版本正确但用户可能误删了表/索引；CREATE IF NOT EXISTS 可自愈，
            // 不会改动已有数据。
            using var ensure = connection.CreateCommand();
            ensure.CommandText = ScoreDatabaseSchema.CreateSql;
            ensure.ExecuteNonQuery();
            return;
        }

        throw new ScoreStorageException(
            ScoreStorageFailure.InvalidData,
            $"成绩数据库结构版本为 {version}，当前程序只支持版本 {ScoreDatabaseSchema.Version}。" +
            "请使用匹配版本的程序，或备份后删除数据库文件。");
    }

    private static object? ExecuteScalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private T ExecuteWithRetry<T>(Func<T> action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return action();
            }
            catch (SqliteException ex) when (IsBusy(ex) && attempt < _maxBusyRetries)
            {
                Thread.Sleep(_retryDelay * (attempt + 1));
            }
            catch (SqliteException ex)
            {
                throw Map(ex);
            }
            catch (ScoreStorageException)
            {
                throw;
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new ScoreStorageException(
                    ScoreStorageFailure.ReadOnly,
                    "没有权限写入成绩数据库。", ex);
            }
            catch (IOException ex)
            {
                throw new ScoreStorageException(
                    ScoreStorageFailure.Unavailable,
                    "成绩数据库文件无法访问。", ex);
            }
            catch (ArgumentException ex)
            {
                throw new ScoreStorageException(
                    ScoreStorageFailure.Unavailable,
                    "成绩数据库路径无效。", ex);
            }
        }
    }

    private void QuarantineCorruptDatabase()
    {
        SqliteConnection.ClearAllPools();

        string stamp = $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}";
        string backupBase = $"{_databasePath}.corrupt-{stamp}";

        foreach (string suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            string source = _databasePath + suffix;
            if (!File.Exists(source))
                continue;

            try
            {
                File.Move(source, backupBase + suffix, overwrite: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ScoreStorageException(
                    ScoreStorageFailure.Corrupt,
                    "成绩数据库已损坏，且原文件无法备份（可能只读或被占用）。", ex);
            }
        }

        _diagnosticMessage = "检测到数据库损坏，原文件已备份为 *.corrupt-* 并重建。";
    }

    private static bool IsBusy(SqliteException ex) =>
        ex.SqliteErrorCode is SqliteBusy or SqliteLocked;

    private static bool IsCorruption(SqliteException ex) =>
        ex.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase ||
        ex.Message.Contains("file is not a database", StringComparison.OrdinalIgnoreCase) ||
        ex.Message.Contains("database disk image is malformed", StringComparison.OrdinalIgnoreCase);

    private static ScoreStorageException Map(SqliteException ex)
    {
        var failure = ex.SqliteErrorCode switch
        {
            SqliteBusy or SqliteLocked => ScoreStorageFailure.Busy,
            SqliteReadOnly => ScoreStorageFailure.ReadOnly,
            SqliteCorrupt or SqliteNotADatabase => ScoreStorageFailure.Corrupt,
            SqliteFull or SqliteCantOpen => ScoreStorageFailure.Unavailable,
            SqliteConstraint => ScoreStorageFailure.InvalidData,
            _ => ScoreStorageFailure.Unknown
        };

        string message = failure switch
        {
            ScoreStorageFailure.Busy => "成绩数据库正被其他程序占用，请稍后重试。",
            ScoreStorageFailure.ReadOnly => "成绩数据库为只读，无法写入新成绩。",
            ScoreStorageFailure.Corrupt => "成绩数据库文件已损坏。",
            ScoreStorageFailure.Unavailable => "无法打开成绩数据库（文件被占用、路径无效或磁盘已满）。",
            ScoreStorageFailure.InvalidData => "成绩数据不符合数据库约束。",
            _ => "成绩数据库操作失败：" + ex.Message
        };

        return new ScoreStorageException(failure, message, ex);
    }
}
