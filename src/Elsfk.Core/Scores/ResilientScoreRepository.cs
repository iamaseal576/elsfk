namespace Elsfk.Core.Scores;

/// <summary>
/// 带降级兜底的仓储装饰器。
/// 主仓储（SQLite）初始化或运行失败时，自动切换到内存仓储，
/// 保证游戏不会因为成绩存储故障而崩溃；同时通过 <see cref="Status"/>
/// 把故障原因暴露给界面。
/// </summary>
public sealed class ResilientScoreRepository : IScoreRepository
{
    private readonly IScoreRepository _primary;
    private readonly InMemoryScoreRepository _fallback = new();
    private readonly object _gate = new();
    private ScoreStorageStatus _status = ScoreStorageStatus.Degraded(
        ScoreStorageFailure.Unavailable, "成绩数据库尚未初始化。");

    public ResilientScoreRepository(IScoreRepository primary)
    {
        _primary = primary ?? throw new ArgumentNullException(nameof(primary));
    }

    public ScoreStorageStatus Status
    {
        get
        {
            lock (_gate)
                return _status;
        }
    }

    public void EnsureCreated()
    {
        lock (_gate)
        {
            try
            {
                _primary.EnsureCreated();
                var diagnostic = (_primary as IStorageDiagnostics)?.DiagnosticMessage;
                _status = ScoreStorageStatus.Available(diagnostic);
            }
            catch (Exception ex)
            {
                _status = Degrade(ex);
            }
        }
    }

    public long Add(GameRecord record)
    {
        lock (_gate)
        {
            if (_status.IsAvailable)
            {
                try
                {
                    return _primary.Add(record);
                }
                catch (Exception ex)
                {
                    _status = Degrade(ex);
                }
            }

            return _fallback.Add(record);
        }
    }

    public IReadOnlyList<GameRecord> GetTop(int count)
    {
        lock (_gate)
        {
            if (_status.IsAvailable)
            {
                try
                {
                    return _primary.GetTop(count);
                }
                catch (Exception ex)
                {
                    _status = Degrade(ex);
                }
            }

            return _fallback.GetTop(count);
        }
    }

    public int GetBestScore()
    {
        lock (_gate)
        {
            if (_status.IsAvailable)
            {
                try
                {
                    return _primary.GetBestScore();
                }
                catch (Exception ex)
                {
                    _status = Degrade(ex);
                }
            }

            return _fallback.GetBestScore();
        }
    }

    public int Count()
    {
        lock (_gate)
        {
            if (_status.IsAvailable)
            {
                try
                {
                    return _primary.Count();
                }
                catch (Exception ex)
                {
                    _status = Degrade(ex);
                }
            }

            return _fallback.Count();
        }
    }

    private static ScoreStorageStatus Degrade(Exception ex)
    {
        if (ex is ScoreStorageException storageException)
            return ScoreStorageStatus.Degraded(storageException.Failure, storageException.Message);

        var message = ex switch
        {
            UnauthorizedAccessException => "没有权限访问成绩数据库。",
            IOException => "成绩数据库文件被占用或无法访问。",
            _ => "成绩数据库不可用：" + ex.Message
        };
        return ScoreStorageStatus.Degraded(ScoreStorageFailure.Unavailable, message);
    }
}
