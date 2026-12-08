namespace Elsfk.Core.Storage;

/// <summary>数据目录解析结果。</summary>
public sealed record StorageLocation(
    string DataDirectory,
    string HighScorePath,
    string DatabasePath,
    bool IsFallback,
    string? Warning);

/// <summary>
/// 选择可写的数据目录。优先级：
/// 1. 显式参数 / ELSFK_DATA_DIR 环境变量；
/// 2. 程序目录（便于演示时直接看到 highscore.xml 和 elsfk.db）；
/// 3. 用户 LocalApplicationData（程序目录只读时）；
/// 4. 临时目录（最后兜底）。
/// 任何一步失败都不会抛异常，最坏情况下返回原路径并由存储层继续降级。
/// </summary>
public static class StoragePathResolver
{
    public const string OverrideEnvironmentVariable = "ELSFK_DATA_DIR";

    public static StorageLocation Resolve(string appBaseDirectory, string? overrideDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(appBaseDirectory))
            throw new ArgumentException("程序目录不能为空。", nameof(appBaseDirectory));

        appBaseDirectory = Path.GetFullPath(appBaseDirectory);
        var warnings = new List<string>();

        string? requested = string.IsNullOrWhiteSpace(overrideDirectory)
            ? Environment.GetEnvironmentVariable(OverrideEnvironmentVariable)
            : overrideDirectory;

        if (!string.IsNullOrWhiteSpace(requested))
        {
            string fullRequested;
            try
            {
                fullRequested = Path.GetFullPath(requested.Trim());
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                fullRequested = requested.Trim();
            }

            if (TryPrepare(fullRequested, out _))
                return Create(fullRequested, isFallback: false, warning: null);

            warnings.Add("指定的数据目录不可用，改用默认位置。");
        }

        if (TryPrepare(appBaseDirectory, out _))
            return Create(appBaseDirectory, isFallback: false,
                warning: warnings.Count == 0 ? null : string.Join(" ", warnings));

        warnings.Add("程序目录只读，数据改存到用户目录。");

        string localDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Elsfk");
        if (TryPrepare(localDirectory, out _))
        {
            MigrateLegacyHighScore(appBaseDirectory, localDirectory);
            return Create(localDirectory, isFallback: true, warning: string.Join(" ", warnings));
        }

        warnings.Add("用户目录不可用，数据暂存到临时目录。");
        string tempDirectory = Path.Combine(Path.GetTempPath(), "Elsfk");
        if (TryPrepare(tempDirectory, out _))
            return Create(tempDirectory, isFallback: true, warning: string.Join(" ", warnings));

        warnings.Add("没有可写的数据目录，成绩将无法持久化。");
        return Create(appBaseDirectory, isFallback: true, warning: string.Join(" ", warnings));
    }

    private static StorageLocation Create(string directory, bool isFallback, string? warning)
    {
        directory = Path.GetFullPath(directory);
        return new StorageLocation(
            directory,
            Path.Combine(directory, "highscore.xml"),
            Path.Combine(directory, "elsfk.db"),
            isFallback,
            warning);
    }

    private static bool TryPrepare(string directory, out string? error)
    {
        error = null;
        try
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                error = "目录为空";
                return false;
            }

            Directory.CreateDirectory(directory);
            string probe = Path.Combine(directory, $".write-probe-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "probe");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                       or NotSupportedException or PathTooLongException)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void MigrateLegacyHighScore(string appBaseDirectory, string targetDirectory)
    {
        try
        {
            string legacy = Path.Combine(appBaseDirectory, "highscore.xml");
            string target = Path.Combine(targetDirectory, "highscore.xml");
            if (File.Exists(legacy) && !File.Exists(target))
                File.Copy(legacy, target);
        }
        catch
        {
            // 迁移只是便利功能，失败不影响程序继续运行。
        }
    }
}
