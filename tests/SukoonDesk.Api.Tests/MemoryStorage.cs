using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Tests;

public sealed class MemoryStorage : IFileStorage
{
    public Dictionary<string, StoredObject> Files { get; } = [];

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, cancellationToken);
        Files[key] = new StoredObject(ms.ToArray(), contentType);
    }

    public Task<StoredObject?> ReadAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Files.GetValueOrDefault(key));

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default) { Files.Remove(key); return Task.CompletedTask; }

    public Task DeletePrefixAsync(string prefix, CancellationToken cancellationToken = default)
    {
        foreach (var key in Files.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList()) Files.Remove(key);
        return Task.CompletedTask;
    }
}
