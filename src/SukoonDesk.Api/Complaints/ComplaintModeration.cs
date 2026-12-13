using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Endpoints;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Complaints;

public enum DeclineReason { PolicyViolation, AbusiveLanguage, Duplicate, NotSocietyMatter, InsufficientDetail, Other }

public sealed record IntakeResult(Complaint? Complaint, string? Error);

public static class BlockRouter
{
    public static async Task<Guid?> ResolveSupervisorAsync(AppDbContext db, Complaint c, CancellationToken ct) =>
        c.BlockId is not { } blockId ? null :
        await db.Blocks.Where(x => x.Id == blockId && x.TenantId == c.TenantId && x.IsActive && x.SupervisorMembership != null &&
                x.SupervisorMembership.Status == MembershipStatus.Active)
            .Select(x => x.SupervisorMembershipId).SingleOrDefaultAsync(ct);
}

/// <summary>Complaint intake and admin moderation: submit, approve, decline (optionally suspend).</summary>
public sealed class ComplaintModeration(AppDbContext db, ComplaintNotifier notifier)
{
    public static readonly TimeSpan SuspensionLength = TimeSpan.FromDays(7);

    public async Task<IntakeResult> SubmitAsync(PublicMember member, PublicComplaintRequest request, CancellationToken ct)
    {
        if (member.Membership?.Status == MembershipStatus.Suspended)
            return new(null, PublicEndpoints.SuspendedMessage(member) ?? "Your account is suspended.");
        if (!request.PolicyAccepted) return new(null, "Please read and accept the complaint policy.");
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Description))
            return new(null, "Title and description are required.");
        if (member.BlockId is null) return new(null, "Choose your block in your profile before submitting a complaint.");
        var category = await db.ComplaintCategories.SingleOrDefaultAsync(x => x.Id == request.CategoryId && x.TenantId == member.TenantId && x.IsActive, ct);
        if (category is null) return new(null, "Select a valid category.");
        var now = DateTimeOffset.UtcNow;
        var complaint = new Complaint
        {
            TenantId = member.TenantId, Number = await UniqueNumberAsync(member.TenantId, ct), Title = request.Title.Trim(),
            Description = request.Description.Trim(), Location = string.IsNullOrWhiteSpace(request.Location) ? Address(member) : request.Location.Trim(),
            CategoryId = category.Id, Priority = request.Priority ?? category.DefaultPriority, CreatedByMembershipId = member.MembershipId,
            BlockId = member.BlockId, Status = ComplaintStatus.Submitted, PolicyAcceptedAt = now, DueAt = now.AddHours(category.DefaultSlaHours)
        };
        db.Complaints.Add(complaint);
        AddEvent(complaint, null, member.MembershipId, "Complaint submitted — waiting for approval");
        await notifier.SubmittedAsync(complaint, ct);
        await db.SaveChangesAsync(ct);
        return new(complaint, null);
    }

    public async Task<IntakeResult> CreateByStaffAsync(Guid tenantId, Guid staffId, CreateComplaintRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Description))
            return new(null, "Title and description are required.");
        var category = await db.ComplaintCategories.SingleOrDefaultAsync(x => x.Id == request.CategoryId && x.TenantId == tenantId && x.IsActive, ct);
        if (category is null) return new(null, "Select a valid category.");
        if (!await db.Blocks.AnyAsync(x => x.Id == request.BlockId && x.TenantId == tenantId && x.IsActive, ct)) return new(null, "Select a valid block.");
        var now = DateTimeOffset.UtcNow;
        var complaint = new Complaint
        {
            TenantId = tenantId, Number = await UniqueNumberAsync(tenantId, ct), Title = request.Title.Trim(), Description = request.Description.Trim(),
            Location = request.Location?.Trim() ?? string.Empty, CategoryId = category.Id, Priority = request.Priority ?? category.DefaultPriority,
            CreatedByMembershipId = staffId, BlockId = request.BlockId, Status = ComplaintStatus.Submitted, DueAt = now.AddHours(category.DefaultSlaHours)
        };
        db.Complaints.Add(complaint);
        AddEvent(complaint, null, staffId, "Complaint logged by staff");
        await ApproveCoreAsync(complaint, staffId, category, null, "Approved automatically (logged by staff)", ct);
        await db.SaveChangesAsync(ct);
        return new(complaint, null);
    }

    /// <returns>An error message, or null on success.</returns>
    public async Task<string?> ApproveAsync(Complaint c, Guid adminId, Guid? categoryId, ComplaintPriority? priority, CancellationToken ct)
    {
        if (c.Status is not (ComplaintStatus.Submitted or ComplaintStatus.Acknowledged)) return "Only complaints waiting for approval can be approved.";
        var category = await db.ComplaintCategories.SingleOrDefaultAsync(x => x.Id == (categoryId ?? c.CategoryId) && x.TenantId == c.TenantId, ct);
        if (category is null) return "Select a valid category.";
        await ApproveCoreAsync(c, adminId, category, priority, "Approved by administration", ct);
        await db.SaveChangesAsync(ct);
        return null;
    }

    private async Task ApproveCoreAsync(Complaint c, Guid actorId, ComplaintCategory category, ComplaintPriority? priority, string note, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var previous = c.Status;
        c.CategoryId = category.Id;
        if (priority.HasValue) c.Priority = priority.Value;
        c.ApprovedAt = now;
        c.ApprovedByMembershipId = actorId;
        c.DueAt = now.AddHours(category.DefaultSlaHours);
        c.AssignedToMembershipId = await BlockRouter.ResolveSupervisorAsync(db, c, ct);
        c.Status = c.AssignedToMembershipId.HasValue ? ComplaintStatus.Assigned : ComplaintStatus.Approved;
        c.UpdatedAt = now;
        AddEvent(c, previous, actorId, c.AssignedToMembershipId.HasValue ? $"{note}; assigned to the block supervisor" : $"{note}; block has no supervisor");
        await db.SaveChangesAsync(ct);
        await notifier.ApprovedAsync(c, ct);
    }

    public async Task<string?> DeclineAsync(Complaint c, Guid adminId, DeclineReason reason, string? note, bool suspend, CancellationToken ct)
    {
        if (c.Status is not (ComplaintStatus.Submitted or ComplaintStatus.Acknowledged)) return "Only complaints waiting for approval can be declined.";
        var now = DateTimeOffset.UtcNow;
        var text = ReasonText(reason) + (string.IsNullOrWhiteSpace(note) ? "" : $" — {note.Trim()}");
        var previous = c.Status;
        c.Status = ComplaintStatus.Rejected;
        c.DeclineReason = text;
        c.UpdatedAt = now;
        AddEvent(c, previous, adminId, suspend ? $"Declined: {text}. Account suspended for 7 days." : $"Declined: {text}");
        DateTimeOffset? until = null;
        if (suspend)
        {
            var member = await db.TenantMemberships.SingleAsync(x => x.Id == c.CreatedByMembershipId, ct);
            until = now.Add(SuspensionLength);
            member.Status = MembershipStatus.Suspended;
            member.SuspendedUntil = until;
            member.SuspensionReason = $"Complaint {c.Number} declined: {text}";
        }
        await notifier.DeclinedAsync(c, text, until, ct);
        await db.SaveChangesAsync(ct);
        return null;
    }

    public static string ReasonText(DeclineReason reason) => reason switch
    {
        DeclineReason.PolicyViolation => "Breaks the complaint policy",
        DeclineReason.AbusiveLanguage => "Abusive or offensive content",
        DeclineReason.Duplicate => "Duplicate of an existing complaint",
        DeclineReason.NotSocietyMatter => "Not a society matter",
        DeclineReason.InsufficientDetail => "Not enough detail",
        _ => "Other"
    };

    private void AddEvent(Complaint c, ComplaintStatus? from, Guid actorId, string note) =>
        db.ComplaintStatusEvents.Add(new ComplaintStatusEvent { TenantId = c.TenantId, Complaint = c, FromStatus = from, ToStatus = c.Status, ChangedByMembershipId = actorId, Note = note });

    private async Task<string> UniqueNumberAsync(Guid tenantId, CancellationToken ct)
    {
        string number;
        do number = $"CMP-{DateTimeOffset.UtcNow.Year}-{Random.Shared.Next(100000, 999999)}";
        while (await db.Complaints.AnyAsync(x => x.TenantId == tenantId && x.Number == number, ct));
        return number;
    }

    private static string Address(PublicMember x) =>
        $"Plot {x.PlotNo}, Street {x.StreetNo}{(string.IsNullOrWhiteSpace(x.Block) ? "" : $", Block {x.Block}")}{(x.Project is null ? "" : $", {x.Project.Name}")}";
}
