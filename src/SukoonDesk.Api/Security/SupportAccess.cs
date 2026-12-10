using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Security;

/// <summary>
/// A platform administrator opens a society through one support membership with the Society Administrator role.
/// That membership is left out of the society's people, assignee and allowance lists.
/// </summary>
public static class SupportAccess
{
    public static async Task<TenantMembership> EnsureMembershipAsync(AppDbContext db, Guid userId, Guid tenantId, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(x => x.Id == userId, ct);
        user.IsPlatformAdmin = true;
        var membership = await db.TenantMemberships.SingleOrDefaultAsync(x => x.UserId == userId && x.TenantId == tenantId, ct);
        if (membership is null)
        {
            membership = new TenantMembership { TenantId = tenantId, UserId = userId, Status = MembershipStatus.Active };
            db.TenantMemberships.Add(membership);
        }
        else
        {
            membership.Status = MembershipStatus.Active;
            membership.SuspendedUntil = null;
            membership.SuspensionReason = string.Empty;
        }
        var adminRole = await db.TenantRoles.SingleAsync(x => x.TenantId == tenantId && x.Name == "Society Administrator", ct);
        if (!await db.MembershipRoles.AnyAsync(x => x.MembershipId == membership.Id && x.RoleId == adminRole.Id, ct))
            db.MembershipRoles.Add(new MembershipRole { MembershipId = membership.Id, RoleId = adminRole.Id });
        await db.SaveChangesAsync(ct);
        return membership;
    }

    public static IQueryable<TenantMembership> WithoutPlatformAdmins(IQueryable<TenantMembership> query) =>
        query.Where(x => !x.User.IsPlatformAdmin);
}
