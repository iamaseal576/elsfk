using System.Text;
using Elsfk.Core;
using Elsfk.Core.Scores;
using Elsfk.Core.Storage;

namespace Elsfk.ConsoleApp;

/// <summary>
/// 控制台渲染器：只读取 GameState / 成绩数据，不修改任何游戏逻辑。
/// 渲染规则（防止中文终端下画面错位与持续滚动）：
///  1. 棋盘与边框只用 ASCII 字符——中文控制台字体会把"│ ─ █ ·"等
///     模糊宽度字符渲染成双宽，使整行超出窗口宽度而自动换行，进而导致缓冲区滚动；
///  2. 面板中文按"显示宽度"（汉字/全角=2 列）补齐，而不是按字符数；
///  3. 帧的最后一行不写换行符，避免缓冲区较矮的终端每帧被滚动一行。
/// </summary>
internal sealed class ConsoleRenderer
{
    private const int BoxWidth = 66;

    private static readonly ConsoleColor[] PieceColors =
    {
        ConsoleColor.Black,      // 0 = 空（未使用）
        ConsoleColor.Cyan,       // I
        ConsoleColor.Yellow,     // O
        ConsoleColor.Magenta,    // T
        ConsoleColor.Green,      // S
        ConsoleColor.Red,        // Z
        ConsoleColor.Blue,       // J
        ConsoleColor.DarkYellow, // L
    };

    /// <summary>整帧重绘：棋盘（含下落中方块叠加）+ 右侧信息面板 + 底部提示行。</summary>
    public void Draw(GameState game, int highScore, string bottomMessage, string? warning = null)
    {
        SafeSetCursor();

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
            DrawPanelLine(game, highScore, previewCells, y, warning);
        }

