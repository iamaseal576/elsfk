namespace Elsfk.Core.Scores;

/// <summary>
/// 一局游戏的成绩记录。该类型只描述数据，不依赖数据库或界面。
/// </summary>
public sealed record GameRecord
{
    /// <summary>数据库主键；尚未入库时为 0。</summary>
    public long Id { get; init; }

    /// <summary>玩家名称，入库前会被裁剪到合理长度。</summary>
    public string PlayerName { get; init; } = "Player";

    /// <summary>本局得分。</summary>
    public int Score { get; init; }

    /// <summary>结束时等级。</summary>
    public int Level { get; init; } = 1;

    /// <summary>累计消除行数。</summary>
    public int Lines { get; init; }

    /// <summary>本局时长（秒）。</summary>
    public int DurationSeconds { get; init; }

    /// <summary>结束时间（UTC）。</summary>
    public DateTimeOffset PlayedAt { get; init; } = DateTimeOffset.Now;
}
