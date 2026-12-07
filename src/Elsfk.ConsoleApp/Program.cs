using Elsfk.Core;
using Elsfk.ConsoleApp;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.Title = "俄罗斯方块";
try { Console.CursorVisible = false; } catch (IOException) { }
try { Console.Clear(); } catch (IOException) { }

// 画面固定为 68 列 × 19 行，窗口过小时提示用户调整
try
{
    if (Console.WindowWidth < 70 || Console.WindowHeight < 20)
    {
        Console.WriteLine("提示：当前终端窗口偏小，建议调整为 70 列 × 20 行以上，以免画面错位。");
        Thread.Sleep(2000);
    }
}
catch (IOException) { }

var store = new HighScoreStore(Path.Combine(AppContext.BaseDirectory, "highscore.xml"));
int highScore = store.Load().HighScore;

try
{
    while (true)
    {
        var game = new GameState();
        if (Play(game, store, ref highScore))
            break;
        try { Console.Clear(); } catch (IOException) { }
    }
}
finally
{
    try { Console.CursorVisible = true; Console.WriteLine(); } catch (IOException) { }
}

/// <summary>运行一局。返回 true 表示退出程序，false 表示重开一局。</summary>
static bool Play(GameState game, HighScoreStore store, ref int highScore)
{
    var renderer = new ConsoleRenderer();
    long lastTick = Environment.TickCount64;
    renderer.Draw(game, Math.Max(highScore, game.Score), string.Empty);

    while (true)
    {
        // 非阻塞处理按键
        while (KeyAvailable())
        {
            var key = ReadKey();
            if (key is null)
                break;
            switch (key)
            {
                case ConsoleKey.LeftArrow: game.MoveLeft(); break;
                case ConsoleKey.RightArrow: game.MoveRight(); break;
                case ConsoleKey.UpArrow: game.Rotate(); break;
                case ConsoleKey.DownArrow:
                    game.SoftDrop();
                    lastTick = Environment.TickCount64;
                    break;
                case ConsoleKey.Spacebar:
                    game.HardDrop();
                    lastTick = Environment.TickCount64;
                    break;
                case ConsoleKey.P: game.TogglePause(); break;
                case ConsoleKey.Escape: return true;
            }
        }

        // 自动下落
        if (!game.IsPaused && Environment.TickCount64 - lastTick >= game.DropIntervalMs)
        {
            game.Tick();
            lastTick = Environment.TickCount64;
        }

        renderer.Draw(game, Math.Max(highScore, game.Score),
            game.IsPaused ? "[已暂停] 按 P 继续" : string.Empty);

        if (game.IsGameOver)
        {
            bool newRecord = store.TryUpdate(game.Score);
            if (newRecord)
                highScore = game.Score;
            renderer.Draw(game, highScore, newRecord
                ? "游戏结束！新纪录！ R 重新开始 / Esc 退出"
                : "游戏结束！ R 重新开始 / Esc 退出");

            while (true)
            {
                var key = ReadKey();
                if (key == ConsoleKey.R)
                    return false;
                if (key == ConsoleKey.Escape || key is null)
                    return true;
            }
        }

        Thread.Sleep(12);
    }
}

static ConsoleKey? ReadKey()
{
    try { return Console.ReadKey(intercept: true).Key; }
    catch { return null; } // 输入不可用（重定向等）
}

static bool KeyAvailable()
{
    try { return Console.KeyAvailable; }
    catch { return false; }
}
