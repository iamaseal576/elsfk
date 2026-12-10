namespace Elsfk.Core.Extensibility;

/// <summary>
/// 游戏模式：把“棋盘尺寸 + 方块库 + 计分规则 + 等级曲线”打包成一个可整体替换的配置对象。
/// 新增模式（例如 16×18 宽屏、只有五格方块的模式）只需要在 JSON 里加一段配置，
/// 不用改 <see cref="GameState"/>、渲染器或计分代码。
/// </summary>
public interface IGameMode
{
    /// <summary>模式标识，命令行 <c>--mode</c> 用它选择。</summary>
    string Id { get; }

    /// <summary>界面展示名（中文）。</summary>
    string DisplayName { get; }

    /// <summary>一句话说明，显示在开始界面，便于老师快速理解模式差异。</summary>
    string Description { get; }

    /// <summary>棋盘列数。</summary>
    int Columns { get; }

    /// <summary>棋盘行数。</summary>
    int Rows { get; }

    /// <summary>该模式使用的方块库。</summary>
    IPieceCatalog Pieces { get; }

    /// <summary>该模式使用的计分规则。</summary>
    IScoringRule Scoring { get; }

    /// <summary>该模式使用的等级/速度曲线。</summary>
    ILevelCurve Levels { get; }

    /// <summary>开始界面/排行榜里用来概括模式的一行文字（默认实现，模式可覆盖）。</summary>
    string Summary => $"{DisplayName}（{Columns}×{Rows}，{Scoring.DisplayName}，{Levels.DisplayName}）";
}

/// <summary>不可变游戏模式实现。所有尺寸在构造时被钳制到可安全渲染的范围。</summary>
public sealed class GameMode : IGameMode
{
    /// <summary>渲染与操作都能舒服容纳的列数范围。</summary>
    public const int MinColumns = 6;
    public const int MaxColumns = 20;
    public const int MinRows = 8;
    public const int MaxRows = 30;

    public GameMode(
        string id,
        string displayName,
        int columns,
        int rows,
        IPieceCatalog pieces,
        IScoringRule scoring,
        ILevelCurve levels,
        string? description = null)
    {
        Id = NormalizeId(id);
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? Id : displayName.Trim();
        Columns = Math.Clamp(columns, MinColumns, MaxColumns);
        Rows = Math.Clamp(rows, MinRows, MaxRows);
        Pieces = pieces ?? throw new ArgumentNullException(nameof(pieces));
        Scoring = scoring ?? throw new ArgumentNullException(nameof(scoring));
        Levels = levels ?? throw new ArgumentNullException(nameof(levels));
        Description = string.IsNullOrWhiteSpace(description) ? $"棋盘 {Columns}×{Rows}" : description.Trim();
    }

    public string Id { get; }

    public string DisplayName { get; }

    public string Description { get; }

    public int Columns { get; }

    public int Rows { get; }

    public IPieceCatalog Pieces { get; }

    public IScoringRule Scoring { get; }

    public ILevelCurve Levels { get; }

    public override string ToString() => Id;

    private static string NormalizeId(string? id)
    {
        id = (id ?? string.Empty).Trim();
        if (id.Length == 0)
            throw new ArgumentException("模式标识不能为空。", nameof(id));
        return id.Length <= 32 ? id : id[..32];
    }
}

/// <summary>内置模式。经典模式与原工程行为逐项一致，是“不破坏既有功能”的基准。</summary>
public static class GameModes
{
    /// <summary>经典模式：12×16、7 种方块、100×k 分、每 10 行升级。</summary>
    public static IGameMode Classic { get; } = new GameMode(
        id: "classic",
        displayName: "经典 12×16",
        columns: GameState.Columns, // 12：课程要求的标准棋盘宽度
        rows: GameState.Rows,       // 16
        pieces: PieceCatalog.Classic,
        scoring: ScoringRules.Classic,
        levels: LevelCurves.Classic,
        description: "课程要求的标准玩法：12×16、7 种方块、100×k 分");
}

/// <summary>
/// 模式目录：负责按 id 查模式、给出默认模式，并保证“至少有一个模式可用”。
/// 配置文件的模式会覆盖同 id 的内置模式。
/// </summary>
public sealed class GameModeCatalog
{
    private readonly Dictionary<string, IGameMode> _byId;

    public GameModeCatalog(IEnumerable<IGameMode> modes, string? defaultModeId = null)
    {
        if (modes is null)
            throw new ArgumentNullException(nameof(modes));

        _byId = new Dictionary<string, IGameMode>(StringComparer.OrdinalIgnoreCase);
        foreach (var mode in modes)
        {
            if (mode is null)
                continue;
            _byId[mode.Id] = mode; // 后出现的配置覆盖先出现的同 id 模式
        }

        if (_byId.Count == 0)
            throw new ArgumentException("至少要有一个游戏模式。", nameof(modes));

        Modes = _byId.Values.ToArray();
        Default = Find(defaultModeId) ?? _byId.Values.First();
    }

    /// <summary>全部模式（按配置出现顺序；内置经典模式在最前）。</summary>
    public IReadOnlyList<IGameMode> Modes { get; }

    /// <summary>默认模式：命令行没指定时使用。</summary>
    public IGameMode Default { get; }

    public IGameMode? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;
        return _byId.TryGetValue(id.Trim(), out var mode) ? mode : null;
    }

    public IGameMode Get(string id) => Find(id) ?? throw new KeyNotFoundException(
        $"没有 id 为 “{id}” 的游戏模式。可用模式：{string.Join(", ", Modes.Select(mode => mode.Id))}");

    /// <summary>按当前模式在列表中的位置取下一个模式，供开始界面按 M 循环切换。</summary>
    public IGameMode Next(IGameMode? current)
    {
        if (current is null)
            return Default;

        int index = Modes.ToList().FindIndex(mode => string.Equals(mode.Id, current.Id, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return Default;
        return Modes[(index + 1) % Modes.Count];
    }
}
