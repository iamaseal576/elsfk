using Elsfk.Core;
using Xunit;

namespace Elsfk.Core.Tests;

/// <summary>游戏核心逻辑测试：碰撞、旋转、消行、计分、等级、暂停、游戏结束、状态克隆。</summary>
public class GameStateTests
{
    /// <summary>脚本化生成器：按队列出队，耗尽后回退为 O，保证测试确定。</summary>
    private sealed class ScriptedProvider : IPieceProvider
    {
        private readonly Queue<PieceType> _queue;
        public ScriptedProvider(params PieceType[] pieces) => _queue = new Queue<PieceType>(pieces);
        public PieceType Next() => _queue.Count > 0 ? _queue.Dequeue() : PieceType.O;
    }

    private static GameState NewGame(params PieceType[] pieces) =>
        new(new ScriptedProvider(pieces));

    // ---------- 碰撞 ----------

    [Fact]
    public void MoveLeft_AtLeftWall_BlockedAndPositionUnchanged()
    {
        var g = NewGame();
        g.ForcePosition(PieceType.O, 0, 0, 5);

        Assert.False(g.MoveLeft());
        Assert.Equal(0, g.CurrentX);
        Assert.Equal(5, g.CurrentY);
    }

    [Fact]
    public void MoveRight_BlockedByOccupiedCell_ReturnsFalse()
    {
        var g = NewGame();
        // O 在 (3,5)，右移一格后要占用 (5,6)，提前把它填上
        g.SetCell(5, 6, PieceType.I);
        g.ForcePosition(PieceType.O, 0, 3, 5);

        Assert.False(g.MoveRight());
        Assert.Equal(3, g.CurrentX);
    }

    [Fact]
    public void MoveRight_InOpenSpace_Succeeds()
    {
        var g = NewGame();
        g.ForcePosition(PieceType.T, 0, 4, 5);

        Assert.True(g.MoveRight());
        Assert.Equal(5, g.CurrentX);
    }

    // ---------- 旋转 ----------

    [Fact]
    public void Rotate_InOpenSpace_SucceedsAndChangesRotation()
    {
        var g = NewGame();
        g.ForcePosition(PieceType.T, 0, 4, 5);

        Assert.True(g.Rotate());
        Assert.Equal(1, g.CurrentRotation);
    }

    [Fact]
    public void Rotate_NearFloor_NoRotationFits_ReturnsFalseAndKeepsState()
    {
        var g = NewGame();
        // 横 T 落在底部两行，任何踢墙都无法让旋转后 3 行高的形态放得下
        g.ForcePosition(PieceType.T, 0, 4, GameState.Rows - 2);

        Assert.False(g.Rotate());
        Assert.Equal(0, g.CurrentRotation);
        Assert.Equal(4, g.CurrentX);
    }

    // ---------- 锁定与消行 ----------

    [Fact]
    public void Tick_OnFloor_LocksPieceIntoBoard()
    {
        var g = NewGame();
        g.ForcePosition(PieceType.O, 0, 4, GameState.Rows - 2);

        Assert.False(g.Tick()); // 无法下移 → 立即锁定
        Assert.Equal((int)PieceType.O, g[4, GameState.Rows - 1]);
        Assert.Equal((int)PieceType.O, g[5, GameState.Rows - 1]);
        Assert.False(g.IsGameOver);
    }

    [Fact]
    public void ClearLine_SingleLine_Scores100AndShiftsRowsDown()
    {
        var g = NewGame();
        for (int x = 0; x < GameState.Columns; x++)
            if (x != 4 && x != 5)
                g.SetCell(x, GameState.Rows - 1, PieceType.I); // 底行只差 (4,15),(5,15)
        g.SetCell(0, GameState.Rows - 2, PieceType.L);          // 哨兵：应随消行下移一行
        g.ForcePosition(PieceType.O, 0, 4, GameState.Rows - 2); // O 恰好补齐缺口

        g.Tick();

        Assert.Equal(100, g.Score);
        Assert.Equal(1, g.Lines);
        Assert.Equal(1, g.Level);
        Assert.Equal((int)PieceType.L, g[0, GameState.Rows - 1]); // 上方行整体下移
        Assert.Equal(0, g[GameState.Columns - 1, GameState.Rows - 1]);
        Assert.False(g.IsGameOver);
    }

    [Fact]
    public void ClearLines_Tetris_Scores400ForFourLines()
    {
        var g = NewGame();
        for (int y = GameState.Rows - 4; y < GameState.Rows; y++)
            for (int x = 0; x < GameState.Columns - 1; x++)
                g.SetCell(x, y, PieceType.Z); // 底部 4 行只差最右一列
        g.ForcePosition(PieceType.I, 1, GameState.Columns - 3, GameState.Rows - 4); // 竖直 I 补右列

        g.Tick();

        Assert.Equal(400, g.Score);
        Assert.Equal(4, g.Lines);
        Assert.Equal(0, g[0, GameState.Rows - 1]);
        Assert.False(g.IsGameOver);
    }

