using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Complaints;

public enum MediaKind { Image, Audio, Video }

public static class MediaPolicy
{
    private static readonly Dictionary<string, (MediaKind Kind, string Extension)> Types = new()
    {
        ["image/jpeg"] = (MediaKind.Image, ".jpg"), ["image/png"] = (MediaKind.Image, ".png"), ["image/webp"] = (MediaKind.Image, ".webp"),
        ["audio/webm"] = (MediaKind.Audio, ".weba"), ["audio/ogg"] = (MediaKind.Audio, ".ogg"), ["audio/mp4"] = (MediaKind.Audio, ".m4a"), ["audio/mpeg"] = (MediaKind.Audio, ".mp3"),
        ["video/mp4"] = (MediaKind.Video, ".mp4"), ["video/webm"] = (MediaKind.Video, ".webm"), ["video/quicktime"] = (MediaKind.Video, ".mov")
    };

    public static string Normalize(string? contentType) => (contentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();

    public static MediaKind? Classify(string? contentType) => Types.TryGetValue(Normalize(contentType), out var t) ? t.Kind : null;

    public static long MaxBytes(MediaKind kind) => kind switch
    {
        MediaKind.Audio => 3L * 1024 * 1024,
        MediaKind.Video => 25L * 1024 * 1024,
        _ => 8L * 1024 * 1024
    };

    public static int MaxCount(MediaKind kind) => kind == MediaKind.Image ? 3 : 1;

    public static string Describe(MediaKind kind) => kind switch
    {
        MediaKind.Audio => "one voice note up to 3 MB",
        MediaKind.Video => "one video up to 25 MB",
        _ => "3 images up to 8 MB each"
    };

    public static string Extension(string contentType) => Types.TryGetValue(Normalize(contentType), out var t) ? t.Extension : ".bin";

    public static async Task<bool> HasValidSignatureAsync(Stream stream, string contentType, CancellationToken ct)
    {
        var header = new byte[12];
        var read = await stream.ReadAsync(header.AsMemory(0, header.Length), ct);
        bool Starts(ReadOnlySpan<byte> sig, int offset = 0) => read >= offset + sig.Length && header.AsSpan(offset, sig.Length).SequenceEqual(sig);
        return Normalize(contentType) switch
        {
            "image/jpeg" => Starts([0xff, 0xd8, 0xff]),
            "image/png" => Starts([137, 80, 78, 71, 13, 10, 26, 10]),
            "image/webp" => Starts("RIFF"u8) && Starts("WEBP"u8, 8),
            "audio/webm" or "video/webm" => Starts([0x1a, 0x45, 0xdf, 0xa3]),
            "audio/ogg" => Starts("OggS"u8),
            "audio/mp4" or "video/mp4" or "video/quicktime" => Starts("ftyp"u8, 4),
            "audio/mpeg" => Starts("ID3"u8) || (read >= 2 && header[0] == 0xff && (header[1] & 0xe0) == 0xe0),
            _ => false
        };
    }
}

public static class AttachmentAccess
{
    public static bool CanStaffDownload(ComplaintAttachment a, Guid tenantId, ComplaintViewer viewer) =>
        a.TenantId == tenantId && ComplaintRules.IsVisible(a.Complaint, viewer) &&
        (a.Comment is null || !a.Comment.IsInternal || a.Complaint.CreatedByMembershipId != viewer.MembershipId);

    public static bool CanResidentDownload(ComplaintAttachment a, Guid tenantId, Guid residentMembershipId) =>
        a.TenantId == tenantId && a.Complaint.CreatedByMembershipId == residentMembershipId && (a.Comment is null || !a.Comment.IsInternal);
}

public sealed record AttachmentResult(ComplaintAttachment? Attachment, string? Error);

public static class AttachmentStore
{
    public static async Task<AttachmentResult> SaveAsync(IFormFile file, Complaint complaint, Guid? commentId, Guid uploaderId, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var kind = MediaPolicy.Classify(file.ContentType);
        if (kind is null) return new(null, "Supported files: JPG, PNG or WebP photos, a voice note (WebM, OGG, M4A, MP3) or a video (MP4, WebM, MOV).");
        if (commentId.HasValue && kind != MediaKind.Image) return new(null, "Replies can include photos only.");
        if (file.Length == 0 || file.Length > MediaPolicy.MaxBytes(kind.Value)) return new(null, $"File is empty or too large. Allowed: {MediaPolicy.Describe(kind.Value)}.");
        if (commentId is null)
        {
            if (!CanAddEvidence(complaint, DateTimeOffset.UtcNow)) return new(null, "Evidence can only be added before the complaint is approved.");
            await EvidenceLock.WaitAsync(ct);
        }
        try
        {
            return await SaveCheckedAsync(file, kind.Value, complaint, commentId, uploaderId, db, storage, ct);
        }
        finally
        {
            if (commentId is null) EvidenceLock.Release();
        }
    }

    /// <summary>Uploads that start right after submitting can still finish if the office approves within a few minutes.</summary>
    public static readonly TimeSpan EvidenceGrace = TimeSpan.FromMinutes(15);

    // One evidence upload at a time, so parallel uploads can't both pass the per-type limit check.
    private static readonly SemaphoreSlim EvidenceLock = new(1, 1);

    public static bool CanAddEvidence(Complaint c, DateTimeOffset now) =>
        c.Status is ComplaintStatus.Submitted or ComplaintStatus.Acknowledged ||
        (c.CreatedAt >= now - EvidenceGrace && c.Status is not (ComplaintStatus.Rejected or ComplaintStatus.Cancelled or ComplaintStatus.Closed));

    private static async Task<AttachmentResult> SaveCheckedAsync(IFormFile file, MediaKind kind, Complaint complaint, Guid? commentId, Guid uploaderId, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        if (commentId is null)
        {
            var existing = await db.ComplaintAttachments.Where(x => x.ComplaintId == complaint.Id && x.CommentId == null).Select(x => x.ContentType).ToListAsync(ct);
            if (existing.Count(x => MediaPolicy.Classify(x) == kind) >= MediaPolicy.MaxCount(kind))
                return new(null, $"This complaint already has the maximum evidence of this type ({MediaPolicy.Describe(kind)}).");
        }
        await using var stream = file.OpenReadStream();
        if (!await MediaPolicy.HasValidSignatureAsync(stream, file.ContentType, ct)) return new(null, "The uploaded file content does not match its type.");
        stream.Position = 0;
        var contentType = MediaPolicy.Normalize(file.ContentType);
        var storedName = $"{Guid.NewGuid():N}{MediaPolicy.Extension(contentType)}";
        await storage.SaveAsync(StorageKeys.Complaint(complaint.TenantId, complaint.Id, storedName), stream, contentType, ct);
        var attachment = new ComplaintAttachment
        {
            TenantId = complaint.TenantId, ComplaintId = complaint.Id, CommentId = commentId, UploaderMembershipId = uploaderId,
            FileName = Path.GetFileName(file.FileName), StoredName = storedName, ContentType = contentType, Size = file.Length
        };
        db.ComplaintAttachments.Add(attachment);
        complaint.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return new(attachment, null);
    }
}
