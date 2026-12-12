using System.Text.Json;

namespace Elsfk.Core.Extensibility.Configuration;

/// <summary>
/// 配置文件加载器。职责只有三件事：
/// <list type="number">
///   <item>按约定找到配置文件（主配置 + <c>extensions/</c> 下的增量文件）；</item>
///   <item>把 JSON 解析成 DTO；</item>
///   <item>把 IO/JSON 错误变成警告，永远返回一个可用的 <see cref="ElsfkConfiguration"/>。</item>
/// </list>
/// 因此“配置文件不存在 / 损坏 / 被占用 / 目录只读”都不会让程序崩溃，
/// 只会退化成内置默认配置并在开始界面提示。
/// </summary>
public static class ElsfkConfigurationLoader
{
    /// <summary>主配置文件名。</summary>
    public const string FileName = "elsfk.config.json";

    /// <summary>增量配置目录名：放这里的每个 <c>*.json</c> 会按文件名顺序叠加，实现“加文件即加内容”。</summary>
    public const string ExtensionsDirectoryName = "extensions";

    /// <summary>指定配置目录的环境变量（优先级低于命令行 <c>--config</c>）。</summary>
    public const string DirectoryEnvironmentVariable = "ELSFK_CONFIG_DIR";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// 解析配置路径：显式参数（文件或目录）→ 环境变量 → 程序目录下的 <c>config</c>。
    /// 结果不保证存在，真正的存在性判断交给 <see cref="Load"/>。
    /// </summary>
    public static string ResolvePath(string appBaseDirectory, string? explicitPath = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
            return explicitPath.Trim();

        string? fromEnvironment = null;
        try
        {
            fromEnvironment = Environment.GetEnvironmentVariable(DirectoryEnvironmentVariable);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or PlatformNotSupportedException or ArgumentException)
        {
            // 受限环境读环境变量可能失败：忽略，继续用默认目录。
        }

        if (!string.IsNullOrWhiteSpace(fromEnvironment))
            return fromEnvironment.Trim();

        string baseDirectory = string.IsNullOrWhiteSpace(appBaseDirectory)
            ? AppContext.BaseDirectory
            : appBaseDirectory;
        return Path.Combine(baseDirectory, "config");
    }

    /// <summary>从文件或目录加载配置；任何失败都退化为内置默认配置，不抛异常。</summary>
    public static ElsfkConfiguration Load(string? path)
    {
        var builder = new ConfigurationBuilder();
        if (string.IsNullOrWhiteSpace(path))
            return builder.Build("内置默认配置", loadedFromFile: false);

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            builder.AddWarning($"配置路径 “{path}” 不合法，使用内置默认配置。");
            return builder.Build("内置默认配置", loadedFromFile: false);
        }

        try
        {
            if (Directory.Exists(fullPath))
                return LoadDirectory(builder, fullPath);

            if (File.Exists(fullPath))
            {
                bool applied = ApplyFile(builder, fullPath);
                return builder.Build(applied ? fullPath : $"内置默认配置（{Path.GetFileName(fullPath)} 读取失败）", applied);
            }
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            builder.AddWarning($"读取配置 “{fullPath}” 失败：{ex.Message}");
            return builder.Build("内置默认配置", loadedFromFile: false);
        }

        // 既不是文件也不是目录：多半是第一次运行还没建 config 目录。
        builder.AddWarning($"未找到配置 “{fullPath}”，使用内置默认配置。");
        return builder.Build("内置默认配置", loadedFromFile: false);
    }

    /// <summary>直接解析一段 JSON 文本（单元测试与将来的“配置编辑器”用）。</summary>
    public static ElsfkConfiguration FromJson(string? json, string source = "内存 JSON")
    {
        var builder = new ConfigurationBuilder();
        if (string.IsNullOrWhiteSpace(json))
            return builder.Build("内置默认配置", loadedFromFile: false);

        if (!TryParse(json, out var dto, out string? error))
        {
            builder.AddWarning($"{source}：JSON 解析失败（{error}）。");
            return builder.Build("内置默认配置", loadedFromFile: false);
        }

        builder.Apply(dto, source);
        return builder.Build(source, loadedFromFile: true);
    }

    private static ElsfkConfiguration LoadDirectory(ConfigurationBuilder builder, string directory)
    {
        bool applied = false;
        string mainFile = Path.Combine(directory, FileName);

        if (File.Exists(mainFile))
        {
            applied |= ApplyFile(builder, mainFile);
        }
        else
        {
            builder.AddWarning($"目录 “{directory}” 中没有 {FileName}，使用内置默认配置。");
        }

        foreach (string file in EnumerateExtensionFiles(builder, Path.Combine(directory, ExtensionsDirectoryName)))
            applied |= ApplyFile(builder, file);

        string description = applied ? directory : $"内置默认配置（{directory}）";
        return builder.Build(description, applied);
    }

    /// <summary>按文件名排序枚举扩展配置；目录不存在或不可读时返回空并记录警告。</summary>
    private static IEnumerable<string> EnumerateExtensionFiles(ConfigurationBuilder builder, string directory)
    {
        string[] files;
        try
        {
            if (!Directory.Exists(directory))
                return Array.Empty<string>();

            files = Directory.GetFiles(directory, "*.json", SearchOption.TopDirectoryOnly);
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            builder.AddWarning($"扩展配置目录不可读（{ex.Message}），已忽略。");
            return Array.Empty<string>();
        }

        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        return files;
    }

    private static bool ApplyFile(ConfigurationBuilder builder, string file)
    {
        string json;
        try
        {
            json = File.ReadAllText(file);
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            builder.AddWarning($"{Path.GetFileName(file)} 读取失败（{ex.Message}），已跳过。");
            return false;
        }

        if (!TryParse(json, out var dto, out string? error))
        {
            builder.AddWarning($"{Path.GetFileName(file)} JSON 解析失败（{error}），已跳过。");
            return false;
        }

        builder.Apply(dto, Path.GetFileName(file));
        return true;
    }

    private static bool TryParse(string json, out ConfigurationFileDto dto, out string? error)
    {
        try
        {
            dto = JsonSerializer.Deserialize<ConfigurationFileDto>(json, SerializerOptions) ?? new ConfigurationFileDto();
            error = null;
            return true;
        }
        catch (JsonException ex)
        {
            dto = new ConfigurationFileDto();
            error = FirstLine(ex.Message);
            return false;
        }
        catch (NotSupportedException ex)
        {
            dto = new ConfigurationFileDto();
            error = FirstLine(ex.Message);
            return false;
        }
    }

    private static bool IsRecoverable(Exception ex) =>
        ex is IOException
            or UnauthorizedAccessException
            or System.Security.SecurityException
            or NotSupportedException
            or PathTooLongException;

    private static string FirstLine(string message)
    {
        int index = message.IndexOfAny(new[] { '\r', '\n' });
        string text = index < 0 ? message : message[..index];
        text = text.Trim();
        return text.Length <= 120 ? text : text[..120] + "...";
    }
}
