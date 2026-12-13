using System.Diagnostics;
using Elsfk.ConsoleApp;
using Elsfk.ConsoleApp.Composition;
using Elsfk.Core;
using Elsfk.Core.Extensibility;
using Elsfk.Core.Scores;

try { Console.OutputEncoding = System.Text.Encoding.UTF8; }
catch (IOException) { }

try { Console.Title = "俄罗斯方块 - 可扩展架构版"; }
catch (Exception ex) when (ex is IOException or PlatformNotSupportedException) { }

try { Console.CursorVisible = false; }
catch (IOException) { }
catch (PlatformNotSupportedException) { }

var options = AppOptions.Parse(args);

if (options.ShowHelp)
{
    PrintHelp();
    return;
}

AppServices services;
try
{
    services = AppComposition.Build(options, out var notices);
    _ = notices;
}
catch (Exception ex)
{
    // 连服务组装都失败时也不能抛栈给用户：打印一行原因后退出。
    Console.WriteLine("启动失败：" + ex.Message);
    return;
}

if (options.ListModes)
{
    PrintModes(services);
    return;
}

// 画面固定为 66 列 × 18 行左右，窗口过小时提示用户调整。
try
{
    if (Console.WindowWidth < 70 || Console.WindowHeight < 20)
    {
        Console.WriteLine("提示：建议将终端调整为 70 列 × 20 行以上，以免画面错位。");
        Thread.Sleep(1200);
    }
}
catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or ArgumentOutOfRangeException) { }

try
{
    while (true)
    {
        var action = ShowStartScreen(services);
        if (action == StartAction.Exit)
            break;

        if (Play(services))
            break;
    }
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    // 控制台被关闭/重定向导致输出失败时安静退出，不把异常抛给用户。
}
finally
{
    try
    {
        Console.CursorVisible = true;
        Console.WriteLine();
    }
    catch (IOException) { }
    catch (PlatformNotSupportedException) { }
}

static StartAction ShowStartScreen(AppServices services)
{
    while (true)
    {
        var scores = services.Scores;
        var top = scores.GetLeaderboard(5);
        services.Renderer.DrawStart(
            scores.HighScore,
            scores.GetTotalGames(),
            top,
            scores.StorageStatus,
            services.Storage,
            services.NoticeText,
            services.Mode.Summary,
            services.Configuration.Summary);

        var key = ReadKey();
        if (key is null or ConsoleKey.Escape)
            return StartAction.Exit;

        if (key is ConsoleKey.Enter or ConsoleKey.Spacebar)
            return StartAction.Start;

        // M：在配置里定义的多个模式之间循环切换（只影响下一局）。
        if (key == ConsoleKey.M)
            services.SwitchMode();

        // 其他按键（含 L）都视为刷新界面/排行榜。
    }
}

