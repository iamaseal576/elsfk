namespace Elsfk.Core.Extensibility;

/// <summary>
/// 形状几何运算。旋转规则与经典 <see cref="Piece"/> 完全一致：
/// 在 N×N 包围盒内顺时针旋转 90°，<c>(x, y) -&gt; (N-1-y, x)</c>。
/// 抽成独立静态类，是为了让“自定义形状”和“经典形状”走同一套算法，
/// 避免两处实现漂移（经典形状测试可以同时守住两边）。
/// </summary>
public static class ShapeGeometry
{
    /// <summary>顺时针旋转 90°；结果按 X、Y 排序，保证枚举顺序稳定、便于断言。</summary>
    public static Cell[] RotateClockwise(IReadOnlyList<Cell> cells, int boxSize)
    {
        if (cells is null)
            throw new ArgumentNullException(nameof(cells));
        if (boxSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(boxSize), boxSize, "包围盒边长必须为正数。");

        var rotated = new List<Cell>(cells.Count);
        foreach (var cell in cells)
            rotated.Add(new Cell(boxSize - 1 - cell.Y, cell.X));

        rotated.Sort(static (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        return rotated.ToArray();
    }

    /// <summary>生成 4 个旋转态；第 0 个保持原始坐标顺序。</summary>
    public static Cell[][] BuildRotations(IReadOnlyList<Cell> cells, int boxSize)
    {
        var rotations = new Cell[4][];
        rotations[0] = cells.ToArray();
        for (int rotation = 1; rotation < 4; rotation++)
            rotations[rotation] = RotateClockwise(rotations[rotation - 1], boxSize);
        return rotations;
    }

    /// <summary>把形状渲染成文本（调试/文档用），空位用 <c>.</c>。</summary>
    public static string ToText(IReadOnlyList<Cell> cells, int boxSize)
    {
        var lines = new List<string>(boxSize);
        for (int y = 0; y < boxSize; y++)
        {
            var line = new char[boxSize];
            for (int x = 0; x < boxSize; x++)
            {
                bool filled = false;
                foreach (var cell in cells)
                {
                    if (cell.X == x && cell.Y == y)
                    {
                        filled = true;
                        break;
                    }
                }
                line[x] = filled ? '#' : '.';
            }
            lines.Add(new string(line));
        }
        return string.Join(Environment.NewLine, lines);
    }
}
