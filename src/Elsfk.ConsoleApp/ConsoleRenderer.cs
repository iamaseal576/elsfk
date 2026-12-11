using System.Text;
using Elsfk.Core;
using Elsfk.Core.Extensibility;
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
/// 扩展架构改动：棋盘尺寸、方块形状、下一步预览与配色都来自
/// <see cref="GameState.Mode"/>，所以配置出来的新模式不需要单独写渲染代码。
/// </summary>
internal sealed class ConsoleRenderer
{
    private const int BoxWidth = 66;
    private const int MinPanelWidth = 28;

    /// <summary>形状没有配置颜色时的备用调色板（按方块顺序循环）。</summary>
    private static readonly ConsoleColor[] FallbackColors =
    {
        ConsoleColor.Cyan, ConsoleColor.Yellow, ConsoleColor.Magenta, ConsoleColor.Green,
        ConsoleColor.Red, ConsoleColor.Blue, ConsoleColor.DarkYellow, ConsoleColor.DarkCyan,
        ConsoleColor.DarkGreen, ConsoleColor.DarkMagenta, ConsoleColor.DarkRed, ConsoleColor.Gray
    };

    private readonly Dictionary<int, ConsoleColor> _palette = new();
    private IPieceCatalog? _paletteSource;

    /// <summary>整帧重绘：棋盘（含下落中方块叠加）+ 右侧信息面板 + 底部提示行。</summary>
    public void Draw(GameState game, int highScore, string bottomMessage, string? warning = null)
    {
        EnsurePalette(game.Mode.Pieces);
        SafeSetCursor();

        int boardWidth = game.BoardColumns * 2 + 2;
        int panelWidth = Math.Max(MinPanelWidth, BoxWidth - boardWidth);
        var panel = BuildPanel(game, highScore, warning, panelWidth);

        BorderLine("+" + new string('-', game.BoardColumns * 2) + "+");

        for (int y = 0; y < game.BoardRows; y++)
        {
            BorderInline("|");   // 左边框：不换行（换行会把一行棋盘拆成多行）
            for (int x = 0; x < game.BoardColumns; x++)
            {
                int cell = game[x, y];
                if (cell == 0 && !game.IsGameOver)
                {
                    foreach (var c in game.CurrentShape.CellsAt(game.CurrentRotation))
                    {
                        if (game.CurrentX + c.X == x && game.CurrentY + c.Y == y)
                        {
                            cell = game.CurrentShapeId;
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
                    Console.ForegroundColor = ColorOf(cell);
                    Console.Write("[]");
                }
            }
            BorderInline("| ");  // 右边框

            (string text, ConsoleColor color) line = y < panel.Count
                ? panel[y]
                : (string.Empty, ConsoleColor.Gray);
            Console.ForegroundColor = line.color;
            Console.WriteLine(FitDisplay(line.text, panelWidth));
        }

        BorderLine("+" + new string('-', game.BoardColumns * 2) + "+");
        Console.ForegroundColor = ConsoleColor.Gray;
        // 最后一行不换行，避免缓冲区较矮的终端每帧滚动一行。
        Console.Write(FitDisplay(bottomMessage ?? string.Empty, Math.Max(20, boardWidth + panelWidth - 8)));
    }

    /// <summary>开始界面：最高分、最近 5 条记录、操作说明、模式与配置来源、存储状态。</summary>
    public void DrawStart(
        int highScore,
        int totalGames,
        IReadOnlyList<GameRecord> top,
        ScoreStorageStatus status,
        StorageLocation location,
        string? extraNotice,
        string? modeLine = null,
        string? configLine = null)
    {
        SafeClear();
        BoxTop();

        Console.ForegroundColor = ConsoleColor.Cyan;
        BoxLine(CenterDisplay("俄 罗 斯 方 块", BoxWidth - 2));
        Console.ForegroundColor = ConsoleColor.Gray;
        BoxTop();

        BoxLine($"  最高分: 0x{highScore:X}    历史成绩: {totalGames} 局");
        BoxLine($"  数据状态: {(status.IsAvailable ? "正常" : "降级（本次成绩仅保存在内存）")}");
        if (!string.IsNullOrWhiteSpace(modeLine))
            BoxLine("  游戏模式: " + modeLine);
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
        BoxLine(CenterDisplay("Enter / 空格 开始    M 切换模式    L 刷新    Esc 退出", BoxWidth - 2));
        string? notice = CombineNotices(location.Warning, status.Message, extraNotice);
        if (notice is not null)
            BoxLine("  [!] " + notice);
        if (!string.IsNullOrWhiteSpace(configLine))
            BoxLine("  扩展配置: " + configLine);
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

    /// <summary>
    /// 右侧面板按棋盘高度动态排版：
    /// 经典 16 行时行号与原版完全一致（分数/最高/等级/操作说明/预览/警告），
    /// 行数更少或更多的模式会自动压缩说明区，保证不越界。
    /// </summary>
    private List<(string Text, ConsoleColor Color)> BuildPanel(
        GameState game, int highScore, string? warning, int panelWidth)
    {
        int rows = game.BoardRows;
        var panel = new List<(string Text, ConsoleColor Color)>(rows);

        void Add(string text, ConsoleColor color = ConsoleColor.Gray) => panel.Add((text, color));

        Add($"分数: 0x{game.Score:X}");
        Add($"最高: 0x{highScore:X}");
        Add($"等级: {game.Level}   行数: {game.Lines}");
        Add(string.Empty);

        if (rows >= 14)
        {
            Add("<>  移动    ^  旋转");
            Add("v   软降    空格 硬降");
            Add("P   暂停    L 排行榜");
            Add("Esc 退出");
            Add(string.Empty);
        }
        else
        {
            Add(string.Empty);
            Add(string.Empty);
        }

        var next = game.NextShape;
        var nextColor = ColorOf(next.Id);
        Add("下一个:", nextColor);

        int previewRows = Math.Min(next.BoxSize, 4);
        for (int row = 0; row < previewRows; row++)
            Add(PreviewLine(next, row, panelWidth), nextColor);

        // 预览之后补空，把“警告/暂停”固定放在面板最后一行。
        while (panel.Count < rows - 1)
            Add(string.Empty);

        string last = !string.IsNullOrWhiteSpace(warning)
            ? "[!] " + warning
            : game.IsPaused ? "[已暂停]" : string.Empty;
        Add(last);

        return panel.Count > rows ? panel.Take(rows).ToList() : panel;
    }

    private static string PreviewLine(PieceShape shape, int row, int panelWidth)
    {
        int cells = Math.Clamp(shape.BoxSize, 2, Math.Max(2, Math.Min(5, (panelWidth - 2) / 2)));
        var sb = new StringBuilder();
        var baseCells = shape.CellsAt(0);
        for (int x = 0; x < cells; x++)
        {
            bool filled = false;
            foreach (var cell in baseCells)
            {
                if (cell.X == x && cell.Y == row)
                {
                    filled = true;
                    break;
                }
            }
            sb.Append(filled ? "[]" : "  ");
        }
        return sb.ToString();
    }

    // ---------------- 配色 ----------------

    /// <summary>
    /// 方块编号 → 控制台颜色。颜色名来自配置（<c>"color": "Cyan"</c>）；
    /// 没写颜色时按方块顺序使用备用调色板，所以新增形状也能立刻有颜色。
    /// </summary>
    private ConsoleColor ColorOf(int shapeId)
        => _palette.TryGetValue(shapeId, out var color) ? color : ConsoleColor.Gray;

    private void EnsurePalette(IPieceCatalog catalog)
    {
        if (catalog is null || ReferenceEquals(_paletteSource, catalog))
            return;

        _palette.Clear();
        int index = 0;
        foreach (var shape in catalog.Shapes)
        {
            _palette[shape.Id] = ParseColor(shape.ColorName) ?? FallbackColors[index % FallbackColors.Length];
            index++;
        }

        _paletteSource = catalog;
    }

    private static ConsoleColor? ParseColor(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        // 允许 "Cyan" / "cyan" / "DarkYellow" 这类写法；非法名字直接忽略，用备用色。
        return Enum.TryParse<ConsoleColor>(name.Trim(), ignoreCase: true, out var color) ? color : null;
    }

    // ---------------- 文本宽度 ----------------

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
