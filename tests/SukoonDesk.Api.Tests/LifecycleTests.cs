using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Endpoints;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Tests;

public class LifecycleTests
{
    private static ComplaintLifecycle Lifecycle(TestDb t, MemoryStorage? storage = null)
    {
        var email = new RecordingEmailSender();
        var dispatcher = new NotificationDispatcher(t.Db, email, new NoWhatsApp(), NullLogger<NotificationDispatcher>.Instance);
        return new ComplaintLifecycle(t.Db, new ComplaintNotifier(t.Db, dispatcher), storage ?? new MemoryStorage());
    }

    private static async Task<Complaint> AddAsync(TestDb t, ComplaintStatus status, DateTimeOffset? resolvedAt = null)
    {
        var c = t.NewComplaint(status, assignedTo: t.Seed.SupervisorId);
        c.ResolvedAt = resolvedAt;
        c.ApprovedAt = DateTimeOffset.UtcNow.AddDays(-2);
        c.ApprovedByMembershipId = t.Seed.AdminId;
        t.Db.Complaints.Add(c);
        await t.Db.SaveChangesAsync();
        return c;
    }

    private static ComplaintViewer Supervisor(TestDb t) => new(t.Seed.SupervisorId, false, true, true);

    public static IFormFile Jpeg()
    {
        var bytes = new byte[] { 0xff, 0xd8, 0xff, 0xe0, 0, 0x10, 0x4a, 0x46, 0x49, 0x46, 0, 1 };
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photos", "proof.jpg") { Headers = new HeaderDictionary(), ContentType = "image/jpeg" };
    }

    [Fact]
    public async Task Complete_requires_note_or_photo()
    {
        using var t = await TestDb.CreateAsync();
        var c = await AddAsync(t, ComplaintStatus.InProgress);
        var lifecycle = Lifecycle(t);

        Assert.NotNull(await lifecycle.CompleteAsync(c, Supervisor(t), "too short", [], default));
        Assert.Equal(ComplaintStatus.InProgress, c.Status);
        Assert.Null(await lifecycle.CompleteAsync(c, Supervisor(t), "Pipe replaced and tested.", [], default));
        Assert.Equal(ComplaintStatus.Resolved, c.Status);
        Assert.NotNull(c.ResolvedAt);
        var comment = await t.Db.ComplaintComments.SingleAsync();
        Assert.False(comment.IsInternal);
        Assert.Contains("Pipe replaced", comment.Body);
    }

    [Fact]
    public async Task Complete_with_photo_only_attaches_proof()
    {
        using var t = await TestDb.CreateAsync();
        var c = await AddAsync(t, ComplaintStatus.Assigned);
        var storage = new MemoryStorage();
        Assert.Null(await Lifecycle(t, storage).CompleteAsync(c, Supervisor(t), null, [Jpeg()], default));
        Assert.Equal(ComplaintStatus.Resolved, c.Status);
        var attachment = await t.Db.ComplaintAttachments.SingleAsync();
        Assert.NotNull(attachment.CommentId);
        Assert.Single(storage.Files);
    }

    [Fact]
    public async Task Resident_confirm_closes()
    {
        using var t = await TestDb.CreateAsync();
        var c = await AddAsync(t, ComplaintStatus.Resolved, DateTimeOffset.UtcNow);
        Assert.Null(await Lifecycle(t).ConfirmAsync(c, t.Seed.ResidentId, default));
        Assert.Equal(ComplaintStatus.Closed, c.Status);
        Assert.NotNull(c.ClosedAt);
        Assert.Contains(await t.Db.Notifications.Where(x => x.MembershipId == t.Seed.SupervisorId).ToListAsync(), x => x.Title == "Complaint closed");
    }

    [Fact]
    public async Task Only_owner_can_confirm()
    {
        using var t = await TestDb.CreateAsync();
        var c = await AddAsync(t, ComplaintStatus.Resolved, DateTimeOffset.UtcNow);
        Assert.NotNull(await Lifecycle(t).ConfirmAsync(c, t.Seed.SupervisorId, default));
        Assert.Equal(ComplaintStatus.Resolved, c.Status);
    }

    [Fact]
    public async Task Not_resolved_reassigns_same_supervisor()
    {
        using var t = await TestDb.CreateAsync();
        var c = await AddAsync(t, ComplaintStatus.Resolved, DateTimeOffset.UtcNow);
        Assert.Null(await Lifecycle(t).NotResolvedAsync(c, t.Seed.ResidentId, "Still leaking", default));
        Assert.Equal(ComplaintStatus.Assigned, c.Status);
        Assert.Equal(t.Seed.SupervisorId, c.AssignedToMembershipId);
        Assert.Null(c.ResolvedAt);
        var events = (await t.Db.ComplaintStatusEvents.ToListAsync()).OrderBy(x => x.CreatedAt).Select(x => x.ToStatus).ToList();
        Assert.Equal([ComplaintStatus.Reopened, ComplaintStatus.Assigned], events);
        Assert.Contains(await t.Db.Notifications.Where(x => x.MembershipId == t.Seed.SupervisorId).ToListAsync(), x => x.Title == "Complaint reopened");
    }

