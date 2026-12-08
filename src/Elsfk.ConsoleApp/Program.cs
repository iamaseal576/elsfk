using System.Diagnostics;
using Elsfk.ConsoleApp;
using Elsfk.Core;
using Elsfk.Core.Scores;
using Elsfk.Core.Storage;
using Elsfk.Data;

try { Console.OutputEncoding = System.Text.Encoding.UTF8; }
catch (IOException) { }

try { Console.Title = "俄罗斯方块 - SQLite 排行榜版"; }
catch (Exception ex) when (ex is IOException or PlatformNotSupportedException) { }

try { Console.CursorVisible = false; }
catch (IOException) { }
catch (PlatformNotSupportedException) { }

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

string playerName = ReadPlayerName(args);
var location = StoragePathResolver.Resolve(AppContext.BaseDirectory);
var scoreService = CreateScoreService(location);
var renderer = new ConsoleRenderer();

try
{
    while (true)
    {
        var action = ShowStartScreen(renderer, scoreService, location);
        if (action == StartAction.Exit)
            break;

        if (Play(renderer, scoreService, location, playerName))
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

static ScoreService CreateScoreService(StorageLocation location)
{
    try
    {
        return new ScoreService(
            new HighScoreStore(location.HighScorePath),
            new SqliteScoreRepository(location.DatabasePath));
    }
    catch
    {
        // 极端情况下连仓储对象都无法构造：仍然保证游戏可玩，成绩留在内存里。
        return new ScoreService(
            new HighScoreStore(location.HighScorePath),
            new InMemoryScoreRepository());
    }
}

static StartAction ShowStartScreen(ConsoleRenderer renderer, ScoreService scores, StorageLocation location)
{
    while (true)
    {
        var top = scores.GetLeaderboard(5);
        renderer.DrawStart(
            scores.HighScore,
            scores.GetTotalGames(),
            top,
            scores.StorageStatus,
            location,
            scores.StartupWarning);

        var key = ReadKey();
        if (key is null or ConsoleKey.Escape)
            return StartAction.Exit;

        if (key is ConsoleKey.Enter or ConsoleKey.Spacebar)
            return StartAction.Start;

        // 其他按键（含 L）都视为刷新排行榜。
    }
}

/// <summary>运行一局。返回 true 表示退出程序，false 表示重开一局。</summary>
static bool Play(
    ConsoleRenderer renderer,
    ScoreService scores,
    StorageLocation location,
    string playerName)
{
    var game = new GameState();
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
                PlayerName = playerName,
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

static string ReadPlayerName(string[] args)
{
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i].StartsWith("--player=", StringComparison.OrdinalIgnoreCase))
            return CleanName(args[i]["--player=".Length..]);
        if ((args[i] is "--player" or "-p") && i + 1 < args.Length)
            return CleanName(args[i + 1]);
    }

    string? fromEnvironment = Environment.GetEnvironmentVariable("ELSFK_PLAYER");
    return CleanName(string.IsNullOrWhiteSpace(fromEnvironment) ? Environment.UserName : fromEnvironment);

    static string CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Player";
        name = name.Trim();
        return name.Length <= 24 ? name : name[..24];
    }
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
