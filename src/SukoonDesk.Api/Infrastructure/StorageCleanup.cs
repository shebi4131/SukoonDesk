namespace SukoonDesk.Api.Infrastructure;

/// <summary>
/// Removes stored files after their database rows are gone. A storage failure is logged rather than
/// thrown, so a delete the user already completed is never reported back to them as an error.
/// </summary>
public static class StorageCleanup
{
    public static async Task<bool> TryDeletePrefixAsync(IFileStorage storage, string prefix, ILogger logger, CancellationToken cancellationToken = default)
    {
        try { await storage.DeletePrefixAsync(prefix, cancellationToken); return true; }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Could not remove stored files under {Prefix}; they are no longer referenced.", prefix);
            return false;
        }
    }

    public static async Task<bool> TryDeleteAsync(IFileStorage storage, string key, ILogger logger, CancellationToken cancellationToken = default)
    {
        try { await storage.DeleteAsync(key, cancellationToken); return true; }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Could not remove stored file {Key}; it is no longer referenced.", key);
            return false;
        }
    }
}
