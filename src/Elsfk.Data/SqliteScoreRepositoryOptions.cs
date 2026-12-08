namespace Elsfk.Data;

/// <summary>SQLite 初始化选项。默认值偏向“宁可多等一会儿，也不要误报数据库不可用”。</summary>
public sealed record SqliteScoreRepositoryOptions
{
    /// <summary>SQLite busy_timeout（毫秒）。</summary>
    public int BusyTimeoutMilliseconds { get; init; } = 3000;

    /// <summary>遇到 SQLITE_BUSY / SQLITE_LOCKED 时的额外重试次数。</summary>
    public int MaxBusyRetries { get; init; } = 2;

    /// <summary>每次重试前的等待时间（毫秒），按次数线性递增。</summary>
    public int RetryDelayMilliseconds { get; init; } = 80;

    /// <summary>是否启用 WAL 模式；WAL 允许读写并发，降低“数据库被锁定”的概率。</summary>
    public bool UseWal { get; init; } = true;

    /// <summary>排行榜单次查询的最大条数，防止误传超大值。</summary>
    public int MaxTopCount { get; init; } = 100;
}
