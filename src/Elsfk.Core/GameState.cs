namespace Elsfk.Core;

/// <summary>
/// 俄罗斯方块游戏状态（纯逻辑，不依赖任何界面）。
/// 棋盘 12 列 × 16 行；一次消 k 行得 100×k 分；每消 10 行升 1 级并加速。
/// 可通过 <see cref="Clone"/> 独立复制，克隆体与本体互不影响。
/// </summary>
public sealed class GameState
{
    public const int Columns = 12;
    public const int Rows = 16;

    /// <summary>旋转失败时的水平踢墙尝试偏移。</summary>
    private static readonly int[] RotationKicks = { 0, -1, 1, -2, 2 };

    private readonly int[,] _board = new int[Rows, Columns];
    private readonly IPieceProvider _provider;

    public int Score { get; private set; }
    public int Level { get; private set; } = 1;
    public int Lines { get; private set; }
    public bool IsGameOver { get; private set; }
    public bool IsPaused { get; private set; }

    public PieceType Current { get; private set; }
    public PieceType Next { get; private set; }
    public int CurrentRotation { get; private set; }
    public int CurrentX { get; private set; }
    public int CurrentY { get; private set; }

    /// <summary>棋盘单元格：0 为空，其余为 <see cref="PieceType"/> 颜色编号。</summary>
    public int this[int x, int y] => _board[y, x];

    /// <summary>当前等级的自动下落间隔（毫秒），等级越高越快。</summary>
    public int DropIntervalMs => Math.Max(60, 800 - (Level - 1) * 70);

    public GameState() : this(new SevenBagProvider()) { }

    public GameState(IPieceProvider provider)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        Next = _provider.Next();
        Spawn();
    }

    private GameState(GameState source)
    {
        _board = (int[,])source._board.Clone();
        _provider = source._provider;
        Score = source.Score;
        Level = source.Level;
        Lines = source.Lines;
        IsGameOver = source.IsGameOver;
        IsPaused = source.IsPaused;
        Current = source.Current;
        Next = source.Next;
        CurrentRotation = source.CurrentRotation;
        CurrentX = source.CurrentX;
        CurrentY = source.CurrentY;
    }

    /// <summary>深拷贝当前游戏状态，两个状态互不影响。</summary>
    public GameState Clone() => new GameState(this);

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
            if (!Collides(Current, newRotation, CurrentX + kick, CurrentY))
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
        if (Collides(Current, CurrentRotation, CurrentX + dx, CurrentY + dy))
            return false;
        CurrentX += dx;
        CurrentY += dy;
        return true;
    }

    private bool Collides(PieceType type, int rotation, int x, int y)
    {
        foreach (var cell in Piece.GetCells(type, rotation))
        {
            int bx = x + cell.X;
            int by = y + cell.Y;
            if (bx < 0 || bx >= Columns || by >= Rows)
                return true;
            if (by >= 0 && _board[by, bx] != 0)
                return true;
        }
        return false;
    }

    private void LockCurrent()
    {
        foreach (var cell in Piece.GetCells(Current, CurrentRotation))
            _board[CurrentY + cell.Y, CurrentX + cell.X] = (int)Current;

        int cleared = ClearFullRows();
        Lines += cleared;
        Score += 100 * cleared;          // 计分规则：一次消 k 行得 100×k 分
        Level = 1 + Lines / 10;          // 每 10 行升 1 级

        Spawn();
    }

    private int ClearFullRows()
    {
        int cleared = 0;
        for (int y = Rows - 1; y >= 0; y--)
        {
            bool full = true;
            for (int x = 0; x < Columns; x++)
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
                for (int x = 0; x < Columns; x++)
                    _board[yy, x] = _board[yy - 1, x];
            for (int x = 0; x < Columns; x++)
                _board[0, x] = 0;

            cleared++;
            y++; // 上方行已整体下移，原位置需重新检查
        }
        return cleared;
    }

    private void Spawn()
    {
        Current = Next;
        Next = _provider.Next();
        CurrentRotation = 0;
        CurrentX = (Columns - Piece.BoxSize(Current)) / 2;
        CurrentY = 0;
        if (Collides(Current, CurrentRotation, CurrentX, CurrentY))
            IsGameOver = true;
    }

    // ---- 测试辅助方法（仅测试程序集可见）----
    internal void SetCell(int x, int y, PieceType type) => _board[y, x] = (int)type;
    internal void ForcePosition(PieceType type, int rotation, int x, int y)
    {
        Current = type;
        CurrentRotation = rotation;
        CurrentX = x;
        CurrentY = y;
    }
}
