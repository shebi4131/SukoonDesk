using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Complaints;

/// <summary>Every 15 minutes: closes complaints past their confirmation window and lifts expired suspensions.</summary>
public sealed class ComplaintMaintenanceService(IServiceScopeFactory scopes, ILogger<ComplaintMaintenanceService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var lifecycle = scope.ServiceProvider.GetRequiredService<ComplaintLifecycle>();
                var now = DateTimeOffset.UtcNow;
                var closed = await ComplaintLifecycle.AutoCloseDueAsync(db, lifecycle, now, stoppingToken);
                var lifted = await ComplaintLifecycle.LiftExpiredSuspensionsAsync(db, lifecycle, now, stoppingToken);
                if (closed + lifted > 0) logger.LogInformation("Maintenance closed {Closed} complaints and lifted {Lifted} suspensions.", closed, lifted);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Complaint maintenance run failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
