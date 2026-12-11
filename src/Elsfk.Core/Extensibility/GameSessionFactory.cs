namespace Elsfk.Core.Extensibility;

/// <summary>
/// 一局游戏的创建工厂。界面层只依赖这个接口，因此
/// “用哪种模式、随机数种子是多少”都收敛在组合根（composition root）里，
/// 界面不需要知道 <see cref="GameState"/> 的构造细节。
/// </summary>
public interface IGameSessionFactory
{
    /// <summary>当前使用的模式。</summary>
    IGameMode Mode { get; }

    /// <summary>创建一局新的游戏状态。</summary>
    GameState Create();
}

/// <summary>
/// 默认实现：用模式的方块库做 N-bag 随机。
/// 同一个工厂实例内共享 <see cref="Random"/>，所以 <c>--seed</c> 相同即可复现整局。
/// </summary>
public sealed class GameSessionFactory : IGameSessionFactory
{
    private readonly Random _random;

    public GameSessionFactory(IGameMode mode, Random random)
    {
        Mode = mode ?? throw new ArgumentNullException(nameof(mode));
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    public IGameMode Mode { get; }

    public GameState Create() => new(Mode, new BagShapeSource(Mode.Pieces, _random));
}

/// <summary>
/// 可在运行期切换模式的工厂：开始界面按 M 键循环换模式时使用。
/// 切换只影响“下一局”，不会修改正在进行的对局，避免状态被悄悄换掉。
/// </summary>
public sealed class SwitchableSessionFactory : IGameSessionFactory
{
    private readonly GameModeCatalog _modes;
    private readonly Random _random;

    public SwitchableSessionFactory(GameModeCatalog modes, Random random)
    {
        _modes = modes ?? throw new ArgumentNullException(nameof(modes));
        _random = random ?? throw new ArgumentNullException(nameof(random));
        Mode = modes.Default;
    }

    public IGameMode Mode { get; private set; }

    /// <summary>切换到指定模式；id 不存在时返回 false 并保持原模式。</summary>
    public bool TryUse(string? modeId)
    {
        var mode = _modes.Find(modeId);
        if (mode is null)
            return false;

        Mode = mode;
        return true;
    }

    /// <summary>循环切换到下一个模式，返回新的模式。</summary>
    public IGameMode UseNext()
    {
        Mode = _modes.Next(Mode);
        return Mode;
    }

    public GameState Create() => new(Mode, new BagShapeSource(Mode.Pieces, _random));
}
