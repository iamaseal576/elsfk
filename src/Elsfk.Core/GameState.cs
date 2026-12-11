using Elsfk.Core.Extensibility;

namespace Elsfk.Core;

/// <summary>
/// 俄罗斯方块游戏状态（纯逻辑，不依赖任何界面）。
/// 棋盘默认 12 列 × 16 行；一次消 k 行得 100×k 分；每消 10 行升 1 级并加速。
/// 可通过 <see cref="Clone"/> 独立复制，克隆体与本体互不影响。
/// </summary>
/// <remarks>
/// <para>
/// 为了支持“新增方块形状 / 计分规则 / 游戏模式不改核心代码”，
/// 本类不再把 12×16、<c>100×k</c>、<c>800-70×(L-1)</c> 这些规则写死，
/// 而是全部通过构造时注入的 <see cref="IGameMode"/> 取得：
/// 棋盘尺寸来自模式、方块来自模式的方块库、计分来自模式的计分规则、速度来自模式的等级曲线。
/// </para>
/// <para>
/// 默认构造函数仍然使用 <see cref="GameModes.Classic"/>，其参数与原实现逐值一致，
/// 所以旧代码、旧测试的行为没有变化；要换模式只需换一个 <see cref="IGameMode"/>。
/// </para>
/// </remarks>
public sealed class GameState
{
    /// <summary>经典模式的列数。保留为常量，便于旧代码/测试引用；实例尺寸请看 <see cref="BoardColumns"/>。</summary>
    public const int Columns = 12;

    /// <summary>经典模式的行数。保留为常量；实例尺寸请看 <see cref="BoardRows"/>。</summary>
    public const int Rows = 16;

    /// <summary>旋转失败时的水平踢墙尝试偏移。</summary>
    private static readonly int[] RotationKicks = { 0, -1, 1, -2, 2 };

    private readonly int[,] _board;
    private readonly IGameMode _mode;
    private readonly IShapeSource _shapes;

    private PieceShape _current = null!;
    private PieceShape _next = null!;

    public int Score { get; private set; }
    public int Level { get; private set; } = 1;
    public int Lines { get; private set; }
    public bool IsGameOver { get; private set; }
    public bool IsPaused { get; private set; }

    /// <summary>当前模式（棋盘尺寸、方块库、计分、速度都在里面）。</summary>
    public IGameMode Mode => _mode;

    /// <summary>实例棋盘列数（经典模式为 12）。</summary>
    public int BoardColumns => _mode.Columns;

    /// <summary>实例棋盘行数（经典模式为 16）。</summary>
    public int BoardRows => _mode.Rows;

    /// <summary>正在下落的方块形状（自定义形状也能正确取得 4 个旋转态）。</summary>
    public PieceShape CurrentShape => _current;

    /// <summary>下一个方块形状，供预览显示。</summary>
    public PieceShape NextShape => _next;

    /// <summary>当前方块编号，等价于棋盘单元格里存的颜色编号。</summary>
    public int CurrentShapeId => _current.Id;

    /// <summary>下一个方块编号。</summary>
    public int NextShapeId => _next.Id;

    /// <summary>兼容旧接口：把当前形状编号当作 <see cref="PieceType"/> 使用（编号 1..7 与经典方块一致）。</summary>
    public PieceType Current => (PieceType)_current.Id;

    /// <summary>兼容旧接口：下一个方块类型。</summary>
    public PieceType Next => (PieceType)_next.Id;

    public int CurrentRotation { get; private set; }
    public int CurrentX { get; private set; }
    public int CurrentY { get; private set; }

    /// <summary>棋盘单元格：0 为空，其余为方块编号（经典方块等于 <see cref="PieceType"/> 的颜色编号）。</summary>
    public int this[int x, int y] => _board[y, x];

    /// <summary>当前等级的自动下落间隔（毫秒），由模式的等级曲线决定。</summary>
    public int DropIntervalMs => _mode.Levels.DropIntervalMs(Level);

    /// <summary>用经典模式创建一局，随机源为 7-bag（与原实现行为一致）。</summary>
    public GameState() : this(GameModes.Classic, new BagShapeSource(GameModes.Classic.Pieces, Random.Shared)) { }

    /// <summary>用经典模式 + 自定义方块生成器创建一局（兼容旧接口，便于旧测试注入确定序列）。</summary>
    public GameState(IPieceProvider provider)
        : this(GameModes.Classic, new LegacyPieceShapeSource(provider, GameModes.Classic.Pieces))
    {
    }

    /// <summary>用指定模式与方块来源创建一局。配置驱动/扩展架构的入口。</summary>
    public GameState(IGameMode mode, IShapeSource shapes)
    {
        _mode = mode ?? throw new ArgumentNullException(nameof(mode));
        _shapes = shapes ?? throw new ArgumentNullException(nameof(shapes));
        _board = new int[mode.Rows, mode.Columns];
        _next = _shapes.Next();
        Spawn();
    }

    private GameState(GameState source, bool clone)
    {
        _mode = source._mode;
        _shapes = source._shapes;                 // 形状与随机源可共享：形状不可变，随机源本身就是流式的
        _board = (int[,])source._board.Clone();
        Score = source.Score;
        Level = source.Level;
        Lines = source.Lines;
        IsGameOver = source.IsGameOver;
        IsPaused = source.IsPaused;
        _current = source._current;
        _next = source._next;
        CurrentRotation = source.CurrentRotation;
        CurrentX = source.CurrentX;
        CurrentY = source.CurrentY;
    }