    [Fact]
    public void Scoring_Accumulates_AcrossMultipleClears()
    {
        var g = NewGame();
        for (int round = 0; round < 2; round++)
        {
            for (int x = 0; x < GameState.Columns; x++)
                if (x != 4 && x != 5)
                    g.SetCell(x, GameState.Rows - 1, PieceType.J);
            g.ForcePosition(PieceType.O, 0, 4, GameState.Rows - 2);
            g.Tick();
        }

        Assert.Equal(200, g.Score); // 100 × 2 次
        Assert.Equal(2, g.Lines);
    }

    // ---------- 等级加速 ----------

    [Fact]
    public void Level_IncreasesAndFallsFaster_EveryTenLines()
    {
        var g = NewGame();
        int initialInterval = g.DropIntervalMs;

        for (int round = 0; round < 3; round++) // 3 次 Tetris = 12 行
        {
            for (int y = GameState.Rows - 4; y < GameState.Rows; y++)
                for (int x = 0; x < GameState.Columns - 1; x++)
                    g.SetCell(x, y, PieceType.J);
            g.ForcePosition(PieceType.I, 1, GameState.Columns - 3, GameState.Rows - 4);
            g.Tick();
        }

        Assert.Equal(12, g.Lines);
        Assert.Equal(2, g.Level);
        Assert.Equal(1200, g.Score);
        Assert.True(g.DropIntervalMs < initialInterval);
        Assert.False(g.IsGameOver);
    }

    // ---------- 硬降 ----------

    [Fact]
    public void HardDrop_FallsStraightToFloorAndLocks()
    {
        var g = NewGame();
        g.ForcePosition(PieceType.T, 0, 4, 5);

        g.HardDrop();

        Assert.Equal(0, g.Score); // 无消行不得分
        Assert.Equal((int)PieceType.T, g[5, GameState.Rows - 2]);
        Assert.Equal((int)PieceType.T, g[4, GameState.Rows - 1]);
        Assert.Equal((int)PieceType.T, g[5, GameState.Rows - 1]);
        Assert.Equal((int)PieceType.T, g[6, GameState.Rows - 1]);
        Assert.Equal(0, g.CurrentY); // 已生成新方块
        Assert.False(g.IsGameOver);
    }

    // ---------- 游戏结束 ----------

    [Fact]
    public void GameOver_WhenSpawnAreaBlocked_AndInputsIgnored()
    {
        var g = NewGame(PieceType.I);
        // 封死下一个 O 的出生点 (5,0),(6,0),(5,1),(6,1)
        g.SetCell(5, 0, PieceType.I);
        g.SetCell(6, 0, PieceType.I);
        g.SetCell(5, 1, PieceType.I);
        g.SetCell(6, 1, PieceType.I);
        g.ForcePosition(PieceType.O, 0, 4, GameState.Rows - 2);

        g.Tick(); // 锁定后生成新方块失败

        Assert.True(g.IsGameOver);
        Assert.False(g.MoveLeft());
        Assert.False(g.Rotate());
        Assert.False(g.Tick());
    }

    // ---------- 暂停 ----------

    [Fact]
    public void Pause_BlocksMovementRotationAndGravity()
    {
        var g = NewGame();
        g.ForcePosition(PieceType.T, 0, 4, 5);

        g.TogglePause();
        Assert.True(g.IsPaused);
        Assert.False(g.MoveLeft());
        Assert.False(g.Rotate());
        Assert.False(g.Tick());
        Assert.Equal(4, g.CurrentX);
        Assert.Equal(5, g.CurrentY);

        g.TogglePause();
        Assert.False(g.IsPaused);
        Assert.True(g.Tick());
        Assert.Equal(6, g.CurrentY);
    }

    // ---------- 状态克隆 ----------

    [Fact]
    public void Clone_IsDeepAndIndependentFromOriginal()
    {
        var g = NewGame();
        for (int x = 0; x < GameState.Columns; x++)
            if (x != 4 && x != 5)
                g.SetCell(x, GameState.Rows - 1, PieceType.I);
        g.ForcePosition(PieceType.O, 0, 4, GameState.Rows - 2);
        g.Tick(); // 消 1 行，Score = 100
        Assert.Equal(100, g.Score);

        var clone = g.Clone();

        // 初始完全一致
        Assert.Equal(100, clone.Score);
        Assert.Equal(1, clone.Lines);
        Assert.Equal(g.CurrentX, clone.CurrentX);
        Assert.Equal(g.CurrentY, clone.CurrentY);

        // 修改克隆体不影响本体
        clone.MoveLeft();
        Assert.Equal(g.CurrentX - 1, clone.CurrentX);
        clone.SetCell(0, 0, PieceType.L);
        Assert.Equal((int)PieceType.L, clone[0, 0]);
        Assert.Equal(0, g[0, 0]);
        Assert.Equal(100, g.Score);
    }
}
