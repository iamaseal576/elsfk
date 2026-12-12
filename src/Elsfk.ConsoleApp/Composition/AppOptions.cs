namespace Elsfk.ConsoleApp.Composition;

/// <summary>
/// 命令行参数。所有参数都可省略，非法值不会抛异常（最多被忽略并给出提示），
/// 符合“非法输入不能崩溃”的要求。
/// </summary>
internal sealed class AppOptions
{
    /// <summary>玩家名，写入成绩库与 XML 最高分。</summary>
    public string PlayerName { get; private set; } = string.Empty;

    /// <summary>要使用的模式 id；null 表示用配置里的默认模式。</summary>
    public string? ModeId { get; private set; }

    /// <summary>配置目录或单个配置文件；null 表示程序目录下的 config。</summary>
    public string? ConfigPath { get; private set; }

    /// <summary>数据目录（成绩、数据库）；null 表示自动选择可写目录。</summary>
    public string? DataDirectory { get; private set; }

    /// <summary>随机种子；固定后同一串操作可复现。</summary>
    public int? Seed { get; private set; }

    /// <summary>列出全部可用模式后退出。</summary>
    public bool ListModes { get; private set; }

    /// <summary>打印帮助后退出。</summary>
    public bool ShowHelp { get; private set; }

    /// <summary>无法识别的参数，启动时会提示但不影响运行。</summary>
    public List<string> UnknownArguments { get; } = new();

    public static AppOptions Parse(string[]? args)
    {
        var options = new AppOptions();
        args ??= Array.Empty<string>();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i] ?? string.Empty;
            string name = arg;
            string? inlineValue = null;

            int equals = arg.IndexOf('=');
            if (equals > 0)
            {
                name = arg[..equals];
                inlineValue = arg[(equals + 1)..];
            }

            switch (name.ToLowerInvariant())
            {
                case "--help":
                case "-h":
                    options.ShowHelp = true;
                    break;

                case "--list-modes":
                    options.ListModes = true;
                    break;

                case "--player":
                case "-p":
                    options.PlayerName = CleanName(inlineValue ?? ReadValue(args, ref i));
                    break;

                case "--mode":
                case "-m":
                    options.ModeId = Trim(inlineValue ?? ReadValue(args, ref i));
                    break;

                case "--config":
                case "-c":
                    options.ConfigPath = Trim(inlineValue ?? ReadValue(args, ref i));
                    break;

                case "--data":
                case "--data-dir":
                    options.DataDirectory = Trim(inlineValue ?? ReadValue(args, ref i));
                    break;

                case "--seed":
                    if (int.TryParse(inlineValue ?? ReadValue(args, ref i), out int seed))
                        options.Seed = seed;
                    else
                        options.UnknownArguments.Add(arg + "（种子不是整数，已忽略）");
                    break;

                default:
                    options.UnknownArguments.Add(arg);
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(options.PlayerName))
        {
            // 没给 --player 时依次回退到环境变量、系统用户名。
            string? fromEnvironment = null;
            try { fromEnvironment = Environment.GetEnvironmentVariable("ELSFK_PLAYER"); }
            catch (Exception ex) when (ex is System.Security.SecurityException or PlatformNotSupportedException) { }

            options.PlayerName = CleanName(fromEnvironment ?? Environment.UserName);
        }

        if (string.IsNullOrWhiteSpace(options.ModeId))
        {
            // 没给 --mode 时允许用环境变量指定，方便演示脚本切换模式。
            try { options.ModeId = Trim(Environment.GetEnvironmentVariable("ELSFK_MODE")); }
            catch (Exception ex) when (ex is System.Security.SecurityException or PlatformNotSupportedException) { }
        }

        return options;
    }

    /// <summary>玩家名清洗：去掉控制字符、限制长度，空名回退 Player。</summary>
    public static string CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Player";

        var builder = new System.Text.StringBuilder(name.Length);
        foreach (char ch in name.Trim())
        {
            if (char.IsControl(ch))
                continue;
            builder.Append(ch);
            if (builder.Length >= 24)
                break;
        }

        return builder.Length == 0 ? "Player" : builder.ToString();
    }

    private static string? ReadValue(string[] args, ref int index)
        => index + 1 < args.Length ? args[++index] : null;

    private static string? Trim(string? value)
    {
        value = value?.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