/// <summary>运行一局。返回 true 表示退出程序，false 表示重开一局。</summary>
static bool Play(AppServices services)
{
    var renderer = services.Renderer;
    var scores = services.Scores;

    var game = services.Sessions.Create();
    var stopwatch = Stopwatch.StartNew();
    long lastTick = Environment.TickCount64;
    string? warning = null;

    renderer.Draw(game, scores.HighScore, string.Empty, warning);

    while (true)
    {
        // 非阻塞处理按键；连按会按顺序全部处理，游戏逻辑自身有边界保护。
        while (KeyAvailable())
        {
            var key = ReadKey();
            if (key is null)
                break;

            switch (key)
            {
                case ConsoleKey.LeftArrow:
                    game.MoveLeft();
                    break;
                case ConsoleKey.RightArrow:
                    game.MoveRight();
                    break;
                case ConsoleKey.UpArrow:
                    game.Rotate();
                    break;
                case ConsoleKey.DownArrow:
                    game.SoftDrop();
                    lastTick = Environment.TickCount64;
                    break;
                case ConsoleKey.Spacebar:
                    game.HardDrop();
                    lastTick = Environment.TickCount64;
                    break;
                case ConsoleKey.P:
                    game.TogglePause();
                    lastTick = Environment.TickCount64;
                    break;
                case ConsoleKey.L:
                    if (!game.IsGameOver && !game.IsPaused)
                        game.TogglePause();
                    ShowLeaderboard(renderer, scores);
                    renderer.Draw(game, scores.HighScore,
                        game.IsPaused ? "[已暂停] 按 P 继续" : string.Empty, warning);
                    lastTick = Environment.TickCount64;
                    break;
                case ConsoleKey.Escape:
                    return true;
            }

            if (game.IsGameOver)
                break;
        }

        // 自动下落
        if (!game.IsPaused && Environment.TickCount64 - lastTick >= game.DropIntervalMs)
        {
            game.Tick();
            lastTick = Environment.TickCount64;
        }

        renderer.Draw(game, scores.HighScore,
            game.IsPaused ? "[已暂停] 按 P 继续" : string.Empty, warning);

        if (game.IsGameOver)
        {
            stopwatch.Stop();
            renderer.Draw(game, scores.HighScore, "正在保存成绩...", warning);

            var submission = scores.Submit(new GameRecord
            {
                PlayerName = services.PlayerName,
                Score = game.Score,
                Level = game.Level,
                Lines = game.Lines,
                DurationSeconds = (int)Math.Min(int.MaxValue, stopwatch.Elapsed.TotalSeconds),
                PlayedAt = DateTimeOffset.Now
            });
            warning = submission.Warning;

            string message = submission.IsNewHighScore
                ? "游戏结束！新纪录！ R 重开 / L 排行榜 / Esc 退出"
                : "游戏结束！ R 重开 / L 排行榜 / Esc 退出";
            renderer.Draw(game, scores.HighScore, message, warning);

            while (true)
            {
                var key = ReadKey();
                if (key == ConsoleKey.R)
                    return false;
                if (key is ConsoleKey.Escape or null)
                    return true;
                if (key == ConsoleKey.L)
                {
                    ShowLeaderboard(renderer, scores);
                    renderer.Draw(game, scores.HighScore, message, warning);
                }
            }
        }

        Thread.Sleep(12);
    }
}

static void ShowLeaderboard(ConsoleRenderer renderer, ScoreService scores)
{
    renderer.DrawLeaderboard(
        scores.GetLeaderboard(10),
        scores.HighScore,
        scores.StorageStatus,
        "按任意键返回");
    _ = ReadKey();
}

static void PrintModes(AppServices services)
{
    Console.WriteLine("可用游戏模式（来自配置文件，新增模式只需改 JSON）：");
    Console.WriteLine();

    foreach (var mode in services.Configuration.Modes.Modes)
    {
        string marker = string.Equals(mode.Id, services.Mode.Id, StringComparison.OrdinalIgnoreCase) ? " *" : "  ";
        Console.WriteLine($"{marker} {mode.Id,-12} {mode.Summary}");
        Console.WriteLine($"    {mode.Description}");
    }

    Console.WriteLine();
    Console.WriteLine("扩展配置: " + services.Configuration.Summary);
    if (services.Configuration.Warnings.Count > 0)
    {
        Console.WriteLine("配置警告:");
        foreach (string warning in services.Configuration.Warnings)
            Console.WriteLine("  [!] " + warning);
    }

    Console.WriteLine();
    Console.WriteLine("用法: Elsfk.ConsoleApp --mode <id> [--config <目录或文件>] [--player <名字>] [--seed <整数>]");
}

static void PrintHelp()
{
    Console.WriteLine("俄罗斯方块（C# / .NET 10）");
    Console.WriteLine();
    Console.WriteLine("用法: Elsfk.ConsoleApp [选项]");
    Console.WriteLine();
    Console.WriteLine("  --player, -p <名字>   玩家名（默认取系统用户名）");
    Console.WriteLine("  --mode,   -m <id>     选择游戏模式（默认 classic）");
    Console.WriteLine("  --config, -c <路径>   扩展配置文件或目录（默认 程序目录/config）");
    Console.WriteLine("  --data,   --data-dir  数据目录（默认自动选择可写目录）");
    Console.WriteLine("  --seed <整数>         固定随机种子，便于复现同一局");
    Console.WriteLine("  --list-modes          列出配置里的全部模式后退出");
    Console.WriteLine("  --help, -h            显示本帮助");
    Console.WriteLine();
    Console.WriteLine("也可以用环境变量指定：ELSFK_MODE、ELSFK_CONFIG_DIR、ELSFK_DATA_DIR、ELSFK_PLAYER。");
}

static ConsoleKey? ReadKey()
{
    try { return Console.ReadKey(intercept: true).Key; }
    catch { return null; } // 输入不可用（重定向、终端关闭等）
}

static bool KeyAvailable()
{
    try { return Console.KeyAvailable; }
    catch { return false; }
}

internal enum StartAction
{
    Start,
    Exit
}
