namespace Elsfk.Core.Extensibility.Configuration;

/// <summary>
/// 配置文件解析后的原始数据（DTO）。故意保持“全可空 + 不做校验”，
/// 把校验集中到 <see cref="ConfigurationBuilder"/>，这样“JSON 写错”永远只产生警告，
/// 不会把异常抛到界面。
/// </summary>
internal sealed class ConfigurationFileDto
{
    public int? Version { get; set; }

    public List<ShapeDto>? Shapes { get; set; }

    public List<ScoringDto>? Scoring { get; set; }

    public List<LevelsDto>? Levels { get; set; }

    public List<ModeDto>? Modes { get; set; }
}

internal sealed class ShapeDto
{
    public int? Id { get; set; }

    public string? Name { get; set; }

    public int? BoxSize { get; set; }

    public int[][]? Cells { get; set; }

    public string? Color { get; set; }
}

internal sealed class ScoringDto
{
    public string? Id { get; set; }

    public string? Name { get; set; }

    /// <summary><c>linear</c>（每行固定分）或 <c>table</c>（阶梯奖励）。</summary>
    public string? Type { get; set; }

    public int? PerLine { get; set; }

    public Dictionary<string, int>? Table { get; set; }
}

internal sealed class LevelsDto
{
    public string? Id { get; set; }

    public string? Name { get; set; }

    public int? LinesPerLevel { get; set; }

    public int? BaseIntervalMs { get; set; }

    public int? IntervalStepMs { get; set; }

    public int? MinIntervalMs { get; set; }
}

internal sealed class ModeDto
{
    public string? Id { get; set; }

    public string? Name { get; set; }

    public string? Description { get; set; }

    public int? Columns { get; set; }

    public int? Rows { get; set; }

    /// <summary>方块名字或编号列表；省略表示“使用全部方块”。</summary>
    public string[]? Shapes { get; set; }

    public string? Scoring { get; set; }

    public string? Levels { get; set; }
}
