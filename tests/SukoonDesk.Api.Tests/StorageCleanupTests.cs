using Microsoft.Extensions.Logging.Abstractions;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Tests;

public class StorageCleanupTests
{
    private sealed class FailingStorage : IFileStorage
    {
        public Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<StoredObject?> ReadAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<StoredObject?>(null);
        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) => throw new InvalidOperationException("storage down");
        public Task DeletePrefixAsync(string prefix, CancellationToken cancellationToken = default) => throw new InvalidOperationException("storage down");
    }

    [Fact]
    public async Task Prefix_cleanup_failure_is_logged_not_thrown()
    {
        var removed = await StorageCleanup.TryDeletePrefixAsync(new FailingStorage(), "t/c/", NullLogger.Instance);
        Assert.False(removed);
    }

    [Fact]
    public async Task Prefix_cleanup_removes_files_when_storage_works()
    {
        var storage = new MemoryStorage();
        await storage.SaveAsync("t/c/a.jpg", new MemoryStream([1]), "image/jpeg");
        Assert.True(await StorageCleanup.TryDeletePrefixAsync(storage, "t/c/", NullLogger.Instance));
        Assert.Empty(storage.Files);
    }
}
