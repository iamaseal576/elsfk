using Elsfk.Core.Storage;
using Elsfk.TestSupport;
using Xunit;

namespace Elsfk.Core.Tests;

public class StoragePathResolverTests : IDisposable
{
    private readonly TestDirectory _directory = new();
    private readonly string? _previousOverride =
        Environment.GetEnvironmentVariable(StoragePathResolver.OverrideEnvironmentVariable);

    public StoragePathResolverTests()
    {
        Environment.SetEnvironmentVariable(StoragePathResolver.OverrideEnvironmentVariable, null);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(
            StoragePathResolver.OverrideEnvironmentVariable, _previousOverride);
        _directory.Dispose();
    }

    [Fact]
    public void Resolve_WithExplicitDirectory_UsesItAndCreatesFiles()
    {
        string dataDirectory = _directory.File("data");

        var location = StoragePathResolver.Resolve(_directory.DirectoryPath, dataDirectory);

        Assert.Equal(Path.GetFullPath(dataDirectory), location.DataDirectory);
        Assert.Equal(Path.Combine(location.DataDirectory, "highscore.xml"), location.HighScorePath);
        Assert.Equal(Path.Combine(location.DataDirectory, "elsfk.db"), location.DatabasePath);
        Assert.False(location.IsFallback);
        Assert.True(Directory.Exists(dataDirectory));
    }

    [Fact]
    public void Resolve_WithInvalidOverride_FallsBackToWritableProgramDirectory()
    {
        string invalid = _directory.File("not-a-directory");
        File.WriteAllText(invalid, "x");
        string appBase = _directory.File("app");

        var location = StoragePathResolver.Resolve(appBase, invalid);

        Assert.Equal(Path.GetFullPath(appBase), location.DataDirectory);
        Assert.False(location.IsFallback);
        Assert.NotNull(location.Warning);
    }

    [Fact]
    public void Resolve_WithoutOverride_UsesWritableProgramDirectory()
    {
        string appBase = _directory.File("app2");

        var location = StoragePathResolver.Resolve(appBase);

        Assert.Equal(Path.GetFullPath(appBase), location.DataDirectory);
        Assert.False(location.IsFallback);
    }
}
