using Elsfk.Core;
using Elsfk.TestSupport;
using Xunit;

namespace Elsfk.Core.Tests;

/// <summary>XML 最高分持久化测试：正常读写 + 缺失/损坏/被占用/只读场景。</summary>
public class HighScoreStoreTests : IDisposable
{
    private readonly TestDirectory _directory = new();
    private readonly string _path;

    public HighScoreStoreTests()
    {
        _path = _directory.File("highscore.xml");
    }

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void SaveThenLoad_RoundTripsRecord()
    {
        var store = new HighScoreStore(_path);
        Assert.True(store.Save(new HighScoreRecord { HighScore = 0x1234, AchievedAt = new DateTime(2026, 1, 1) }));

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
    public void Load_CorruptFile_ReturnsZeroAndQuarantinesIt()
    {
        File.WriteAllText(_path, "这不是合法的 XML <<<");
        var store = new HighScoreStore(_path);

        Assert.Equal(0, store.Load().HighScore);
        Assert.Single(Directory.GetFiles(_directory.DirectoryPath, "highscore.xml.corrupt-*"));
    }

    [Fact]
    public void Load_NegativeScore_IsClampedToZero()
    {
        File.WriteAllText(_path,
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<HighScoreRecord><HighScore>-5</HighScore>" +
            "<AchievedAt>2026-01-01T00:00:00</AchievedAt></HighScoreRecord>");

        Assert.Equal(0, new HighScoreStore(_path).Load().HighScore);
    }

    [Fact]
    public void Load_LockedFile_ReturnsZeroWithoutThrowing()
    {
        var store = new HighScoreStore(_path);
        store.Save(new HighScoreRecord { HighScore = 777, AchievedAt = DateTime.Now });

        using var exclusive = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(0, store.Load().HighScore);
    }

    [Fact]
    public void Save_WhenTargetIsDirectory_ReturnsFalseAndLeavesNoTempFile()
    {
        Directory.CreateDirectory(_path);
        var store = new HighScoreStore(_path);

        Assert.False(store.Save(new HighScoreRecord { HighScore = 100 }));
        Assert.Empty(Directory.GetFiles(_directory.DirectoryPath, "*.tmp"));
    }

    [Fact]
    public void Save_LeavesNoTemporaryFile()
    {
        var store = new HighScoreStore(_path);
        Assert.True(store.Save(new HighScoreRecord { HighScore = 100 }));
        Assert.Empty(Directory.GetFiles(_directory.DirectoryPath, "*.tmp"));
        Assert.True(File.Exists(_path));
    }

    [Fact]
    public void TryUpdate_WhenSaveFails_ReturnsFalse()
    {
        Directory.CreateDirectory(_path);
        var store = new HighScoreStore(_path);
        Assert.False(store.TryUpdate(500));
    }
}
