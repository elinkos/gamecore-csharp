using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

public sealed class InMemoryPersistenceStorageTests
{
    [Fact]
    public void InMemoryPersistenceStorage_RoundTripsWritesReadsAndDeletes()
    {
        var storage = new InMemoryPersistenceStorage();
        const string path = "saves/slot-1.json";

        Assert.False(storage.Exists(path));
        Assert.Equal(PersistenceReadStatus.NotFound, storage.TryReadAllText(path, out var missingText, out _));
        Assert.Null(missingText);

        storage.WriteAllText(path, "{\"v\":1}");
        Assert.True(storage.Exists(path));
        Assert.Equal(PersistenceReadStatus.Success, storage.TryReadAllText(path, out var text1, out _));
        Assert.Equal("{\"v\":1}", text1);

        storage.WriteAllText(path, "{\"v\":2}");
        Assert.Equal(PersistenceReadStatus.Success, storage.TryReadAllText(path, out var text2, out _));
        Assert.Equal("{\"v\":2}", text2);

        storage.Delete(path);
        Assert.False(storage.Exists(path));
        Assert.Equal(PersistenceReadStatus.NotFound, storage.TryReadAllText(path, out _, out _));
    }

    [Theory]
    [InlineData("../escape.json")]
    [InlineData("/absolute/save.json")]
    [InlineData("C:drive-relative.json")]
    [InlineData(".")]
    [InlineData("   ")]
    public void InMemoryPersistenceStorage_RejectsEscapingAndInvalidLogicalPaths(string logicalPath)
    {
        var storage = new InMemoryPersistenceStorage();
        Assert.Throws<ArgumentException>(() => storage.DescribeLocation(logicalPath));
    }
}
