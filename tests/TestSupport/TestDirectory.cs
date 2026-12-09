namespace Elsfk.TestSupport;

/// <summary>
/// 测试专用临时目录。放在测试程序目录下而不是系统临时目录，
/// 这样在受限环境（例如只允许写工作区）中也能稳定运行。
/// </summary>
public sealed class TestDirectory : IDisposable
{
    public TestDirectory()
    {
        DirectoryPath = System.IO.Path.Combine(
            AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
    }

    public string DirectoryPath { get; }

    public string File(string fileName) => System.IO.Path.Combine(DirectoryPath, fileName);

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(DirectoryPath))
                Directory.Delete(DirectoryPath, recursive: true);
        }
        catch
        {
            // 测试清理失败不应让测试失败（文件可能仍被 SQLite 连接池持有）。
        }
    }
}
