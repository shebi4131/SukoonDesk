using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Endpoints;

namespace SukoonDesk.Api.Tests;

public class ModerationTests
{
    private static async Task<Block> AddBlockAsync(TestDb t, Guid? supervisor)
    {
        var block = new Block { TenantId = t.Seed.TenantId, ProjectId = t.Seed.ProjectId, Name = "Block A", Code = "A", SupervisorMembershipId = supervisor };
        t.Db.Blocks.Add(block);
        var member = await t.Db.PublicMembers.SingleAsync();
        member.BlockId = block.Id;
        await t.Db.SaveChangesAsync();
        return block;
    }

    private static async Task<Complaint> SubmitAsync(TestDb t, ComplaintModeration moderation)
    {
        var member = await t.Db.PublicMembers.Include(x => x.Tenant).Include(x => x.Project).SingleAsync();
        var result = await moderation.SubmitAsync(member, new PublicComplaintRequest("Leaking pipe", "Water leaking near gate", null, t.Seed.CategoryId, null, PolicyAccepted: true), default);
        Assert.Null(result.Error);
        return result.Complaint!;
    }

    private static Task<List<Notification>> NotesFor(TestDb t, Guid membershipId) =>
        t.Db.Notifications.Where(x => x.MembershipId == membershipId).ToListAsync();

    [Fact]
    public async Task Public_complaint_starts_submitted_and_notifies_admins_only()
    {
        using var t = await TestDb.CreateAsync();
        var block = await AddBlockAsync(t, t.Seed.SupervisorId);
        var (moderation, _, email) = Services.For(t.Db);

        var c = await SubmitAsync(t, moderation);

        Assert.Equal(ComplaintStatus.Submitted, c.Status);
        Assert.Equal(block.Id, c.BlockId);
        Assert.Null(c.AssignedToMembershipId);
        Assert.NotNull(c.PolicyAcceptedAt);
        Assert.Single(await NotesFor(t, t.Seed.ResidentId));
        Assert.Single(await NotesFor(t, t.Seed.AdminId));
        Assert.Empty(await NotesFor(t, t.Seed.SupervisorId));
        Assert.Empty(await NotesFor(t, t.Seed.ManagerId));
        Assert.Contains(email.Sent, x => x.To == "resident@test.local");
    }

    [Fact]
    public async Task Public_complaint_requires_policy_acceptance()
    {
        using var t = await TestDb.CreateAsync();
        var (moderation, _, _) = Services.For(t.Db);
        var member = await t.Db.PublicMembers.Include(x => x.Tenant).Include(x => x.Project).SingleAsync();
        await AddBlockAsync(t, null);
        var result = await moderation.SubmitAsync(member, new PublicComplaintRequest("T", "D", null, t.Seed.CategoryId, null, PolicyAccepted: false), default);
        Assert.NotNull(result.Error);
        Assert.Equal(0, await t.Db.Complaints.CountAsync());
    }

