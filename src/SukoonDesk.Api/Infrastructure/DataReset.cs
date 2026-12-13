using Microsoft.EntityFrameworkCore;

namespace SukoonDesk.Api.Infrastructure;

public sealed record DataResetResult(int TenantsDeleted, int UsersDeleted);

/// <summary>
/// Wipes every society and user except platform administrators and their administration tenant
/// (a tenant whose members are all platform admins).
/// Keeps the permission catalogue, global settings and Data Protection keys.
/// </summary>
public static class DataReset
{
    public static async Task<DataResetResult> RunAsync(AppDbContext db, IFileStorage storage, ILogger logger, CancellationToken ct)
    {
        // Keep only platform-administration tenants: ones whose every member is a platform admin.
        // A society that merely includes a platform admin as staff is still wiped.
        var doomed = await db.Tenants
            .Where(t => !db.TenantMemberships.Any(m => m.TenantId == t.Id)
                || db.TenantMemberships.Any(m => m.TenantId == t.Id && !m.User.IsPlatformAdmin))
            .Select(x => x.Id).ToListAsync(ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Notifications.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.ComplaintFeedback.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.ComplaintAttachments.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.ComplaintStatusEvents.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.ComplaintComments.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.Complaints.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.AssignmentRules.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.PublicMembers.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.Blocks.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.MembershipRoles.Where(x => doomed.Contains(x.Membership.TenantId)).ExecuteDeleteAsync(ct);
        await db.RolePermissions.Where(x => doomed.Contains(x.Role.TenantId)).ExecuteDeleteAsync(ct);
        await db.TenantRoles.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.AppSettings.Where(x => x.TenantId != null && doomed.Contains(x.TenantId.Value)).ExecuteDeleteAsync(ct);
        await db.ComplaintCategories.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.TenantProjects.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        await db.TenantMemberships.Where(x => doomed.Contains(x.TenantId)).ExecuteDeleteAsync(ct);
        var tenantsDeleted = await db.Tenants.Where(x => doomed.Contains(x.Id)).ExecuteDeleteAsync(ct);

        var orphanUsers = db.Users.Where(u => !u.IsPlatformAdmin && !db.TenantMemberships.Any(m => m.UserId == u.Id));
        await db.UserClaims.Where(x => orphanUsers.Any(u => u.Id == x.UserId)).ExecuteDeleteAsync(ct);
        await db.UserLogins.Where(x => orphanUsers.Any(u => u.Id == x.UserId)).ExecuteDeleteAsync(ct);
        await db.UserTokens.Where(x => orphanUsers.Any(u => u.Id == x.UserId)).ExecuteDeleteAsync(ct);
        await db.UserRoles.Where(x => orphanUsers.Any(u => u.Id == x.UserId)).ExecuteDeleteAsync(ct);
        var usersDeleted = await orphanUsers.ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);

        foreach (var tenantId in doomed) await storage.DeletePrefixAsync($"{tenantId:N}/", ct);
        logger.LogWarning("Data reset removed {Tenants} societies and {Users} users.", tenantsDeleted, usersDeleted);
        return new DataResetResult(tenantsDeleted, usersDeleted);
    }
}
