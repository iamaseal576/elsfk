namespace Elsfk.Core.Extensibility;

/// <summary>
/// 方块来源抽象。<see cref="GameState"/> 只向它要“下一个方块是什么”，
/// 因此随机算法（7-bag、固定序列、以后从录像文件回放）都能替换。
/// </summary>
public interface IShapeSource
{
    /// <summary>取下一个方块。实现必须保证返回的形状属于当前模式的方块库。</summary>
    PieceShape Next();
}

/// <summary>
/// 泛化的“N-bag”随机源：每袋放一遍方块库里的全部形状并洗牌，
/// 保证每种形状出现的频率均匀，不会长时间不出某种方块。
/// 经典 7 种方块时，行为与 <see cref="SevenBagProvider"/> 相同。
/// </summary>
public sealed class BagShapeSource : IShapeSource
{
    private readonly IPieceCatalog _catalog;
    private readonly Random _random;
    private readonly Queue<PieceShape> _bag = new();

    public BagShapeSource(IPieceCatalog catalog, Random random)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    public BagShapeSource(IPieceCatalog catalog) : this(catalog, Random.Shared) { }

    public PieceShape Next()
    {
        if (_bag.Count == 0)
            Refill();
        return _bag.Dequeue();
    }

    private void Refill()
    {
        var bag = _catalog.Shapes.ToArray();
        for (int i = bag.Length - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (bag[i], bag[j]) = (bag[j], bag[i]);
        }

        foreach (var shape in bag)
            _bag.Enqueue(shape);
    }
}

/// <summary>
/// 固定序列来源：按给定编号/名字循环出方块。
/// 单元测试和“演示关卡”用它把随机性关掉，保证可复现。
/// </summary>
public sealed class FixedShapeSource : IShapeSource
{
    private readonly IPieceCatalog _catalog;
    private readonly string[] _tokens;
    private int _index;

    public FixedShapeSource(IPieceCatalog catalog, params int[] shapeIds)
        : this(catalog, (shapeIds ?? Array.Empty<int>()).Select(id => id.ToString()).ToArray())
    {
    }

    public FixedShapeSource(IPieceCatalog catalog, params string[] shapeNames)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        if (shapeNames is null || shapeNames.Length == 0)
            throw new ArgumentException("固定序列至少要有一个方块。", nameof(shapeNames));

        foreach (var name in shapeNames)
        {
            if (Resolve(name) is null)
                throw new ArgumentException($"方块库中没有形状 {name}。", nameof(shapeNames));
        }

        _tokens = shapeNames.ToArray();
    }

    public PieceShape Next()
    {
        var shape = Resolve(_tokens[_index % _tokens.Length])!;
        _index = (_index + 1) % _tokens.Length;
        return shape;
    }

    private PieceShape? Resolve(string token)
    {
        if (int.TryParse(token, out int id))
            return _catalog.Find(id);
        return _catalog.FindByName(token);
    }
}

/// <summary>
/// 兼容旧接口 <see cref="IPieceProvider"/> 的适配器。
/// 旧代码/旧测试仍然只认识 <see cref="PieceType"/>，这里把“类型编号”翻译成形状实例；
/// 若旧生成器给出了方块库里没有的编号，则退回库里第一种形状，保证不会因为配置删掉某种方块而崩溃。
/// </summary>
public sealed class LegacyPieceShapeSource : IShapeSource
{
    private readonly IPieceProvider _provider;
    private readonly IPieceCatalog _catalog;

    public LegacyPieceShapeSource(IPieceProvider provider, IPieceCatalog catalog)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public PieceShape Next()
    {
        var type = _provider.Next();
        return _catalog.Find((int)type) ?? _catalog.Shapes[0];
    }
}
