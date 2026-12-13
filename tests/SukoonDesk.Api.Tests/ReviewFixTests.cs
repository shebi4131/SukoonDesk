using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Endpoints;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Tests;

public class ReviewFixTests
{
    private static ComplaintLifecycle Lifecycle(AppDbContext db, MemoryStorage? storage = null) =>
        new(db, new ComplaintNotifier(db, new NotificationDispatcher(db, new RecordingEmailSender(), new NoWhatsApp(), NullLogger<NotificationDispatcher>.Instance)), storage ?? new MemoryStorage());

    private static IFormFile File(byte[] bytes, string name = "file") =>
        new FormFile(new MemoryStream(bytes), 0, bytes.Length, name, "photo.jpg") { Headers = new HeaderDictionary(), ContentType = "image/jpeg" };
    private static readonly byte[] JpegBytes = [0xff, 0xd8, 0xff, 0xe0, 0, 0x10, 0x4a, 0x46, 0x49, 0x46, 0, 1];

    private static async Task<Complaint> AddAsync(TestDb t, ComplaintStatus status, Action<Complaint>? edit = null)
    {
        var c = t.NewComplaint(status, assignedTo: status == ComplaintStatus.Submitted ? null : t.Seed.SupervisorId);
        edit?.Invoke(c);
        t.Db.Complaints.Add(c);
        await t.Db.SaveChangesAsync();
        return c;
    }

    [Fact]
    public async Task Suspended_resident_cannot_send_a_completed_complaint_back()
    {
        using var t = await TestDb.CreateAsync();
        var c = await AddAsync(t, ComplaintStatus.Resolved, x => x.ResolvedAt = DateTimeOffset.UtcNow);
        var member = await t.Db.TenantMemberships.SingleAsync(x => x.Id == t.Seed.ResidentId);
        member.Status = MembershipStatus.Suspended;
        member.SuspendedUntil = DateTimeOffset.UtcNow.AddDays(3);
        await t.Db.SaveChangesAsync();

        Assert.NotNull(await Lifecycle(t.Db).NotResolvedAsync(c, t.Seed.ResidentId, "Still broken", default));
        Assert.Equal(ComplaintStatus.Resolved, (await t.Reopen().Complaints.SingleAsync(x => x.Id == c.Id)).Status);
    }

    [Fact]
    public async Task Acknowledged_complaints_stay_hidden_from_supervisors()
    {
        using var t = await TestDb.CreateAsync();
        var c = t.NewComplaint(ComplaintStatus.Acknowledged, assignedTo: t.Seed.SupervisorId);
        Assert.False(ComplaintRules.IsVisible(c, new ComplaintViewer(t.Seed.SupervisorId, false, true, true)));
    }

    [Fact]
    public async Task Auto_close_from_two_requests_closes_once()
    {
        using var t = await TestDb.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        var c = await AddAsync(t, ComplaintStatus.Resolved, x => x.ResolvedAt = now.AddDays(-2));
        using var other = t.NewContext();
        var stale = await other.Complaints.SingleAsync(x => x.Id == c.Id);

        Assert.True(await Lifecycle(t.Db).AutoCloseIfDueAsync(c, now, default));
        Assert.False(await Lifecycle(other).AutoCloseIfDueAsync(stale, now, default));

        using var check = t.NewContext();
        Assert.Equal(1, await check.ComplaintStatusEvents.CountAsync(x => x.ComplaintId == c.Id && x.ToStatus == ComplaintStatus.Closed));
        Assert.Equal(1, await check.Notifications.CountAsync(x => x.MembershipId == t.Seed.ResidentId && x.Title == "Complaint closed"));
    }

    [Fact]
    public async Task Failed_completion_leaves_no_stored_files()
    {
        using var t = await TestDb.CreateAsync();
        var c = await AddAsync(t, ComplaintStatus.InProgress);
        var storage = new MemoryStorage();
        var error = await Lifecycle(t.Db, storage).CompleteAsync(c, new ComplaintViewer(t.Seed.SupervisorId, false, true, true), null,
            [File(JpegBytes, "photos"), File("not an image"u8.ToArray(), "photos")], default);

        Assert.NotNull(error);
        Assert.Empty(storage.Files);
        Assert.Equal(0, await t.Db.ComplaintAttachments.CountAsync(x => x.ComplaintId == c.Id));
    }

    [Fact]
    public async Task Resident_evidence_still_uploads_just_after_a_quick_approval()
    {
        using var t = await TestDb.CreateAsync();
        var fresh = await AddAsync(t, ComplaintStatus.Assigned, x => { x.CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-2); x.ApprovedAt = DateTimeOffset.UtcNow; });
        var old = await AddAsync(t, ComplaintStatus.Assigned, x => { x.CreatedAt = DateTimeOffset.UtcNow.AddHours(-3); x.ApprovedAt = DateTimeOffset.UtcNow.AddHours(-2); });

        Assert.Null((await AttachmentStore.SaveAsync(File(JpegBytes), fresh, null, t.Seed.ResidentId, t.Db, new MemoryStorage(), default)).Error);
        Assert.NotNull((await AttachmentStore.SaveAsync(File(JpegBytes), old, null, t.Seed.ResidentId, t.Db, new MemoryStorage(), default)).Error);
    }

    [Fact]
    public void Block_open_count_ignores_complaints_waiting_for_approval()
    {
        Assert.False(BlockService.CountsAsOpen(ComplaintStatus.Submitted));
        Assert.False(BlockService.CountsAsOpen(ComplaintStatus.Acknowledged));
        Assert.False(BlockService.CountsAsOpen(ComplaintStatus.Closed));
        Assert.True(BlockService.CountsAsOpen(ComplaintStatus.InProgress));
        Assert.True(BlockService.CountsAsOpen(ComplaintStatus.Resolved));
    }

    [Fact]
    public void Supervisor_sees_only_their_own_report_row()
    {
        var me = Guid.NewGuid();
        SupervisorReportRow Row(Guid id) => new(id, "x", [], 0, 0, 0, 0, 0, 0, 0, null, null, null, 0, null);
        var rows = new[] { Row(me), Row(Guid.NewGuid()) };

        Assert.Single(SupervisorReport.ForViewer(rows, new ComplaintViewer(me, false, false, true)));
        Assert.Equal(2, SupervisorReport.ForViewer(rows, new ComplaintViewer(me, false, true, true)).Count);
        Assert.Equal(2, SupervisorReport.ForViewer(rows, new ComplaintViewer(me, true, false, false)).Count);
    }
}
