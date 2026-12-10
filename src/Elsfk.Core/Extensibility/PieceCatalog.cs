namespace Elsfk.Core.Extensibility;

/// <summary>
/// 方块形状集合（“方块库”）。游戏只依赖这个接口，因此形状可以来自
/// 内置经典表、JSON 配置文件，或以后的数据库/网络下载。
/// </summary>
public interface IPieceCatalog
{
    /// <summary>按编号升序排列的全部形状。</summary>
    IReadOnlyList<PieceShape> Shapes { get; }

    /// <summary>按编号查找；不存在返回 false。</summary>
    bool TryGet(int id, out PieceShape shape);

    /// <summary>按编号查找；不存在返回 null。</summary>
    PieceShape? Find(int id);

    /// <summary>按编号取形状；不存在抛 <see cref="KeyNotFoundException"/>。</summary>
    PieceShape Get(int id);

    /// <summary>按名字查找（忽略大小写与首尾空格）；不存在返回 null。</summary>
    PieceShape? FindByName(string? name);
}

/// <summary>
/// 不可变方块库实现。构造时完成全部校验：编号/名字唯一、编号范围合法。
/// 校验失败会抛 <see cref="ArgumentException"/>——配置文件写错时由加载器接住并降级，
/// 而不是把半成品交给游戏。
/// </summary>
public sealed class PieceCatalog : IPieceCatalog
{
    private readonly Dictionary<int, PieceShape> _byId;
    private readonly Dictionary<string, PieceShape> _byName;

    /// <summary>经典 7 种方块，顺序固定便于测试与展示。</summary>
    public static readonly PieceType[] ClassicTypes =
    {
        PieceType.I, PieceType.O, PieceType.T, PieceType.S, PieceType.Z, PieceType.J, PieceType.L
    };

    /// <summary>经典配色名，控制台渲染器会解析成 <see cref="ConsoleColor"/>。</summary>
    public static readonly IReadOnlyDictionary<int, string> ClassicColors = new Dictionary<int, string>
    {
        [(int)PieceType.I] = "Cyan",
        [(int)PieceType.O] = "Yellow",
        [(int)PieceType.T] = "Magenta",
        [(int)PieceType.S] = "Green",
        [(int)PieceType.Z] = "Red",
        [(int)PieceType.J] = "Blue",
        [(int)PieceType.L] = "DarkYellow"
    };

    /// <summary>经典 7 种方块（编号与 <see cref="PieceType"/> 一致），从旧形状表生成，几何完全等价。</summary>
    public static PieceCatalog Classic { get; } = CreateClassic();

    public PieceCatalog(IEnumerable<PieceShape> shapes)
    {
        if (shapes is null)
            throw new ArgumentNullException(nameof(shapes));

        _byId = new Dictionary<int, PieceShape>();
        _byName = new Dictionary<string, PieceShape>(StringComparer.OrdinalIgnoreCase);

        foreach (var shape in shapes)
        {
            if (shape is null)
                throw new ArgumentException("方块库中不能包含 null。", nameof(shapes));
            if (!_byId.TryAdd(shape.Id, shape))
                throw new ArgumentException($"方块编号 {shape.Id} 重复（{shape.Name}）。", nameof(shapes));
            if (!_byName.TryAdd(shape.Name, shape))
                throw new ArgumentException($"方块名称 {shape.Name} 重复。", nameof(shapes));
        }

        if (_byId.Count == 0)
            throw new ArgumentException("方块库至少要包含一种方块。", nameof(shapes));

        Shapes = _byId.Values.OrderBy(shape => shape.Id).ToArray();
    }

    public IReadOnlyList<PieceShape> Shapes { get; }

    public bool TryGet(int id, out PieceShape shape) => _byId.TryGetValue(id, out shape!);

    public PieceShape? Find(int id) => _byId.TryGetValue(id, out var shape) ? shape : null;

    public PieceShape Get(int id)
    {
        if (_byId.TryGetValue(id, out var shape))
            return shape;

        throw new KeyNotFoundException(
            $"方块库中没有编号为 {id} 的形状。可用编号：{string.Join(",", _byId.Keys.OrderBy(key => key))}");
    }

    public PieceShape? FindByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        return _byName.TryGetValue(name.Trim(), out var shape) ? shape : null;
    }

    /// <summary>
    /// 返回“当前库 + 追加形状”的新库：同编号覆盖、同名字报错。
    /// 配置文件分层叠加时使用，保证每一层都可以被单独测试。
    /// </summary>
    public PieceCatalog With(IEnumerable<PieceShape> additions)
    {
        if (additions is null)
            throw new ArgumentNullException(nameof(additions));

        var merged = new Dictionary<int, PieceShape>(_byId);
        var names = new Dictionary<string, int>(_byName.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var shape in _byId.Values)
            names[shape.Name] = shape.Id;

        foreach (var shape in additions)
        {
            if (shape is null)
                continue;

            if (names.TryGetValue(shape.Name, out int existingId) && existingId != shape.Id)
                throw new ArgumentException($"方块名称 {shape.Name} 已被编号 {existingId} 使用。", nameof(additions));

            if (merged.TryGetValue(shape.Id, out var replaced))
                names.Remove(replaced.Name);

            merged[shape.Id] = shape;
            names[shape.Name] = shape.Id;
        }

        return new PieceCatalog(merged.Values);
    }

    private static PieceCatalog CreateClassic()
    {
        var shapes = new List<PieceShape>(7);
        foreach (var type in ClassicTypes)
        {
            shapes.Add(PieceShape.Create(
                (int)type,
                type.ToString(),
                Piece.BoxSize(type),
                Piece.GetCells(type, 0),
                ClassicColors[(int)type]));
        }

        return new PieceCatalog(shapes);
    }
}
