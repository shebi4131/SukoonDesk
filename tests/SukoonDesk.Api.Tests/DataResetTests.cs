using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Tests;

public class DataResetTests
{
    [Fact]
    public async Task Keeps_only_platform_admin()
    {
        using var t = await TestDb.CreateAsync();
        var db = t.Db;
        // Platform admin lives in its own administration tenant.
        var adminTenant = new Tenant { Name = "SukoonDesk Admin", Slug = "sukoondesk-admin" };
        db.Tenants.Add(adminTenant);
        var platformUser = new ApplicationUser { UserName = "root@test.local", Email = "root@test.local", DisplayName = "Root", IsPlatformAdmin = true };
        db.Users.Add(platformUser);
        db.TenantMemberships.Add(new TenantMembership { TenantId = adminTenant.Id, UserId = platformUser.Id });
        var complaint = t.NewComplaint();
        db.Complaints.Add(complaint);
        db.Notifications.Add(new Notification { TenantId = t.Seed.TenantId, MembershipId = t.Seed.ResidentId, Title = "x", Message = "x", Type = "info", Link = "/" });
        db.AppSettings.Add(new AppSetting { TenantId = null, Key = "global.test", Value = "1" });
        await db.SaveChangesAsync();
        var permissionCount = await db.Permissions.CountAsync();
        var storage = new MemoryStorage();
        storage.Files[StorageKeys.Complaint(t.Seed.TenantId, complaint.Id, "a.jpg")] = new StoredObject([1], "image/jpeg");

        var result = await DataReset.RunAsync(db, storage, NullLogger.Instance, default);

        db = t.Reopen();
        Assert.Equal(1, result.TenantsDeleted);
        Assert.False(await db.Tenants.AnyAsync(x => x.Id == t.Seed.TenantId));
        Assert.True(await db.Tenants.AnyAsync(x => x.Id == adminTenant.Id));
        Assert.Equal(["root@test.local"], await db.Users.Select(x => x.Email!).ToListAsync());
        Assert.Equal(0, await db.Complaints.CountAsync());
        Assert.Equal(0, await db.Notifications.CountAsync());
        Assert.Equal(0, await db.PublicMembers.CountAsync());
        Assert.Equal(permissionCount, await db.Permissions.CountAsync());
        Assert.True(await db.AppSettings.AnyAsync(x => x.Key == "global.test"));
        Assert.Empty(storage.Files);
    }

    [Fact]
    public async Task Platform_admin_membership_in_a_society_does_not_keep_it()
    {
        using var t = await TestDb.CreateAsync();
        var db = t.Db;
        var adminTenant = new Tenant { Name = "SukoonDesk Admin", Slug = "sukoondesk-admin" };
        db.Tenants.Add(adminTenant);
        var platformUser = new ApplicationUser { UserName = "root@test.local", Email = "root@test.local", DisplayName = "Root", IsPlatformAdmin = true };
        db.Users.Add(platformUser);
        db.TenantMemberships.Add(new TenantMembership { TenantId = adminTenant.Id, UserId = platformUser.Id });
        // The same platform admin was also added to the society as staff.
        db.TenantMemberships.Add(new TenantMembership { TenantId = t.Seed.TenantId, UserId = platformUser.Id });
        await db.SaveChangesAsync();

        var result = await DataReset.RunAsync(db, new MemoryStorage(), NullLogger.Instance, default);

        db = t.Reopen();
        Assert.Equal(1, result.TenantsDeleted);
        Assert.False(await db.Tenants.AnyAsync(x => x.Id == t.Seed.TenantId));
        Assert.True(await db.Tenants.AnyAsync(x => x.Id == adminTenant.Id));
        Assert.Equal(["root@test.local"], await db.Users.Select(x => x.Email!).ToListAsync());
        Assert.Equal(1, await db.TenantMemberships.CountAsync());
    }
}
