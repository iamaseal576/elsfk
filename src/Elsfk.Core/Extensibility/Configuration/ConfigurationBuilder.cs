namespace Elsfk.Core.Extensibility.Configuration;

/// <summary>
/// 把若干层配置（内置默认 → 主配置 → 扩展文件）合并成一个不可变的
/// <see cref="ElsfkConfiguration"/>。
/// 设计原则：
/// <list type="number">
///   <item>任何一条配置写错都只影响它自己（跳过 + 记录警告），绝不抛异常到界面；</item>
///   <item>合并语义简单可预期：按 id 覆盖，后加载的层优先；</item>
///   <item>模式引用了不存在的方块/计分/等级规则时退回经典规则，保证一定能玩。</item>
/// </list>
/// </summary>
internal sealed class ConfigurationBuilder
{
    /// <summary>自定义形状的默认起始编号：1..7 保留给经典 7 种方块。</summary>
    private const int FirstCustomShapeId = 8;

    private const int MaxWarnings = 32;

    private readonly Dictionary<int, PieceShape> _shapes = new();
    private readonly Dictionary<string, IScoringRule> _scoring = new(StringComparer.OrdinalIgnoreCase)
    {
        ["classic"] = ScoringRules.Classic
    };

    private readonly Dictionary<string, ILevelCurve> _levels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["classic"] = LevelCurves.Classic
    };

    private readonly List<ModeDefinition> _modes = new();
    private readonly List<string> _warnings = new();
    private int _nextShapeId = FirstCustomShapeId;

    public ConfigurationBuilder()
    {
        foreach (var shape in PieceCatalog.Classic.Shapes)
            _shapes[shape.Id] = shape;
    }

    /// <summary>已收集的警告（只读视图，供测试断言）。</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>追加一层配置；层与层之间按 id 覆盖。</summary>
    public void Apply(ConfigurationFileDto? dto, string source)
    {
        if (dto is null)
            return;

        if (dto.Version is int version && version > 1)
            Warn($"{source}：配置版本 {version} 高于程序支持的 1，将按兼容方式尽量读取。");

        foreach (var shape in dto.Shapes ?? new List<ShapeDto>())
            ApplyShape(shape, source);

        foreach (var scoring in dto.Scoring ?? new List<ScoringDto>())
            ApplyScoring(scoring, source);

        foreach (var levels in dto.Levels ?? new List<LevelsDto>())
            ApplyLevels(levels, source);

        foreach (var mode in dto.Modes ?? new List<ModeDto>())
            ApplyMode(mode, source);
    }

    /// <summary>生成最终配置。可以重复调用（每次都从当前累计状态重新构建）。</summary>
    public ElsfkConfiguration Build(string description, bool loadedFromFile = true)
    {
        var pieces = BuildPieceCatalog();
        var modes = BuildModes(pieces);

        return new ElsfkConfiguration(
            pieces,
            modes,
            Deduplicate(_warnings),
            description,
            loadedFromFile);
    }

    // ---------------- 形状 ----------------

    private void ApplyShape(ShapeDto? dto, string source)
    {
        if (dto is null)
            return;

        string name = (dto.Name ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            Warn($"{source}：有一个方块缺少 name，已跳过。");
            return;
        }

        if (dto.Cells is null || dto.Cells.Length == 0)
        {
            Warn($"{source}：方块 “{name}” 缺少 cells，已跳过。");
            return;
        }

        var cells = new List<Cell>(dto.Cells.Length);
        foreach (var raw in dto.Cells)
        {
            if (raw is null || raw.Length < 2)
            {
                Warn($"{source}：方块 “{name}” 有坐标项不是 [x, y] 形式，已跳过该方块。");
                return;
            }

            cells.Add(new Cell(raw[0], raw[1]));
        }

        int boxSize = dto.BoxSize ?? 0;
        if (boxSize <= 0)
        {
            int maxX = 0, maxY = 0;
            foreach (var cell in cells)
            {
                maxX = Math.Max(maxX, cell.X);
                maxY = Math.Max(maxY, cell.Y);
            }
            boxSize = Math.Max(PieceShape.MinBoxSize, Math.Max(maxX, maxY) + 1);
        }

        int id = dto.Id ?? AllocateShapeId();

        // 同名的旧形状（编号不同）直接替换，避免方块库里出现两个同名形状。
        var conflict = _shapes.Values.FirstOrDefault(shape =>
            shape.Id != id && string.Equals(shape.Name, name, StringComparison.OrdinalIgnoreCase));
        if (conflict is not null)
        {
            Warn($"{source}：方块名 “{name}” 与编号 {conflict.Id} 重名，已用新定义替换。");
            _shapes.Remove(conflict.Id);
        }

        try
        {
            var shape = PieceShape.Create(id, name, boxSize, cells, dto.Color);
            if (_shapes.TryGetValue(id, out var replaced) &&
                !string.Equals(replaced.Name, shape.Name, StringComparison.OrdinalIgnoreCase))
            {
                Warn($"{source}：编号 {id} 被 “{shape.Name}” 覆盖（原为 “{replaced.Name}”）。");
            }

            _shapes[id] = shape;
            _nextShapeId = Math.Max(_nextShapeId, id + 1);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            Warn($"{source}：方块 “{name}” 定义无效（{ex.Message}），已跳过。");
        }
    }

    private int AllocateShapeId()
    {
        while (_shapes.ContainsKey(_nextShapeId))
            _nextShapeId++;
        return _nextShapeId;
    }

    private PieceCatalog BuildPieceCatalog()
    {
        try
        {
            return new PieceCatalog(_shapes.Values);
        }
        catch (ArgumentException ex)
        {
            // 理论上 ApplyShape 已保证编号/名字唯一；真出现异常就退回经典库，保证程序可玩。
            Warn($"方块库构建失败（{ex.Message}），已退回经典 7 种方块。");
            return PieceCatalog.Classic;
        }
    }

    // ---------------- 计分 ----------------

    private void ApplyScoring(ScoringDto? dto, string source)
    {
        if (dto is null)
            return;

        string id = (dto.Id ?? string.Empty).Trim();
        if (id.Length == 0)
        {
            Warn($"{source}：有一条计分规则缺少 id，已跳过。");
            return;
        }

        string type = (dto.Type ?? (dto.Table is { Count: > 0 } ? "table" : "linear")).Trim().ToLowerInvariant();
        int perLine = dto.PerLine ?? 100;

        try
        {
            IScoringRule rule;
            switch (type)
            {
                case "linear":
                    rule = new LinearScoringRule(perLine, id, dto.Name);
                    break;

                case "table":
                    var table = new Dictionary<int, int>();
                    foreach (var pair in dto.Table ?? new Dictionary<string, int>())
                    {
                        if (!int.TryParse(pair.Key, out int lines) || lines <= 0)
                        {
                            Warn($"{source}：计分规则 “{id}” 的 table 键 “{pair.Key}” 不是正整数，已忽略。");
                            continue;
                        }
                        table[lines] = pair.Value;
                    }

                    rule = new TableScoringRule(table, perLine, id, dto.Name);
                    break;

                default:
                    Warn($"{source}：计分规则 “{id}” 的 type “{type}” 不支持（应为 linear/table），已跳过。");
                    return;
            }

            _scoring[id] = rule;
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            Warn($"{source}：计分规则 “{id}” 无效（{ex.Message}），已跳过。");
        }
    }

    // ---------------- 等级曲线 ----------------

    private void ApplyLevels(LevelsDto? dto, string source)
    {
        if (dto is null)
            return;

        string id = (dto.Id ?? string.Empty).Trim();
        if (id.Length == 0)
        {
            Warn($"{source}：有一条等级曲线缺少 id，已跳过。");
            return;
        }

        try
        {
            _levels[id] = new LevelCurve(
                dto.LinesPerLevel ?? 10,
                dto.BaseIntervalMs ?? 800,
                dto.IntervalStepMs ?? 70,
                dto.MinIntervalMs ?? 60,
                id,
                dto.Name);
        }
        catch (Exception ex) when (ex is ArgumentException or ArgumentOutOfRangeException)
        {
            Warn($"{source}：等级曲线 “{id}” 无效（{ex.Message}），已跳过。");
        }
    }

    // ---------------- 模式 ----------------

    private void ApplyMode(ModeDto? dto, string source)
    {
        if (dto is null)
            return;

        string id = (dto.Id ?? string.Empty).Trim();
        if (id.Length == 0)
        {
            Warn($"{source}：有一个模式缺少 id，已跳过。");
            return;
        }

        var definition = new ModeDefinition(
            id, dto.Name, dto.Description, dto.Columns, dto.Rows, dto.Shapes, dto.Scoring, dto.Levels);

        int index = _modes.FindIndex(mode => string.Equals(mode.Id, id, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
            _modes[index] = definition;
        else
            _modes.Add(definition);
    }

    private GameModeCatalog BuildModes(IPieceCatalog pieces)
    {
        var modes = new List<IGameMode>();

        // 经典模式永远存在，保证“配置全坏也能玩”。
        var classicDefinition = _modes.FirstOrDefault(mode =>
            string.Equals(mode.Id, GameModes.Classic.Id, StringComparison.OrdinalIgnoreCase));
        modes.Add(classicDefinition is null
            ? GameModes.Classic
            : BuildMode(classicDefinition, pieces, "classic"));

        foreach (var definition in _modes)
        {
            if (string.Equals(definition.Id, GameModes.Classic.Id, StringComparison.OrdinalIgnoreCase))
                continue;

            var mode = BuildMode(definition, pieces, definition.Id);
            modes.Add(mode);
        }

        try
        {
            return new GameModeCatalog(modes, GameModes.Classic.Id);
        }
        catch (ArgumentException)
        {
            return new GameModeCatalog(new[] { GameModes.Classic }, GameModes.Classic.Id);
        }
    }

    private GameMode BuildMode(ModeDefinition definition, IPieceCatalog pieces, string displayId)
    {
        var modePieces = ResolvePieces(definition, pieces);
        var scoring = ResolveScoring(definition);
        var levels = ResolveLevels(definition);

        int columns = definition.Columns ?? GameState.Columns;
        int rows = definition.Rows ?? GameState.Rows;

        if (columns < GameMode.MinColumns || columns > GameMode.MaxColumns)
        {
            int clamped = Math.Clamp(columns, GameMode.MinColumns, GameMode.MaxColumns);
            Warn($"模式 “{displayId}” 的 columns={columns} 超出 {GameMode.MinColumns}..{GameMode.MaxColumns}，已改为 {clamped}。");
            columns = clamped;
        }

        if (rows < GameMode.MinRows || rows > GameMode.MaxRows)
        {
            int clamped = Math.Clamp(rows, GameMode.MinRows, GameMode.MaxRows);
            Warn($"模式 “{displayId}” 的 rows={rows} 超出 {GameMode.MinRows}..{GameMode.MaxRows}，已改为 {clamped}。");
            rows = clamped;
        }

        return new GameMode(
            displayId,
            definition.Name ?? displayId,
            columns,
            rows,
            modePieces,
            scoring,
            levels,
            definition.Description);
    }

    private IPieceCatalog ResolvePieces(ModeDefinition definition, IPieceCatalog allPieces)
    {
        if (definition.Shapes is null || definition.Shapes.Length == 0)
            return allPieces;

        var selected = new List<PieceShape>();
        var seen = new HashSet<int>();

        foreach (var token in definition.Shapes)
        {
            var shape = ResolveShapeToken(token, allPieces);
            if (shape is null)
            {
                Warn($"模式 “{definition.Id}” 引用了不存在的方块 “{token}”，已忽略。");
                continue;
            }

            if (seen.Add(shape.Id))
                selected.Add(shape);
        }

        if (selected.Count == 0)
        {
            Warn($"模式 “{definition.Id}” 没有可用的方块，已改用全部方块。");
            return allPieces;
        }

        try
        {
            return new PieceCatalog(selected);
        }
        catch (ArgumentException ex)
        {
            Warn($"模式 “{definition.Id}” 的方块列表无效（{ex.Message}），已改用全部方块。");
            return allPieces;
        }
    }

    private static PieceShape? ResolveShapeToken(string? token, IPieceCatalog pieces)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        token = token.Trim();
        if (int.TryParse(token, out int id))
            return pieces.Find(id);

        return pieces.FindByName(token);
    }

    private IScoringRule ResolveScoring(ModeDefinition definition)
    {
        string id = string.IsNullOrWhiteSpace(definition.Scoring) ? ScoringRules.Classic.Id : definition.Scoring.Trim();
        if (_scoring.TryGetValue(id, out var rule))
            return rule;

        Warn($"模式 “{definition.Id}” 引用了不存在的计分规则 “{id}”，已退回经典 100×k。");
        return ScoringRules.Classic;
    }

    private ILevelCurve ResolveLevels(ModeDefinition definition)
    {
        string id = string.IsNullOrWhiteSpace(definition.Levels) ? LevelCurves.Classic.Id : definition.Levels.Trim();
        if (_levels.TryGetValue(id, out var curve))
            return curve;

        Warn($"模式 “{definition.Id}” 引用了不存在的等级曲线 “{id}”，已退回经典曲线。");
        return LevelCurves.Classic;
    }

    // ---------------- 工具 ----------------

    private void Warn(string message) => AddWarning(message);

    /// <summary>记录一条配置警告（加载器在 IO 失败等场景也会调用）。</summary>
    public void AddWarning(string message)
    {
        if (string.IsNullOrWhiteSpace(message) || _warnings.Count >= MaxWarnings)
            return;
        _warnings.Add(message.Trim());
    }

    private static IReadOnlyList<string> Deduplicate(List<string> warnings)
    {
        if (warnings.Count == 0)
            return Array.Empty<string>();

        return warnings
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }
}

/// <summary>配置里的一条模式定义（尚未解析成 <see cref="GameMode"/>）。</summary>
internal sealed record ModeDefinition(
    string Id,
    string? Name,
    string? Description,
    int? Columns,
    int? Rows,
    string[]? Shapes,
    string? Scoring,
    string? Levels);
