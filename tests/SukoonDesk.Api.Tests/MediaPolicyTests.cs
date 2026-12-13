using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;

namespace SukoonDesk.Api.Tests;

public class MediaPolicyTests
{
    private static readonly byte[] JpegHead = [0xff, 0xd8, 0xff, 0xe0];
    private static readonly byte[] WebmHead = [0x1a, 0x45, 0xdf, 0xa3];
    private static readonly byte[] Mp4Head = [0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m'];

    private static IFormFile File(byte[] head, string contentType, long size = 64, string name = "file")
    {
        var bytes = new byte[size];
        head.CopyTo(bytes, 0);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = contentType };
    }

    private static async Task<(TestDb T, Complaint C, MemoryStorage S)> SetupAsync(ComplaintStatus status = ComplaintStatus.Submitted)
    {
        var t = await TestDb.CreateAsync();
        var c = t.NewComplaint(status);
        t.Db.Complaints.Add(c);
        await t.Db.SaveChangesAsync();
        return (t, c, new MemoryStorage());
    }

    private static Task<AttachmentResult> Save(TestDb t, Complaint c, MemoryStorage s, IFormFile f) =>
        AttachmentStore.SaveAsync(f, c, null, t.Seed.ResidentId, t.Db, s, default);

    [Fact]
    public void Classifies_supported_types()
    {
        Assert.Equal(MediaKind.Image, MediaPolicy.Classify("image/png"));
        Assert.Equal(MediaKind.Audio, MediaPolicy.Classify("audio/webm;codecs=opus"));
        Assert.Equal(MediaKind.Audio, MediaPolicy.Classify("audio/mp4"));
        Assert.Equal(MediaKind.Video, MediaPolicy.Classify("video/quicktime"));
        Assert.Null(MediaPolicy.Classify("application/pdf"));
        Assert.Equal(3 * 1024 * 1024, MediaPolicy.MaxBytes(MediaKind.Audio));
        Assert.Equal(25 * 1024 * 1024, MediaPolicy.MaxBytes(MediaKind.Video));
    }

    [Fact]
    public async Task Fourth_image_rejected()
    {
        var (t, c, s) = await SetupAsync();
        using var _ = t;
        for (var i = 0; i < 3; i++) Assert.Null((await Save(t, c, s, File(JpegHead, "image/jpeg"))).Error);
        Assert.Contains("3", (await Save(t, c, s, File(JpegHead, "image/jpeg"))).Error);
    }

    [Fact]
    public async Task Second_video_rejected()
    {
        var (t, c, s) = await SetupAsync();
        using var _ = t;
        Assert.Null((await Save(t, c, s, File(Mp4Head, "video/mp4"))).Error);
        Assert.NotNull((await Save(t, c, s, File(WebmHead, "video/webm"))).Error);
        Assert.Null((await Save(t, c, s, File(WebmHead, "audio/webm"))).Error);
        Assert.NotNull((await Save(t, c, s, File(WebmHead, "audio/webm"))).Error);
    }

    [Fact]
    public async Task Audio_over_3MB_rejected()
    {
        var (t, c, s) = await SetupAsync();
        using var _ = t;
        Assert.NotNull((await Save(t, c, s, File(WebmHead, "audio/webm", 3 * 1024 * 1024 + 1))).Error);
    }

    [Fact]
    public async Task Fake_mp4_signature_rejected()
    {
        var (t, c, s) = await SetupAsync();
        using var _ = t;
        Assert.NotNull((await Save(t, c, s, File(JpegHead, "video/mp4"))).Error);
        Assert.Empty(s.Files);
    }

    [Fact]
    public async Task Media_after_approval_rejected()
    {
        var (t, c, s) = await SetupAsync(ComplaintStatus.Assigned);
        using var _ = t;
        c.CreatedAt = DateTimeOffset.UtcNow - AttachmentStore.EvidenceGrace - TimeSpan.FromMinutes(1);
        Assert.NotNull((await Save(t, c, s, File(JpegHead, "image/jpeg"))).Error);
    }

    [Fact]
    public async Task Comment_attachments_must_be_images()
    {
        var (t, c, s) = await SetupAsync(ComplaintStatus.InProgress);
        using var _ = t;
        var comment = new ComplaintComment { TenantId = c.TenantId, ComplaintId = c.Id, AuthorMembershipId = t.Seed.ResidentId, Body = "x" };
        t.Db.ComplaintComments.Add(comment);
        await t.Db.SaveChangesAsync();
        Assert.Null((await AttachmentStore.SaveAsync(File(JpegHead, "image/jpeg"), c, comment.Id, t.Seed.ResidentId, t.Db, s, default)).Error);
        Assert.NotNull((await AttachmentStore.SaveAsync(File(Mp4Head, "video/mp4"), c, comment.Id, t.Seed.ResidentId, t.Db, s, default)).Error);
    }

    [Fact]
    public async Task File_of_submitted_complaint_hidden_from_supervisor()
    {
        var (t, c, s) = await SetupAsync();
        using var _ = t;
        var a = (await Save(t, c, s, File(Mp4Head, "video/mp4"))).Attachment!;
        a = await t.Db.ComplaintAttachments.Include(x => x.Complaint).SingleAsync(x => x.Id == a.Id);
        var supervisor = await ComplaintViewerFactory.ForStaffAsync(t.Db, t.Seed.SupervisorId);
        var manager = await ComplaintViewerFactory.ForStaffAsync(t.Db, t.Seed.ManagerId);
        Assert.False(AttachmentAccess.CanStaffDownload(a, t.Seed.TenantId, supervisor));
        Assert.False(AttachmentAccess.CanStaffDownload(a, t.Seed.TenantId, manager));
        Assert.False(AttachmentAccess.CanStaffDownload(a, Guid.NewGuid(), await ComplaintViewerFactory.ForStaffAsync(t.Db, t.Seed.AdminId)));
    }

    [Fact]
    public async Task Admin_can_stream_video_of_submitted()
    {
        var (t, c, s) = await SetupAsync();
        using var _ = t;
        var a = (await Save(t, c, s, File(Mp4Head, "video/mp4"))).Attachment!;
        a = await t.Db.ComplaintAttachments.Include(x => x.Complaint).SingleAsync(x => x.Id == a.Id);
        Assert.True(AttachmentAccess.CanStaffDownload(a, t.Seed.TenantId, await ComplaintViewerFactory.ForStaffAsync(t.Db, t.Seed.AdminId)));
        Assert.True(AttachmentAccess.CanResidentDownload(a, t.Seed.TenantId, t.Seed.ResidentId));
        Assert.False(AttachmentAccess.CanResidentDownload(a, t.Seed.TenantId, Guid.NewGuid()));
    }
}