    [Fact]
    public async Task AutoClose_closes_after_24h_only()
    {
        using var t = await TestDb.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        var young = await AddAsync(t, ComplaintStatus.Resolved, now.AddHours(-23));
        var old = await AddAsync(t, ComplaintStatus.Resolved, now.AddHours(-24));

        var closed = await ComplaintLifecycle.AutoCloseDueAsync(t.Db, Lifecycle(t), now, default);

        Assert.Equal(1, closed);
        var db = t.Reopen();
        Assert.Equal(ComplaintStatus.Resolved, (await db.Complaints.SingleAsync(x => x.Id == young.Id)).Status);
        var closedRow = await db.Complaints.SingleAsync(x => x.Id == old.Id);
        Assert.Equal(ComplaintStatus.Closed, closedRow.Status);
        Assert.Contains(await db.ComplaintStatusEvents.Where(x => x.ComplaintId == old.Id).ToListAsync(), x => x.Note.Contains("Automatically closed"));
    }

    [Fact]
    public async Task AutoClose_respects_tenant_setting()
    {
        using var t = await TestDb.CreateAsync();
        t.Db.AppSettings.Add(new AppSetting { TenantId = t.Seed.TenantId, Key = "complaints.autoCloseHours", Value = "48" });
        var now = DateTimeOffset.UtcNow;
        await AddAsync(t, ComplaintStatus.Resolved, now.AddHours(-30));
        Assert.Equal(0, await ComplaintLifecycle.AutoCloseDueAsync(t.Db, Lifecycle(t), now, default));
    }

    [Fact]
    public async Task AutoClose_is_idempotent()
    {
        using var t = await TestDb.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        var c = await AddAsync(t, ComplaintStatus.Resolved, now.AddDays(-5));
        await ComplaintLifecycle.AutoCloseDueAsync(t.Db, Lifecycle(t), now, default);
        await ComplaintLifecycle.AutoCloseDueAsync(t.Db, Lifecycle(t), now, default);
        Assert.Equal(1, await t.Db.ComplaintStatusEvents.CountAsync(x => x.ComplaintId == c.Id && x.ToStatus == ComplaintStatus.Closed));
    }

    [Fact]
    public async Task Suspended_resident_cannot_create_complaint()
    {
        using var t = await TestDb.CreateAsync();
        var membership = await t.Db.TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        membership.Status = MembershipStatus.Suspended;
        membership.SuspendedUntil = DateTimeOffset.UtcNow.AddDays(3);
        membership.SuspensionReason = "Abusive language";
        await t.Db.SaveChangesAsync();
        var member = await t.Db.PublicMembers.Include(x => x.Membership).Include(x => x.Tenant).Include(x => x.Project).SingleAsync();
        var (moderation, _, _) = Services.For(t.Db);

        var result = await moderation.SubmitAsync(member, new PublicComplaintRequest("T", "Desc", null, t.Seed.CategoryId, null, true), default);

        Assert.Contains("suspended", result.Error);
        Assert.Equal(0, await t.Db.Complaints.CountAsync());
    }

    [Fact]
    public async Task Expired_suspension_is_lifted_and_notified()
    {
        using var t = await TestDb.CreateAsync();
        var membership = await t.Db.TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        membership.Status = MembershipStatus.Suspended;
        membership.SuspendedUntil = DateTimeOffset.UtcNow.AddMinutes(-1);
        await t.Db.SaveChangesAsync();

        Assert.Equal(1, await ComplaintLifecycle.LiftExpiredSuspensionsAsync(t.Db, Lifecycle(t), DateTimeOffset.UtcNow, default));

        membership = await t.Reopen().TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        Assert.Equal(MembershipStatus.Active, membership.Status);
        Assert.Null(membership.SuspendedUntil);
        Assert.Contains(await t.Db.Notifications.Where(x => x.MembershipId == t.Seed.ResidentId).ToListAsync(), x => x.Title == "Account active again");
    }

    [Fact]
    public void Manual_suspension_still_blocks_sign_in()
    {
        Assert.False(PublicEndpoints.CanUsePortal(new TenantMembership { Status = MembershipStatus.Suspended }));
        Assert.True(PublicEndpoints.CanUsePortal(new TenantMembership { Status = MembershipStatus.Suspended, SuspendedUntil = DateTimeOffset.UtcNow.AddDays(1) }));
        Assert.True(PublicEndpoints.CanUsePortal(new TenantMembership { Status = MembershipStatus.Active }));
        Assert.False(PublicEndpoints.CanUsePortal(new TenantMembership { Status = MembershipStatus.Pending }));
    }

    [Fact]
    public async Task Manual_status_change_clears_timed_suspension_and_saves()
    {
        using var t = await TestDb.CreateAsync();
        var member = await t.Db.TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        member.Status = MembershipStatus.Suspended;
        member.SuspendedUntil = DateTimeOffset.UtcNow.AddDays(5);
        member.SuspensionReason = "Declined: abusive";
        await t.Db.SaveChangesAsync();

        MembershipStatusChange.Apply(member, MembershipStatus.Active);
        await t.Db.SaveChangesAsync();

        var saved = await t.Reopen().TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        Assert.Equal(MembershipStatus.Active, saved.Status);
        Assert.Null(saved.SuspendedUntil);
        Assert.Equal(string.Empty, saved.SuspensionReason);
    }
}
