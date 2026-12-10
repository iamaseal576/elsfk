namespace Elsfk.Core.Extensibility;

/// <summary>
/// 等级与下落速度曲线抽象：消多少行升一级、每级下落间隔多少毫秒。
/// 经典规则（每 10 行 1 级、800ms 起、每级 -70ms、最快 60ms）是它的默认实例，
/// 因此换成“每 5 行 1 级、最快 200ms 的休闲模式”不需要改游戏逻辑。
/// </summary>
public interface ILevelCurve
{
    /// <summary>规则标识（配置里用它引用）。</summary>
    string Id { get; }

    /// <summary>界面展示用的名字。</summary>
    string DisplayName { get; }

    /// <summary>根据累计消行数算等级（从 1 开始）。</summary>
    int LevelFor(int totalLines);

    /// <summary>某等级下的自动下落间隔（毫秒）。</summary>
    int DropIntervalMs(int level);
}

/// <summary>可配置的等级曲线：每 <see cref="LinesPerLevel"/> 行升一级，间隔按 <see cref="IntervalStepMs"/> 递减。</summary>
public sealed class LevelCurve : ILevelCurve
{
    public LevelCurve(
        int linesPerLevel = 10,
        int baseIntervalMs = 800,
        int intervalStepMs = 70,
        int minIntervalMs = 60,
        string id = "classic",
        string? displayName = null)
    {
        LinesPerLevel = Math.Clamp(linesPerLevel, 1, 1000);
        BaseIntervalMs = Math.Clamp(baseIntervalMs, 30, 10_000);
        IntervalStepMs = Math.Clamp(intervalStepMs, 0, 10_000);
        MinIntervalMs = Math.Clamp(minIntervalMs, 10, BaseIntervalMs);
        Id = string.IsNullOrWhiteSpace(id) ? "classic" : id.Trim();
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? $"每 {LinesPerLevel} 行升级" : displayName.Trim();
    }

    public int LinesPerLevel { get; }

    public int BaseIntervalMs { get; }

    public int IntervalStepMs { get; }

    public int MinIntervalMs { get; }

    public string Id { get; }

    public string DisplayName { get; }

    public int LevelFor(int totalLines)
    {
        int lines = Math.Max(0, totalLines);
        long level = 1L + lines / LinesPerLevel;
        return level > int.MaxValue ? int.MaxValue : (int)level;
    }

    public int DropIntervalMs(int level)
    {
        long safeLevel = Math.Max(1, level);
        long interval = BaseIntervalMs - IntervalStepMs * (safeLevel - 1);
        if (interval < MinIntervalMs)
            interval = MinIntervalMs;
        return (int)Math.Clamp(interval, 10, BaseIntervalMs);
    }
}

/// <summary>内置等级曲线集合。经典曲线与原实现逐值等价，测试会锁定这一点。</summary>
public static class LevelCurves
{
    /// <summary>经典曲线：每 10 行升 1 级；800ms 起，每级 -70ms，最快 60ms。</summary>
    public static ILevelCurve Classic { get; } = new LevelCurve(10, 800, 70, 60, "classic", "经典每 10 行升级");
}
