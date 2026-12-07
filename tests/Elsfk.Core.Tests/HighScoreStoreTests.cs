using Elsfk.Core;
using Xunit;

namespace Elsfk.Core.Tests;

/// <summary>XML 最高分持久化测试。</summary>
public class HighScoreStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"elsfk_hs_{Guid.NewGuid():N}.xml");

    public void Dispose()
    {
        try { File.Delete(_path); } catch { /* 忽略清理失败 */ }
    }

    [Fact]
    public void SaveThenLoad_RoundTripsRecord()
    {
        var store = new HighScoreStore(_path);
        store.Save(new HighScoreRecord { HighScore = 0x1234, AchievedAt = new DateTime(2026, 1, 1) });

        var loaded = store.Load();

        Assert.Equal(0x1234, loaded.HighScore);
        Assert.Equal(new DateTime(2026, 1, 1), loaded.AchievedAt);
    }

    [Fact]
    public void SavedFile_IsXmlWithExpectedElement()
    {
        var store = new HighScoreStore(_path);
        store.Save(new HighScoreRecord { HighScore = 4660, AchievedAt = new DateTime(2026, 6, 1) });

        var content = File.ReadAllText(_path);
        Assert.StartsWith("<?xml", content);
        Assert.Contains("<HighScoreRecord", content);
        Assert.Contains("<HighScore>4660</HighScore>", content);
    }

    [Fact]
    public void TryUpdate_OnlyWhenScoreIsHigher()
    {
        var store = new HighScoreStore(_path);

        Assert.True(store.TryUpdate(100));
        Assert.False(store.TryUpdate(50));
        Assert.True(store.TryUpdate(300));
        Assert.False(store.TryUpdate(300));

        Assert.Equal(300, store.Load().HighScore);
    }

    [Fact]
    public void Load_MissingFile_ReturnsZero()
    {
        var store = new HighScoreStore(_path);
        Assert.Equal(0, store.Load().HighScore);
    }

    [Fact]
    public void Load_CorruptFile_ReturnsZeroWithoutThrowing()
    {
        File.WriteAllText(_path, "这不是合法的 XML <<<");
        var store = new HighScoreStore(_path);
        Assert.Equal(0, store.Load().HighScore);
    }
}
