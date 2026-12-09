using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;
using SukoonDesk.Api.Security;

namespace SukoonDesk.Api.Complaints;

/// <summary>
/// Sends complaint notifications only to people allowed to see the complaint at that moment (spec §7).
/// </summary>
public sealed class ComplaintNotifier(AppDbContext db, NotificationDispatcher dispatcher)
{
    private static readonly TimeZoneInfo Karachi = FindKarachi();

    public static string Local(DateTimeOffset value) =>
        TimeZoneInfo.ConvertTime(value, Karachi).ToString("dd MMM yyyy, h:mm tt");

    private static string Link(Complaint c) => $"/app/complaints/{c.Id}";
    private static string ResidentLink(Complaint c) => $"/public?complaint={Uri.EscapeDataString(c.Number)}";

    public async Task<List<Guid>> AdminIdsAsync(Guid tenantId, CancellationToken ct) =>
        await db.MembershipRoles.Where(x => x.Membership.TenantId == tenantId && x.Membership.Status == MembershipStatus.Active && x.Role.IsActive &&
                x.Role.Permissions.Any(p => p.Permission.Key == Permissions.ComplaintsApprove))
            .Select(x => x.MembershipId).Distinct().ToListAsync(ct);

    private async Task ToAdminsAsync(Complaint c, string title, string message, string type, bool email, CancellationToken ct)
    {
        foreach (var id in await AdminIdsAsync(c.TenantId, ct))
            await dispatcher.NotifyAsync(c.TenantId, id, title, message, type, Link(c), email, false, ct);
    }

    private Task ToResidentAsync(Complaint c, string title, string message, string type, bool email, CancellationToken ct) =>
        dispatcher.NotifyAsync(c.TenantId, c.CreatedByMembershipId, title, message, type, ResidentLink(c), email, true, ct);

    private Task ToSupervisorAsync(Complaint c, string title, string message, string type, bool email, CancellationToken ct) =>
        c.AssignedToMembershipId is { } id ? dispatcher.NotifyAsync(c.TenantId, id, title, message, type, Link(c), email, false, ct) : Task.CompletedTask;

    public async Task SubmittedAsync(Complaint c, CancellationToken ct)
    {
        await ToResidentAsync(c, "Complaint received",
            $"{c.Number}: \"{c.Title}\" was received and is waiting for approval by the society administration.", "success", true, ct);
        await ToAdminsAsync(c, "New complaint awaiting approval", $"{c.Number}: {c.Title}", "approval", false, ct);
    }

    public async Task ApprovedAsync(Complaint c, CancellationToken ct)
    {
        var detail = await db.Complaints.AsNoTracking().Where(x => x.Id == c.Id).Select(x => new
        {
            Category = x.Category.Name,
            Block = x.Block == null ? null : x.Block.Name,
            Phase = x.Block == null ? null : x.Block.Project.Name,
            Supervisor = x.AssignedToMembership == null ? null : x.AssignedToMembership.User.DisplayName,
            SupervisorPhone = x.AssignedToMembership == null ? null : x.AssignedToMembership.User.PhoneNumber
        }).SingleAsync(ct);
        var lines = new List<string>
        {
            $"Your complaint {c.Number} \"{c.Title}\" has been approved.",
            $"Category: {detail.Category}",
            $"Location: {(detail.Block is null ? "Not set" : $"{detail.Block}, {detail.Phase}")}",
            $"Assigned supervisor: {(detail.Supervisor is null ? "Being arranged by the administration" : detail.Supervisor + (string.IsNullOrWhiteSpace(detail.SupervisorPhone) ? "" : $" ({detail.SupervisorPhone})"))}",
            $"Approved: {Local(c.ApprovedAt ?? DateTimeOffset.UtcNow)}",
            $"Status: {ComplaintRules.Label(c.Status)}",
            $"Target date: {Local(c.DueAt)}"
        };
        // Staff-logged complaints have no resident account to tell.
        if (await db.PublicMembers.AnyAsync(x => x.MembershipId == c.CreatedByMembershipId, ct))
            await ToResidentAsync(c, "Complaint approved", string.Join('\n', lines), "success", true, ct);
        if (c.AssignedToMembershipId.HasValue)
            await ToSupervisorAsync(c, "New complaint assigned", $"{c.Number}: {c.Title}\n{lines[2]}\nTarget date: {Local(c.DueAt)}", "assignment", true, ct);
        else
            await ToAdminsAsync(c, $"No supervisor for {detail.Block ?? "this block"}",
                $"{c.Number} was approved but its block has no supervisor. Assign it manually or set a block supervisor.", "warning", false, ct);
    }

    public Task DeclinedAsync(Complaint c, string reason, DateTimeOffset? suspendedUntil, CancellationToken ct)
    {
        var message = $"{c.Number} \"{c.Title}\" was declined. Reason: {reason}.";
        if (suspendedUntil.HasValue)
            message += $"\nYour account is suspended until {Local(suspendedUntil.Value)} for breaking the complaint policy. You can still view your complaints.";
        return ToResidentAsync(c, "Complaint declined", message, "warning", true, ct);
    }

    public Task StatusChangedAsync(Complaint c, CancellationToken ct) =>
        ToResidentAsync(c, "Complaint update", $"{c.Number} is now {ComplaintRules.Label(c.Status)}.", "status", true, ct);

    public async Task CompletedAsync(Complaint c, DateTimeOffset autoCloseAt, CancellationToken ct)
    {
        await ToResidentAsync(c, "Work completed — please confirm",
            $"{c.Number} was marked completed. Please confirm the issue is resolved, or tell us it is not. It will close automatically on {Local(autoCloseAt)}.", "success", true, ct);
        await ToAdminsAsync(c, "Complaint completed", $"{c.Number}: {c.Title}", "status", false, ct);
    }

    public async Task ReopenedAsync(Complaint c, string reason, CancellationToken ct)
    {
        var message = $"{c.Number}: the resident says the issue is not resolved. {reason}".Trim();
        await ToSupervisorAsync(c, "Complaint reopened", message, "warning", true, ct);
        await ToAdminsAsync(c, "Complaint reopened", message, "warning", false, ct);
    }

    public async Task ClosedAsync(Complaint c, bool automatic, CancellationToken ct)
    {
        var how = automatic ? "closed automatically after the confirmation period" : "confirmed resolved by the resident";
        await ToResidentAsync(c, "Complaint closed", $"{c.Number} was {how}. Thank you.", "success", true, ct);
        await ToSupervisorAsync(c, "Complaint closed", $"{c.Number} was {how}.", "success", false, ct);
        await ToAdminsAsync(c, "Complaint closed", $"{c.Number} was {how}.", "success", false, ct);
    }

    public Task StaffReplyAsync(Complaint c, CancellationToken ct) =>
        ToResidentAsync(c, "New reply on your complaint", $"A reply was added to {c.Number}.", "comment", false, ct);

    public Task ResidentReplyAsync(Complaint c, CancellationToken ct) =>
        ToSupervisorAsync(c, "Resident replied", $"{c.Number}: {c.Title}", "comment", false, ct);

    public Task SuspensionLiftedAsync(Guid tenantId, Guid membershipId, CancellationToken ct) =>
        dispatcher.NotifyAsync(tenantId, membershipId, "Account active again", "Your suspension has ended. You can submit complaints again.", "success", "/public", true, true, ct);

    private static TimeZoneInfo FindKarachi()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi"); }
        catch { return TimeZoneInfo.CreateCustomTimeZone("PKT", TimeSpan.FromHours(5), "Pakistan", "PKT"); }
    }
}