    [Fact]
    public async Task Public_complaint_requires_block()
    {
        using var t = await TestDb.CreateAsync();
        var (moderation, _, _) = Services.For(t.Db);
        var member = await t.Db.PublicMembers.Include(x => x.Tenant).Include(x => x.Project).SingleAsync();
        var result = await moderation.SubmitAsync(member, new PublicComplaintRequest("T", "D", null, t.Seed.CategoryId, null, PolicyAccepted: true), default);
        Assert.Contains("block", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Approve_with_block_supervisor_assigns_and_notifies()
    {
        using var t = await TestDb.CreateAsync();
        await AddBlockAsync(t, t.Seed.SupervisorId);
        var (moderation, _, email) = Services.For(t.Db);
        var c = await SubmitAsync(t, moderation);
        email.Sent.Clear();

        await moderation.ApproveAsync(c, t.Seed.AdminId, null, ComplaintPriority.High, default);

        c = await t.Reopen().Complaints.SingleAsync();
        Assert.Equal(ComplaintStatus.Assigned, c.Status);
        Assert.Equal(t.Seed.SupervisorId, c.AssignedToMembershipId);
        Assert.Equal(t.Seed.AdminId, c.ApprovedByMembershipId);
        Assert.Equal(ComplaintPriority.High, c.Priority);
        Assert.True(c.DueAt > c.ApprovedAt);
        Assert.Single(await NotesFor(t, t.Seed.SupervisorId));
        var approval = (await NotesFor(t, t.Seed.ResidentId)).Single(x => x.Title.Contains("approved", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(c.Number, approval.Message);
        Assert.Contains("supervisor", approval.Message);
        Assert.Contains("Block A", approval.Message);
        Assert.Contains("Assigned", approval.Message);
        Assert.Contains("Target date", approval.Message);
        Assert.Contains(email.Sent, x => x.To == "resident@test.local" && x.Html.Contains(c.Number));
        Assert.Contains(email.Sent, x => x.To == "supervisor@test.local");
        Assert.Equal(2, await t.Db.ComplaintStatusEvents.CountAsync());
    }

    [Fact]
    public async Task Approve_without_block_supervisor_sets_Approved()
    {
        using var t = await TestDb.CreateAsync();
        await AddBlockAsync(t, null);
        var (moderation, _, _) = Services.For(t.Db);
        var c = await SubmitAsync(t, moderation);

        await moderation.ApproveAsync(c, t.Seed.AdminId, null, null, default);

        c = await t.Reopen().Complaints.SingleAsync();
        Assert.Equal(ComplaintStatus.Approved, c.Status);
        Assert.Null(c.AssignedToMembershipId);
        Assert.Contains(await NotesFor(t, t.Seed.AdminId), x => x.Title.Contains("No supervisor"));
    }

    [Fact]
    public async Task Approve_rejects_non_submitted()
    {
        using var t = await TestDb.CreateAsync();
        var (moderation, _, _) = Services.For(t.Db);
        var c = t.NewComplaint(ComplaintStatus.Assigned);
        t.Db.Complaints.Add(c);
        await t.Db.SaveChangesAsync();
        Assert.NotNull(await moderation.ApproveAsync(c, t.Seed.AdminId, null, null, default));
    }

    [Fact]
    public async Task Decline_and_suspend_sets_7_day_suspension()
    {
        using var t = await TestDb.CreateAsync();
        await AddBlockAsync(t, t.Seed.SupervisorId);
        var (moderation, _, _) = Services.For(t.Db);
        var c = await SubmitAsync(t, moderation);
        var before = DateTimeOffset.UtcNow;

        await moderation.DeclineAsync(c, t.Seed.AdminId, DeclineReason.AbusiveLanguage, "Insulting words", suspend: true, default);

        var db = t.Reopen();
        c = await db.Complaints.SingleAsync();
        Assert.Equal(ComplaintStatus.Rejected, c.Status);
        Assert.Contains("Abusive", c.DeclineReason);
        var member = await db.TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        Assert.Equal(MembershipStatus.Suspended, member.Status);
        Assert.InRange(member.SuspendedUntil!.Value, before.AddDays(7).AddMinutes(-1), before.AddDays(7).AddMinutes(1));
        Assert.Contains(await db.Notifications.Where(x => x.MembershipId == t.Seed.ResidentId).ToListAsync(), x => x.Message.Contains("suspended"));
        Assert.Empty(await NotesFor(t, t.Seed.SupervisorId));
    }

    [Fact]
    public async Task Decline_without_suspend_keeps_member_active()
    {
        using var t = await TestDb.CreateAsync();
        await AddBlockAsync(t, t.Seed.SupervisorId);
        var (moderation, _, _) = Services.For(t.Db);
        var c = await SubmitAsync(t, moderation);

        await moderation.DeclineAsync(c, t.Seed.AdminId, DeclineReason.Duplicate, null, suspend: false, default);

        var member = await t.Reopen().TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        Assert.Equal(MembershipStatus.Active, member.Status);
        Assert.Null(member.SuspendedUntil);
    }

    [Fact]
    public async Task Staff_created_complaint_skips_moderation()
    {
        using var t = await TestDb.CreateAsync();
        var block = await AddBlockAsync(t, t.Seed.SupervisorId);
        var (moderation, _, _) = Services.For(t.Db);

        var result = await moderation.CreateByStaffAsync(t.Seed.TenantId, t.Seed.ManagerId,
            new CreateComplaintRequest("Street light", "Broken light", "Street 4", t.Seed.CategoryId, null, block.Id), default);

        Assert.Null(result.Error);
        var c = await t.Reopen().Complaints.SingleAsync();
        Assert.Equal(ComplaintStatus.Assigned, c.Status);
        Assert.Equal(t.Seed.SupervisorId, c.AssignedToMembershipId);
        Assert.NotNull(c.ApprovedAt);
        Assert.DoesNotContain(await NotesFor(t, t.Seed.AdminId), x => x.Title.Contains("awaiting"));
    }

    [Fact]
    public async Task Staff_creator_gets_no_resident_approval_notice()
    {
        using var t = await TestDb.CreateAsync();
        var block = await AddBlockAsync(t, t.Seed.SupervisorId);
        var (moderation, _, email) = Services.For(t.Db);

        await moderation.CreateByStaffAsync(t.Seed.TenantId, t.Seed.ManagerId,
            new CreateComplaintRequest("Street light", "Broken light", "Street 4", t.Seed.CategoryId, null, block.Id), default);

        Assert.DoesNotContain(await NotesFor(t, t.Seed.ManagerId), x => x.Title == "Complaint approved");
        Assert.DoesNotContain(email.Sent, x => x.To == "manager@test.local");
        Assert.Contains(await NotesFor(t, t.Seed.SupervisorId), x => x.Title == "New complaint assigned");
    }
}
