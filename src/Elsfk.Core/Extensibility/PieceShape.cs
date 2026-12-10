namespace Elsfk.Core.Extensibility;

/// <summary>
/// 一个可下落的方块形状。构造时一次性算好 4 个旋转态，运行期只读，
/// 因此可以安全地在多个 <see cref="GameState"/> 之间共享。
/// </summary>
/// <remarks>
/// <para>
/// 形状的“身份”由 <see cref="Id"/> 决定：棋盘单元格里存的就是这个编号，
/// 经典 7 种方块的编号与 <see cref="PieceType"/> 完全一致（I=1 … L=7），
/// 所以自定义形状从 8 开始编号即可，不会破坏旧代码。
/// </para>
/// <para>
/// 本类型是“可扩展架构”的最小数据单元：新增一种方块不需要改任何逻辑代码，
/// 只要在 JSON 里写 <c>cells</c> 与 <c>boxSize</c>，由
/// <see cref="Configuration.ElsfkConfigurationLoader"/> 负责构造与校验。
/// </para>
/// </remarks>
public sealed class PieceShape
{
    /// <summary>合法编号范围：与棋盘单元格的存储类型保持一致（0 表示空）。</summary>
    public const int MinId = 1;
    public const int MaxId = 255;

    /// <summary>单个方块允许的最大包围盒边长。</summary>
    public const int MinBoxSize = 2;
    public const int MaxBoxSize = 8;

    /// <summary>一个方块占用的最少/最多单元格数。允许非 4 格形状（如三格、五格方块）。</summary>
    public const int MinCellCount = 1;
    public const int MaxCellCount = 12;

    private readonly Cell[][] _rotations;

    internal PieceShape(int id, string name, int boxSize, Cell[][] rotations, string? colorName)
    {
        Id = id;
        Name = name;
        BoxSize = boxSize;
        _rotations = rotations;
        ColorName = colorName;
        Rotations = rotations.Select(static rotation => (IReadOnlyList<Cell>)rotation).ToArray();
    }

    /// <summary>棋盘存储用的编号，1..255 且全局唯一。</summary>
    public int Id { get; }

    /// <summary>人类可读的名字，配置文件里用它引用形状（如 <c>"P"</c>）。</summary>
    public string Name { get; }

    /// <summary>旋转包围盒边长（正方形）。</summary>
    public int BoxSize { get; }

    /// <summary>可选的显示颜色名（如 <c>Cyan</c>）；控制台渲染器会尝试解析，手机/其他界面可忽略。</summary>
    public string? ColorName { get; }

    /// <summary>旋转态 0 的原始坐标，便于调试与测试断言。</summary>
    public IReadOnlyList<Cell> BaseCells => _rotations[0];

    /// <summary>按显示宽度估算的“宽度”，供渲染器排版使用。</summary>
    public int CellCount => _rotations[0].Length;

    /// <summary>取某个旋转态（自动归一化到 0..3）的单元格坐标。</summary>
    public IReadOnlyList<Cell> CellsAt(int rotation) => _rotations[NormalizeRotation(rotation)];

    /// <summary>四个旋转态（只读视图）。</summary>
    public IReadOnlyList<IReadOnlyList<Cell>> Rotations { get; }

    /// <summary>把任意整数旋转角归一化到 0..3，负数也能正确处理。</summary>
    public static int NormalizeRotation(int rotation) => ((rotation % 4) + 4) % 4;

    /// <summary>
    /// 由基础坐标创建形状并预生成 4 个旋转态。
    /// 参数不合法时抛 <see cref="ArgumentException"/>；配置文件加载器会把它转成“跳过该形状 + 警告”，
    /// 所以配置写错只会少一种方块，不会让程序崩溃。
    /// </summary>
    public static PieceShape Create(int id, string name, int boxSize, IReadOnlyList<Cell> cells, string? colorName = null)
    {
        if (id < MinId || id > MaxId)
            throw new ArgumentOutOfRangeException(nameof(id), id, $"方块编号必须在 {MinId}..{MaxId} 之间。");

        name = (name ?? string.Empty).Trim();
        if (name.Length == 0)
            throw new ArgumentException("方块名称不能为空。", nameof(name));
        if (name.Length > 32)
            throw new ArgumentException("方块名称不能超过 32 个字符。", nameof(name));

        if (cells is null || cells.Count < MinCellCount || cells.Count > MaxCellCount)
            throw new ArgumentException($"一个方块必须有 {MinCellCount}..{MaxCellCount} 个格子。", nameof(cells));

        if (boxSize < MinBoxSize || boxSize > MaxBoxSize)
            throw new ArgumentOutOfRangeException(nameof(boxSize), boxSize, $"包围盒边长必须在 {MinBoxSize}..{MaxBoxSize} 之间。");

        var seen = new HashSet<Cell>();
        foreach (var cell in cells)
        {
            if (cell.X < 0 || cell.X >= boxSize || cell.Y < 0 || cell.Y >= boxSize)
                throw new ArgumentException($"坐标 ({cell.X},{cell.Y}) 超出 {boxSize}×{boxSize} 包围盒。", nameof(cells));
            if (!seen.Add(cell))
                throw new ArgumentException($"坐标 ({cell.X},{cell.Y}) 重复。", nameof(cells));
        }

        var rotations = ShapeGeometry.BuildRotations(cells, boxSize);
        return new PieceShape(id, name, boxSize, rotations, NormalizeColor(colorName));
    }

    /// <summary>复制一个形状但换一个编号（配置里省略编号时由加载器自动分配）。</summary>
    internal PieceShape WithId(int id) => new(id, Name, BoxSize, _rotations, ColorName);

    /// <summary>形状的最小外接宽高，用于“是否符合包围盒”的说明与调试。</summary>
    public (int Width, int Height) Bounds()
    {
        int maxX = 0, maxY = 0;
        foreach (var cell in BaseCells)
        {
            if (cell.X > maxX) maxX = cell.X;
            if (cell.Y > maxY) maxY = cell.Y;
        }
        return (maxX + 1, maxY + 1);
    }

    public override string ToString() => $"{Name}#{Id}";

    private static string? NormalizeColor(string? colorName)
    {
        if (string.IsNullOrWhiteSpace(colorName))
            return null;
        colorName = colorName.Trim();
        return colorName.Length <= 24 ? colorName : colorName[..24];
    }
}