        BorderLine("+" + new string('-', GameState.Columns * 2) + "+");
        Console.ForegroundColor = ConsoleColor.Gray;
        Console.Write(FitDisplay(bottomMessage ?? string.Empty, 58)); // 最后一行不换行
    }

    /// <summary>开始界面：最高分、最近 5 条记录、操作说明和存储状态。</summary>
    public void DrawStart(
        int highScore,
        int totalGames,
        IReadOnlyList<GameRecord> top,
        ScoreStorageStatus status,
        StorageLocation location,
        string? extraNotice)
    {
        SafeClear();
        BoxTop();

        Console.ForegroundColor = ConsoleColor.Cyan;
        BoxLine(CenterDisplay("俄 罗 斯 方 块", BoxWidth - 2));
        Console.ForegroundColor = ConsoleColor.Gray;
        BoxTop();

        BoxLine($"  最高分: 0x{highScore:X}    历史成绩: {totalGames} 局");
        BoxLine($"  数据状态: {(status.IsAvailable ? "正常" : "降级（本次成绩仅保存在内存）")}");
        BoxTop();

        BoxLine("  排行榜（前 5 名）");
        BoxHeader();
        if (top.Count == 0)
        {
            BoxLine("  暂无记录，开始第一局吧。");
        }
        else
        {
            for (int i = 0; i < top.Count && i < 5; i++)
                BoxLine(FormatRankRow(i + 1, top[i]));
        }

        BoxTop();
        BoxLine(CenterDisplay("Enter / 空格 开始    L 刷新    Esc 退出", BoxWidth - 2));
        string? notice = CombineNotices(location.Warning, status.Message, extraNotice);
        if (notice is not null)
            BoxLine("  [!] " + notice);
        BoxLine("  数据目录: " + ShortenPath(location.DataDirectory, 50));
        BoxBottom(newline: false);
        Console.ForegroundColor = ConsoleColor.Gray;
    }

    /// <summary>排行榜页：前 10 名。按任意键由调用方负责返回。</summary>
    public void DrawLeaderboard(
        IReadOnlyList<GameRecord> top,
        int highScore,
        ScoreStorageStatus status,
        string footer)
    {
        SafeClear();
        BoxTop();

        Console.ForegroundColor = ConsoleColor.Cyan;
        BoxLine(CenterDisplay("历 史 排 行 榜", BoxWidth - 2));
        Console.ForegroundColor = ConsoleColor.Gray;
        BoxTop();

        BoxLine($"  最高分: 0x{highScore:X}    数据状态: {(status.IsAvailable ? "正常" : "降级")}");
        BoxHeader();
        if (top.Count == 0)
        {
            BoxLine("  暂无历史记录。");
        }
        else
        {
            for (int i = 0; i < top.Count && i < 10; i++)
                BoxLine(FormatRankRow(i + 1, top[i]));
        }

        BoxTop();
        if (!string.IsNullOrWhiteSpace(status.Message))
            BoxLine("  [!] " + status.Message);
        BoxLine(CenterDisplay(footer, BoxWidth - 2));
        BoxBottom(newline: false);
        Console.ForegroundColor = ConsoleColor.Gray;
    }

    private static string FormatRankRow(int rank, GameRecord record)
    {
        string score = "0x" + Math.Max(0, record.Score).ToString("X");
        string date = record.PlayedAt == DateTimeOffset.MinValue
            ? "未知"
            : record.PlayedAt.ToLocalTime().ToString("yyyy-MM-dd");

        return "  " + rank.ToString().PadLeft(2) + "  " +
               FitDisplay(record.PlayerName, 18) + "  " +
               score.PadLeft(10) + "  " +
               record.Level.ToString().PadLeft(4) + "  " +
               record.Lines.ToString().PadLeft(4) + "  " +
               date.PadLeft(10);
    }

    private static void BoxHeader()
    {
        // 每列宽度与 FormatRankRow 对应，确保中文表头和数据对齐。
        BoxLine("  #   玩家                分数        等级  消行  日期");
    }

    private static void DrawPanelLine(
        GameState game, int highScore, IReadOnlyList<Cell> previewCells, int y, string? warning)
    {
        string text;
        var color = ConsoleColor.Gray;

        if (y == 0) text = $"分数: 0x{game.Score:X}";
        else if (y == 1) text = $"最高: 0x{highScore:X}";
        else if (y == 2) text = $"等级: {game.Level}   行数: {game.Lines}";
        else if (y == 4) text = "<>  移动    ^  旋转";
        else if (y == 5) text = "v   软降    空格 硬降";
        else if (y == 6) text = "P   暂停    L 排行榜";
        else if (y == 7) text = "Esc 退出";
        else if (y == 9) text = "下一个:";
        else if (y is >= 10 and <= 13)
        {
            text = PreviewLine(previewCells, y - 10);
            color = PieceColors[(int)game.Next];
        }
        else if (y == 15 && !string.IsNullOrWhiteSpace(warning)) text = "[!] " + warning;
        else if (y == 15 && game.IsPaused) text = "[已暂停]";
        else text = string.Empty;

        Console.ForegroundColor = color;
        Console.WriteLine(FitDisplay(text, 40));
    }

    private static string PreviewLine(IReadOnlyList<Cell> cells, int row)
    {
        var sb = new StringBuilder();
        for (int x = 0; x < 4; x++)
            sb.Append(cells.Any(c => c.X == x && c.Y == row) ? "[]" : "  ");
        return sb.ToString();
    }

    /// <summary>显示宽度：汉字/全角等“可靠双宽”字符记 2 列，其余记 1 列。</summary>
    internal static int DisplayWidth(string? s)
    {
        if (string.IsNullOrEmpty(s))
            return 0;

        int width = 0;
        foreach (var ch in s)
            width += CharDisplayWidth(ch);
        return width;
    }

    private static int CharDisplayWidth(char ch)
    {
        if (char.IsControl(ch))
            return 0;

        bool wide =
            (ch >= 0x4E00 && ch <= 0x9FFF) ||   // CJK 统一汉字
            (ch >= 0x3000 && ch <= 0x303E) ||   // CJK 标点
            (ch >= 0xFF00 && ch <= 0xFF60) ||   // 全角形式（！、：等）
            (ch >= 0xFFE0 && ch <= 0xFFE6);
        return wide ? 2 : 1;
    }

    /// <summary>按显示宽度右侧补空格；超宽时截断，保证绝不撑破终端一行。</summary>
    internal static string FitDisplay(string? s, int width)
    {
        if (width <= 0)
            return string.Empty;

        s ??= string.Empty;
        var sb = new StringBuilder(s.Length);
        int used = 0;
        foreach (var ch in s)
        {
            int charWidth = CharDisplayWidth(ch);
            if (used + charWidth > width)
                break;
            sb.Append(ch);
            used += charWidth;
        }

        if (used < width)
            sb.Append(' ', width - used);
        return sb.ToString();
    }

    private static string CenterDisplay(string s, int width)
    {
        int textWidth = DisplayWidth(s);
        if (textWidth >= width)
            return FitDisplay(s, width);

        int left = (width - textWidth) / 2;
        int right = width - textWidth - left;
        return new string(' ', left) + s + new string(' ', right);
    }

    private static string? CombineNotices(params string?[] messages)
    {
        var parts = messages
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .Select(message => message!.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return parts.Length == 0 ? null : string.Join("；", parts);
    }

    private static string ShortenPath(string path, int maxWidth)
    {
        if (DisplayWidth(path) <= maxWidth)
            return path;

        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string leaf = Path.GetFileName(trimmed);
        string shortened = "..." + Path.DirectorySeparatorChar + leaf;
        return DisplayWidth(shortened) <= maxWidth ? shortened : leaf;
    }

    private static void BoxTop() => BorderLine("+" + new string('-', BoxWidth - 2) + "+");

    private static void BoxLine(string content)
    {
        Console.ForegroundColor = ConsoleColor.Gray;
        Console.Write("|");
        Console.Write(FitDisplay(content, BoxWidth - 2));
        Console.WriteLine("|");
    }

    private static void BoxBottom(bool newline)
    {
        BorderLine("+" + new string('-', BoxWidth - 2) + "+", newline);
    }

    private static void BorderLine(string text, bool newline = true)
    {
        Console.ForegroundColor = ConsoleColor.DarkGray;
        if (newline)
            Console.WriteLine(text);
        else
            Console.Write(text);
    }

    private static void BorderInline(string text)
    {
        Console.ForegroundColor = ConsoleColor.DarkGray;
        Console.Write(text);
    }

    private static void SafeClear()
    {
        try { Console.Clear(); }
        catch (IOException) { }
        catch (PlatformNotSupportedException) { }
    }

    private static void SafeSetCursor()
    {
        try { Console.SetCursorPosition(0, 0); }
        catch (IOException) { }               // 输出被重定向时容忍失败
        catch (ArgumentOutOfRangeException) { } // 终端窗口过小
        catch (PlatformNotSupportedException) { }
    }
}
