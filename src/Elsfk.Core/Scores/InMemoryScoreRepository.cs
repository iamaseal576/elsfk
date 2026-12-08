namespace Elsfk.Core.Scores;

/// <summary>
/// 内存仓储：用于单元测试、演示，以及数据库不可用时的会话内兜底。
/// 线程安全，记录按分数降序、时间升序、Id 升序返回。
/// </summary>
public sealed class InMemoryScoreRepository : IScoreRepository
{
    private readonly List<GameRecord> _records = new();
    private readonly object _gate = new();
    private long _nextId = 1;

    public void EnsureCreated()
    {
        // 内存仓储无需初始化。
    }

    public long Add(GameRecord record)
    {
        var normalized = ScoreRecordNormalizer.Normalize(record);
        lock (_gate)
        {
            var stored = normalized with { Id = _nextId++ };
            _records.Add(stored);
            return stored.Id;
        }
    }

    public IReadOnlyList<GameRecord> GetTop(int count)
    {
        if (count <= 0)
            return Array.Empty<GameRecord>();

        int limit = Math.Min(count, 100);
        lock (_gate)
        {
            return _records
                .OrderByDescending(record => record.Score)
                .ThenBy(record => record.PlayedAt)
                .ThenBy(record => record.Id)
                .Take(limit)
                .ToArray();
        }
    }

    public int GetBestScore()
    {
        lock (_gate)
            return _records.Count == 0 ? 0 : _records.Max(record => record.Score);
    }

    public int Count()
    {
        lock (_gate)
            return _records.Count;
    }

    /// <summary>便于测试和诊断的属性写法。</summary>
    public int RecordCount => Count();
}
