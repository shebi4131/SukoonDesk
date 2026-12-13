using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Security;

namespace SukoonDesk.Api.Tests;

public class SchemaTests
{
    [Fact]
    public void Status_values_are_stable()
    {
        Assert.Equal(0, (int)ComplaintStatus.Submitted);
        Assert.Equal(5, (int)ComplaintStatus.Resolved);
        Assert.Equal(9, (int)ComplaintStatus.Cancelled);
        Assert.Equal(10, (int)ComplaintStatus.Approved);
    }

    [Fact]
    public async Task Model_round_trips_new_fields()
    {
        using var t = await TestDb.CreateAsync();
        var block = new Block { TenantId = t.Seed.TenantId, ProjectId = t.Seed.ProjectId, Name = "Block A", Code = "A", SupervisorMembershipId = t.Seed.SupervisorId };
        t.Db.Blocks.Add(block);
        var approvedAt = DateTimeOffset.UtcNow;
        var complaint = t.NewComplaint(ComplaintStatus.Approved, block.Id);
        complaint.ApprovedAt = approvedAt;
        complaint.ApprovedByMembershipId = t.Seed.AdminId;
        complaint.PolicyAcceptedAt = approvedAt;
        complaint.DeclineReason = "";
        t.Db.Complaints.Add(complaint);
        var member = await t.Db.TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        member.SuspendedUntil = approvedAt.AddDays(7);
        member.SuspensionReason = "Abusive language";
        var pm = await t.Db.PublicMembers.SingleAsync();
        pm.BlockId = block.Id;
        await t.Db.SaveChangesAsync();

        var db = t.Reopen();
        var c = await db.Complaints.Include(x => x.Block).SingleAsync();
        Assert.Equal(ComplaintStatus.Approved, c.Status);
        Assert.Equal("A", c.Block!.Code);
        Assert.Equal(t.Seed.AdminId, c.ApprovedByMembershipId);
        Assert.NotNull(c.PolicyAcceptedAt);
        Assert.Equal(t.Seed.SupervisorId, (await db.Blocks.SingleAsync()).SupervisorMembershipId);
        Assert.Equal(block.Id, (await db.PublicMembers.SingleAsync()).BlockId);
        Assert.Equal("Abusive language", (await db.TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId)).SuspensionReason);
    }

    [Fact]
    public async Task Approve_permission_seeded_to_admin_only()
    {
        using var t = await TestDb.CreateAsync();
        var holders = await t.Db.RolePermissions.Where(x => x.Permission.Key == Permissions.ComplaintsApprove)
            .Select(x => x.Role.Name).ToListAsync();
        Assert.Equal(["Society Administrator"], holders);
    }

    [Fact]
    public async Task Complaint_settings_seeded_for_tenants()
    {
        using var t = await TestDb.CreateAsync();
        await SukoonDesk.Api.Infrastructure.SeedData.EnsureTenantComplaintSettingsAsync(t.Db);
        await SukoonDesk.Api.Infrastructure.SeedData.EnsureTenantComplaintSettingsAsync(t.Db);
        var settings = await t.Db.AppSettings.Where(x => x.TenantId == t.Seed.TenantId).ToDictionaryAsync(x => x.Key, x => x.Value);
        Assert.Equal("24", settings["complaints.autoCloseHours"]);
        var rules = settings["complaints.policy"].Split('\n');
        Assert.Contains("Every complaint is reviewed by the society administration before it is assigned.", rules);
        Assert.Equal(9, rules.Length);
    }
}
