namespace Elsfk.Core;

/// <summary>方块类型（值同时用作棋盘单元格颜色编号，0 表示空）。</summary>
public enum PieceType : byte
{
    Empty = 0,
    I = 1,
    O = 2,
    T = 3,
    S = 4,
    Z = 5,
    J = 6,
    L = 7
}

/// <summary>包围盒内的相对坐标（X 向右、Y 向下）。</summary>
public readonly record struct Cell(int X, int Y);

/// <summary>7 种方形的静态形状表：每种预生成顺时针 90° 的 4 个旋转态。</summary>
public static class Piece
{
    private static readonly Cell[][][] CellsByRotation = BuildShapes();

    /// <summary>旋转包围盒边长：I 为 4，O 为 2，其余为 3。</summary>
    public static int BoxSize(PieceType type) => type switch
    {
        PieceType.I => 4,
        PieceType.O => 2,
        _ => 3
    };

    /// <summary>取某个旋转态（0..3，自动归一化）的 4 个相对坐标。</summary>
    public static IReadOnlyList<Cell> GetCells(PieceType type, int rotation)
        => CellsByRotation[(int)type][((rotation % 4) + 4) % 4];

    private static Cell[][][] BuildShapes()
    {
        var bases = new Dictionary<PieceType, Cell[]>
        {
            [PieceType.I] = new[] { new Cell(0, 1), new Cell(1, 1), new Cell(2, 1), new Cell(3, 1) },
            [PieceType.O] = new[] { new Cell(0, 0), new Cell(1, 0), new Cell(0, 1), new Cell(1, 1) },
            [PieceType.T] = new[] { new Cell(1, 0), new Cell(0, 1), new Cell(1, 1), new Cell(2, 1) },
            [PieceType.S] = new[] { new Cell(1, 0), new Cell(2, 0), new Cell(0, 1), new Cell(1, 1) },
            [PieceType.Z] = new[] { new Cell(0, 0), new Cell(1, 0), new Cell(1, 1), new Cell(2, 1) },
            [PieceType.J] = new[] { new Cell(0, 0), new Cell(0, 1), new Cell(1, 1), new Cell(2, 1) },
            [PieceType.L] = new[] { new Cell(2, 0), new Cell(0, 1), new Cell(1, 1), new Cell(2, 1) },
        };

        var result = new Cell[8][][];
        foreach (var (type, baseCells) in bases)
        {
            int n = BoxSize(type);
            var rotations = new Cell[4][];
            rotations[0] = baseCells;
            for (int r = 1; r < 4; r++)
            {
                // N×N 包围盒内顺时针旋转 90°：(x, y) -> (N-1-y, x)
                rotations[r] = rotations[r - 1]
                    .Select(c => new Cell(n - 1 - c.Y, c.X))
                    .OrderBy(c => c.X).ThenBy(c => c.Y)
                    .ToArray();
            }
            result[(int)type] = rotations;
        }
        return result;
    }
}
