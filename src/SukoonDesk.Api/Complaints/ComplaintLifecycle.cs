using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Complaints;

/// <summary>Completion, resident confirmation, auto-close and suspension expiry.</summary>
public sealed class ComplaintLifecycle(AppDbContext db, ComplaintNotifier notifier, IFileStorage storage)
{
    public const int MinCompletionNoteLength = 10;
    public const int DefaultAutoCloseHours = 24;

    public ComplaintNotifier Notifier => notifier;

    /// <returns>An error message, or null on success.</returns>
    public async Task<string?> CompleteAsync(Complaint c, ComplaintViewer actor, string? note, IReadOnlyList<IFormFile> photos, CancellationToken ct)
    {
        if (!ComplaintRules.CanTransition(c, ComplaintStatus.Resolved, actor)) return "This complaint cannot be marked completed now.";
        var text = note?.Trim() ?? string.Empty;
        if (text.Length < MinCompletionNoteLength && photos.Count == 0)
            return $"Add a note of at least {MinCompletionNoteLength} characters or at least one photo as proof of the work.";
        if (photos.Count > MediaPolicy.MaxCount(MediaKind.Image)) return "Add up to 3 photos.";
        foreach (var photo in photos)
            if (MediaPolicy.Classify(photo.ContentType) != MediaKind.Image) return "Proof photos must be JPG, PNG or WebP images.";

        var comment = new ComplaintComment
        {
            TenantId = c.TenantId, ComplaintId = c.Id, AuthorMembershipId = actor.MembershipId,
            Body = text.Length > 0 ? $"Work completed: {text}" : "Work completed — see photos."
        };
        db.ComplaintComments.Add(comment);
        await db.SaveChangesAsync(ct);
        var stored = new List<ComplaintAttachment>();
        foreach (var photo in photos)
        {
            var saved = await AttachmentStore.SaveAsync(photo, c, comment.Id, actor.MembershipId, db, storage, ct);
            if (saved.Error is not null)
            {
                // Undo the photos already saved for this completion: their files, their rows and the comment.
                foreach (var a in stored)
                {
                    await storage.DeleteAsync(StorageKeys.Complaint(a.TenantId, a.ComplaintId, a.StoredName), ct);
                    db.ComplaintAttachments.Remove(a);
                }
                db.ComplaintComments.Remove(comment);
                await db.SaveChangesAsync(ct);
                return saved.Error;
            }
            stored.Add(saved.Attachment!);
        }

        var now = DateTimeOffset.UtcNow;
        Move(c, ComplaintStatus.Resolved, actor.MembershipId, "Marked completed", now);
        c.ResolvedAt = now;
        await db.SaveChangesAsync(ct);
        await notifier.CompletedAsync(c, now.AddHours(await AutoCloseHoursAsync(c.TenantId, ct)), ct);
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<string?> ConfirmAsync(Complaint c, Guid residentId, CancellationToken ct)
    {
        if (!ComplaintRules.CanTransition(c, ComplaintStatus.Closed, ComplaintViewer.Resident(residentId))) return "Only the resident can confirm a completed complaint.";
        var now = DateTimeOffset.UtcNow;
        Move(c, ComplaintStatus.Closed, residentId, "Resident confirmed the issue is resolved", now);
        c.ClosedAt = now;
        await notifier.ClosedAsync(c, automatic: false, ct);
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<string?> NotResolvedAsync(Complaint c, Guid residentId, string? reason, CancellationToken ct)
    {
        if (!ComplaintRules.CanTransition(c, ComplaintStatus.Reopened, ComplaintViewer.Resident(residentId))) return "Only the resident can reopen a completed complaint.";
        if (await db.TenantMemberships.AnyAsync(x => x.Id == residentId && x.Status == MembershipStatus.Suspended, ct))
            return "Your account is suspended, so you can't send this complaint back right now.";
        var now = DateTimeOffset.UtcNow;
        var text = reason?.Trim() ?? string.Empty;
        Move(c, ComplaintStatus.Reopened, residentId, string.IsNullOrEmpty(text) ? "Resident says the issue is not resolved" : $"Resident says the issue is not resolved: {text}", now);
        c.ResolvedAt = null;
        if (c.AssignedToMembershipId.HasValue)
            Move(c, ComplaintStatus.Assigned, residentId, "Returned to the same supervisor", now.AddMilliseconds(1));
        await notifier.ReopenedAsync(c, text, ct);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Closes every Completed complaint whose confirmation window has passed. Safe to run repeatedly.</summary>
    public static async Task<int> AutoCloseDueAsync(AppDbContext db, ComplaintLifecycle lifecycle, DateTimeOffset now, CancellationToken ct)
    {
        var candidates = await db.Complaints.Where(x => x.Status == ComplaintStatus.Resolved && x.ResolvedAt != null).ToListAsync(ct);
        var closed = 0;
        foreach (var c in candidates)
            if (await lifecycle.AutoCloseIfDueAsync(c, now, ct)) closed++;
        return closed;
    }

    public async Task<bool> AutoCloseIfDueAsync(Complaint c, DateTimeOffset now, CancellationToken ct)
    {
        if (c.Status != ComplaintStatus.Resolved || c.ResolvedAt is null) return false;
        if (c.ResolvedAt.Value.AddHours(await AutoCloseHoursAsync(c.TenantId, ct)) > now) return false;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Claim the close in the database first, so a page load and the background job can't both close it and email twice.
        var claimed = await db.Complaints.Where(x => x.Id == c.Id && x.Status == ComplaintStatus.Resolved)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, ComplaintStatus.Closed).SetProperty(x => x.ClosedAt, now), ct);
        if (claimed == 0) return false;
        var actor = c.AssignedToMembershipId ?? c.ApprovedByMembershipId ?? c.CreatedByMembershipId;
        Move(c, ComplaintStatus.Closed, actor, "Automatically closed 24 hours after completion", now);
        c.ClosedAt = now;
        await notifier.ClosedAsync(c, automatic: true, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public static async Task<int> LiftExpiredSuspensionsAsync(AppDbContext db, ComplaintLifecycle lifecycle, DateTimeOffset now, CancellationToken ct)
    {
        var expired = await db.TenantMemberships.Where(x => x.Status == MembershipStatus.Suspended && x.SuspendedUntil != null).ToListAsync(ct);
        expired = expired.Where(x => x.SuspendedUntil <= now).ToList();
        foreach (var m in expired)
        {
            m.Status = MembershipStatus.Active;
            m.SuspendedUntil = null;
            m.SuspensionReason = string.Empty;
            await lifecycle.Notifier.SuspensionLiftedAsync(m.TenantId, m.Id, ct);
        }
        await db.SaveChangesAsync(ct);
        return expired.Count;
    }

    /// <summary>When a Completed complaint will close on its own, or null when it is not Completed.</summary>
    public async Task<DateTimeOffset?> AutoCloseAtAsync(Complaint c, CancellationToken ct) =>
        c.Status == ComplaintStatus.Resolved && c.ResolvedAt is { } at ? at.AddHours(await AutoCloseHoursAsync(c.TenantId, ct)) : null;

    private async Task<int> AutoCloseHoursAsync(Guid tenantId, CancellationToken ct)
    {
        var value = await db.AppSettings.Where(x => x.TenantId == tenantId && x.Key == "complaints.autoCloseHours").Select(x => x.Value).FirstOrDefaultAsync(ct);
        return int.TryParse(value, out var hours) && hours > 0 ? hours : DefaultAutoCloseHours;
    }

    private void Move(Complaint c, ComplaintStatus to, Guid actorId, string note, DateTimeOffset at)
    {
        db.ComplaintStatusEvents.Add(new ComplaintStatusEvent
        {
            TenantId = c.TenantId, ComplaintId = c.Id, FromStatus = c.Status, ToStatus = to, ChangedByMembershipId = actorId, Note = note, CreatedAt = at
        });
        c.Status = to;
        c.UpdatedAt = at;
    }
}
