using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Complaints;

public enum MediaKind { Image, Audio, Video }

public static class MediaPolicy
{
    private static readonly string[] ImageTypes = ["image/jpeg", "image/png", "image/webp"];

    public static MediaKind? Classify(string? contentType)
    {
        var type = (contentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
        return ImageTypes.Contains(type) ? MediaKind.Image : null;
    }

    public static long MaxBytes(MediaKind kind) => 8L * 1024 * 1024;

    public static int MaxCount(MediaKind kind) => 3;

    public static async Task<bool> HasValidSignatureAsync(Stream stream, string contentType, CancellationToken ct)
    {
        var header = new byte[12];
        var read = await stream.ReadAsync(header.AsMemory(0, header.Length), ct);
        var type = contentType.Split(';')[0].Trim().ToLowerInvariant();
        if (type == "image/jpeg") return read >= 3 && header[0] == 0xff && header[1] == 0xd8 && header[2] == 0xff;
        if (type == "image/png") return read >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        if (type == "image/webp") return read >= 12 && header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && header.AsSpan(8, 4).SequenceEqual("WEBP"u8);
        return false;
    }

    public static string Extension(string contentType) => contentType.Split(';')[0].Trim().ToLowerInvariant() switch
    {
        "image/png" => ".png", "image/webp" => ".webp", _ => ".jpg"
    };
}

public sealed record AttachmentResult(ComplaintAttachment? Attachment, string? Error);

public static class AttachmentStore
{
    public static async Task<AttachmentResult> SaveAsync(IFormFile file, Complaint complaint, Guid? commentId, Guid uploaderId, AppDbContext db, IFileStorage storage, CancellationToken ct)
    {
        var kind = MediaPolicy.Classify(file.ContentType);
        if (kind is null) return new(null, "Only JPG, PNG and WebP images are supported.");
        if (file.Length == 0 || file.Length > MediaPolicy.MaxBytes(kind.Value)) return new(null, "Images must be between 1 byte and 8 MB.");
        await using var stream = file.OpenReadStream();
        if (!await MediaPolicy.HasValidSignatureAsync(stream, file.ContentType, ct)) return new(null, "The uploaded file content does not match its type.");
        stream.Position = 0;
        var contentType = file.ContentType.Split(';')[0].Trim().ToLowerInvariant();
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
