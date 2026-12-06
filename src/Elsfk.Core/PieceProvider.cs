namespace Elsfk.Core;

/// <summary>方块生成器抽象，便于测试注入确定序列。</summary>
public interface IPieceProvider
{
    PieceType Next();
}

/// <summary>标准 7-bag 随机生成器：每 7 个方块洗牌一次，保证分布均匀。</summary>
public sealed class SevenBagProvider : IPieceProvider
{
    private static readonly PieceType[] All =
    {
        PieceType.I, PieceType.O, PieceType.T,
        PieceType.S, PieceType.Z, PieceType.J, PieceType.L
    };

    private readonly Queue<PieceType> _bag = new();
    private readonly Random _random;

    public SevenBagProvider() : this(new Random()) { }

    public SevenBagProvider(Random random) => _random = random;

    public PieceType Next()
    {
        if (_bag.Count == 0)
        {
            var pieces = (PieceType[])All.Clone();
            for (int i = pieces.Length - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                (pieces[i], pieces[j]) = (pieces[j], pieces[i]);
            }
            foreach (var piece in pieces)
                _bag.Enqueue(piece);
        }
        return _bag.Dequeue();
    }
}
