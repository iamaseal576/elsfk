namespace Elsfk.Core.Extensibility;

/// <summary>
/// 计分规则抽象：一次消 <paramref name="linesCleared"/> 行该得多少分。
/// 游戏逻辑只调用这个接口，因此“经典 100×k”“阶梯奖励”“按等级加权”
/// 都可以通过配置切换，不需要改 <see cref="GameState"/>。
/// </summary>
public interface IScoringRule
{
    /// <summary>规则标识（配置里用它引用）。</summary>
    string Id { get; }

    /// <summary>界面展示用的名字。</summary>
    string DisplayName { get; }

    /// <summary>
    /// 计算本次消行得分。
    /// </summary>
    /// <param name="linesCleared">本次一次消除的行数（0 表示没消行）。</param>
    /// <param name="level">当前等级（1 起）。</param>
    /// <param name="totalLines">本局累计消行数（含本次）。</param>
    int ScoreFor(int linesCleared, int level, int totalLines);
}

/// <summary>线性计分：每行固定分值，即课程要求的 <c>100 × k</c>。</summary>
public sealed class LinearScoringRule : IScoringRule
{
    public LinearScoringRule(int perLine, string id = "linear", string? displayName = null)
    {
        PerLine = Math.Max(0, perLine);
        Id = string.IsNullOrWhiteSpace(id) ? "linear" : id.Trim();
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? $"每行 {PerLine} 分" : displayName.Trim();
    }

    public int PerLine { get; }

    public string Id { get; }

    public string DisplayName { get; }

    public int ScoreFor(int linesCleared, int level, int totalLines)
        => ScoringMath.Clamp(PerLine * (long)Math.Max(0, linesCleared));
}

/// <summary>
/// 阶梯计分：一次消 1/2/3/4 行给不同奖励（常见于“四行 Tetris 重奖”玩法）。
/// 表里没有的行数退回 <see cref="FallbackPerLine"/> × 行数，保证任何输入都有确定结果。
/// </summary>
public sealed class TableScoringRule : IScoringRule
{
    private readonly IReadOnlyDictionary<int, int> _table;

    public TableScoringRule(
        IReadOnlyDictionary<int, int> table,
        int fallbackPerLine = 100,
        string id = "table",
        string? displayName = null)
    {
        if (table is null)
            throw new ArgumentNullException(nameof(table));

        _table = table
            .Where(pair => pair.Key > 0)
            .ToDictionary(pair => pair.Key, pair => Math.Max(0, pair.Value));
        FallbackPerLine = Math.Max(0, fallbackPerLine);
        Id = string.IsNullOrWhiteSpace(id) ? "table" : id.Trim();
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? "阶梯计分" : displayName.Trim();
    }

    public int FallbackPerLine { get; }

    public IReadOnlyDictionary<int, int> Table => _table;

    public string Id { get; }

    public string DisplayName { get; }

    public int ScoreFor(int linesCleared, int level, int totalLines)
    {
        int lines = Math.Max(0, linesCleared);
        if (lines == 0)
            return 0;

        int score = _table.TryGetValue(lines, out int bonus)
            ? bonus
            : ScoringMath.Clamp(FallbackPerLine * (long)lines);

        return Math.Max(0, score);
    }
}

/// <summary>计分公共工具：防止配置里写一个天文数字把分数算溢出。</summary>
public static class ScoringMath
{
    public static int Clamp(long value)
    {
        if (value <= 0)
            return 0;
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }
}

/// <summary>内置计分规则集合（默认只暴露经典规则，其余由配置生成）。</summary>
public static class ScoringRules
{
    /// <summary>经典规则：一次消 k 行得 100×k 分，与课程要求完全一致。</summary>
    public static IScoringRule Classic { get; } = new LinearScoringRule(100, "classic", "经典 100×k");
}