    /// <summary>深拷贝当前游戏状态（棋盘是独立数组），两个状态互不影响。</summary>
    public GameState Clone() => new(this, clone: true);

    public bool MoveLeft() => !IsPaused && !IsGameOver && TryShift(-1, 0);

    public bool MoveRight() => !IsPaused && !IsGameOver && TryShift(1, 0);

    /// <summary>顺时针旋转 90°，失败时依次尝试水平踢墙。</summary>
    public bool Rotate()
    {
        if (IsPaused || IsGameOver)
            return false;

        int newRotation = (CurrentRotation + 1) % 4;
        foreach (int kick in RotationKicks)
        {
            if (!Collides(_current, newRotation, CurrentX + kick, CurrentY))
            {
                CurrentRotation = newRotation;
                CurrentX += kick;
                return true;
            }
        }
        return false;
    }

    /// <summary>软降一格；到底则锁定并生成下一个方块。</summary>
    public bool SoftDrop() => Tick();

    /// <summary>一个重力步：能下移则下移，否则锁定当前方块。</summary>
    public bool Tick()
    {
        if (IsPaused || IsGameOver)
            return false;
        if (TryShift(0, 1))
            return true;
        LockCurrent();
        return false;
    }

    /// <summary>硬降：直落到底并立即锁定。</summary>
    public void HardDrop()
    {
        if (IsPaused || IsGameOver)
            return;
        while (TryShift(0, 1)) { }
        LockCurrent();
    }

    public void TogglePause()
    {
        if (!IsGameOver)
            IsPaused = !IsPaused;
    }

    private bool TryShift(int dx, int dy)
    {
        if (Collides(_current, CurrentRotation, CurrentX + dx, CurrentY + dy))
            return false;
        CurrentX += dx;
        CurrentY += dy;
        return true;
    }

    private bool Collides(PieceShape shape, int rotation, int x, int y)
    {
        foreach (var cell in shape.CellsAt(rotation))
        {
            int bx = x + cell.X;
            int by = y + cell.Y;
            if (bx < 0 || bx >= _mode.Columns || by >= _mode.Rows)
                return true;
            if (by >= 0 && _board[by, bx] != 0)
                return true;
        }
        return false;
    }

    private void LockCurrent()
    {
        foreach (var cell in _current.CellsAt(CurrentRotation))
            _board[CurrentY + cell.Y, CurrentX + cell.X] = _current.Id;

        int cleared = ClearFullRows();
        Lines += cleared;

        // 计分规则由模式提供：经典模式为 100×k；阶梯/加权规则同样走这里。
        int gained = _mode.Scoring.ScoreFor(cleared, Level, Lines);
        long total = (long)Score + Math.Max(0, gained);
        Score = (int)Math.Clamp(total, 0, int.MaxValue);

        Level = _mode.Levels.LevelFor(Lines);

        Spawn();
    }

    private int ClearFullRows()
    {
        int cleared = 0;
        for (int y = _mode.Rows - 1; y >= 0; y--)
        {
            bool full = true;
            for (int x = 0; x < _mode.Columns; x++)
            {
                if (_board[y, x] == 0)
                {
                    full = false;
                    break;
                }
            }
            if (!full)
                continue;

            for (int yy = y; yy > 0; yy--)
                for (int x = 0; x < _mode.Columns; x++)
                    _board[yy, x] = _board[yy - 1, x];
            for (int x = 0; x < _mode.Columns; x++)
                _board[0, x] = 0;

            cleared++;
            y++; // 上方行已整体下移，原位置需重新检查
        }
        return cleared;
    }

    private void Spawn()
    {
        _current = _next;
        _next = _shapes.Next();
        CurrentRotation = 0;
        CurrentX = (_mode.Columns - _current.BoxSize) / 2;
        CurrentY = 0;
        if (Collides(_current, CurrentRotation, CurrentX, CurrentY))
            IsGameOver = true;
    }

    // ---- 测试辅助方法（仅测试程序集可见）----
    internal void SetCell(int x, int y, PieceType type) => _board[y, x] = (int)type;

    /// <summary>测试辅助：按任意方块编号填格子（自定义形状编号 8 以上也能用）。</summary>
    internal void SetCell(int x, int y, int shapeId) => _board[y, x] = shapeId;

    internal void ForcePosition(PieceType type, int rotation, int x, int y)
    {
        _current = _mode.Pieces.Find((int)type)
                   ?? throw new ArgumentException($"当前模式的方块库中没有 {type}。", nameof(type));
        CurrentRotation = rotation;
        CurrentX = x;
        CurrentY = y;
    }

    /// <summary>测试辅助：把当前方块换成任意形状（自定义形状也能直接摆到指定位置）。</summary>
    internal void ForceShape(PieceShape shape, int rotation, int x, int y)
    {
        _current = shape ?? throw new ArgumentNullException(nameof(shape));
        CurrentRotation = rotation;
        CurrentX = x;
        CurrentY = y;
    }
}
