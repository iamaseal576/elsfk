using System.Text;
using Elsfk.Core;

namespace Elsfk.ConsoleApp;

/// <summary>
/// 控制台渲染器：只读取 GameState，不修改任何游戏逻辑。
/// 渲染规则（防止中文终端下画面错位与持续滚动）：
///  1. 棋盘与边框只用 ASCII 字符——中文控制台字体会把"│ ─ █ ·"等
///     模糊宽度字符渲染成双宽，使整行超出窗口宽度而自动换行，进而导致缓冲区滚动；
///  2. 面板中文按"显示宽度"（汉字/全角=2 列）补齐，而不是按字符数；
///  3. 帧的最后一行不写换行符，避免缓冲区较矮的终端每帧被滚动一行。
/// </summary>
internal sealed class ConsoleRenderer
{
    private static readonly ConsoleColor[] PieceColors =
    {
        ConsoleColor.Black,      // 0 = 空（未使用）
        ConsoleColor.Cyan,       // I
        ConsoleColor.Yellow,     // O
        ConsoleColor.Magenta,   // T
        ConsoleColor.Green,      // S
        ConsoleColor.Red,        // Z
        ConsoleColor.Blue,       // J
        ConsoleColor.DarkYellow, // L
    };

    /// <summary>整帧重绘：棋盘（含下落中方块叠加）+ 右侧信息面板 + 底部提示行。</summary>
    public void Draw(GameState game, int highScore, string bottomMessage)
    {
        try { Console.SetCursorPosition(0, 0); }
        catch (IOException) { } // 输出被重定向时容忍失败

        BorderLine("+" + new string('-', GameState.Columns * 2) + "+");
        var previewCells = Piece.GetCells(game.Next, 0);

        for (int y = 0; y < GameState.Rows; y++)
        {
            BorderInline("|");   // 左边框：不换行（换行会把一行棋盘拆成多行）
            for (int x = 0; x < GameState.Columns; x++)
            {
                int cell = game[x, y];
                if (cell == 0 && !game.IsGameOver)
                {
                    foreach (var c in Piece.GetCells(game.Current, game.CurrentRotation))
                    {
                        if (game.CurrentX + c.X == x && game.CurrentY + c.Y == y)
                        {
                            cell = (int)game.Current;
                            break;
                        }
                    }
                }

                if (cell == 0)
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.Write("..");
                }
                else
                {
                    Console.ForegroundColor = PieceColors[cell];
                    Console.Write("[]");
                }
            }
            BorderInline("| ");  // 右边框
            DrawPanelLine(game, highScore, previewCells, y);
        }

        BorderLine("+" + new string('-', GameState.Columns * 2) + "+");
        Console.ForegroundColor = ConsoleColor.Gray;
        Console.Write(PadDisplay(bottomMessage ?? string.Empty, 58)); // 最后一行不换行
    }

    private static void DrawPanelLine(GameState game, int highScore, IReadOnlyList<Cell> previewCells, int y)
    {
        string text;
        var color = ConsoleColor.Gray;

        if (y == 0) text = $"分数: 0x{game.Score:X}";
        else if (y == 1) text = $"最高: 0x{highScore:X}";
        else if (y == 2) text = $"等级: {game.Level}   行数: {game.Lines}";
        else if (y == 4) text = "<>  移动    ^  旋转";
        else if (y == 5) text = "v   软降    空格 硬降";
        else if (y == 6) text = "P   暂停    Esc 退出";
        else if (y == 8) text = "下一个:";
        else if (y is >= 9 and <= 12)
        {
            text = PreviewLine(previewCells, y - 9);
            color = PieceColors[(int)game.Next];
        }
        else if (y == 14 && game.IsPaused) text = "[已暂停]";
        else text = string.Empty;

        Console.ForegroundColor = color;
        Console.WriteLine(PadDisplay(text, 40));
    }

    private static string PreviewLine(IReadOnlyList<Cell> cells, int row)
    {
        var sb = new StringBuilder();
        for (int x = 0; x < 4; x++)
            sb.Append(cells.Any(c => c.X == x && c.Y == row) ? "[]" : "  ");
        return sb.ToString();
    }

    /// <summary>显示宽度：汉字/全角等“可靠双宽”字符记 2 列，其余记 1 列。</summary>
    private static int DisplayWidth(string s)
    {
        int width = 0;
        foreach (var ch in s)
        {
            bool wide =
                (ch >= 0x4E00 && ch <= 0x9FFF) ||   // CJK 统一汉字
                (ch >= 0x3000 && ch <= 0x303E) ||   // CJK 标点
                (ch >= 0xFF00 && ch <= 0xFF60) ||   // 全角形式（！、：等）
                (ch >= 0xFFE0 && ch <= 0xFFE6);
            width += wide ? 2 : 1;
        }
        return width;
    }

    /// <summary>按显示宽度右侧补空格（替代按字符数的 PadRight）。</summary>
    private static string PadDisplay(string s, int width)
    {
        int w = DisplayWidth(s);
        return w >= width ? s : s + new string(' ', width - w);
    }

    private static void BorderLine(string text)
    {
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.WriteLine(text);
    }

    private static void BorderInline(string text)
    {
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.Write(text);
    }
}
