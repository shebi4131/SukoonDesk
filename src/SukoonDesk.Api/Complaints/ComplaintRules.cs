using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;
using SukoonDesk.Api.Security;

namespace SukoonDesk.Api.Complaints;

/// <summary>Who is looking at a complaint. A resident viewer has no staff permissions.</summary>
public sealed record ComplaintViewer(Guid MembershipId, bool CanApprove, bool CanViewAll, bool CanUpdateStatus)
{
    public static ComplaintViewer Resident(Guid membershipId) => new(membershipId, false, false, false);
}

public static class ComplaintViewerFactory
{
    public static async Task<ComplaintViewer> ForStaffAsync(AppDbContext db, Guid membershipId, CancellationToken ct = default)
    {
        var keys = await db.MembershipRoles.Where(x => x.MembershipId == membershipId && x.Role.IsActive)
            .SelectMany(x => x.Role.Permissions.Select(p => p.Permission.Key)).Distinct().ToListAsync(ct);
        return new ComplaintViewer(membershipId,
            keys.Contains(Permissions.ComplaintsApprove),
            keys.Contains(Permissions.ComplaintsViewAll),
            keys.Contains(Permissions.ComplaintsUpdateStatus));
    }
}

public static class ComplaintRules
{
    /// <summary>Statuses only the resident and approvers may see.</summary>
    public static readonly ComplaintStatus[] ModerationStatuses = [ComplaintStatus.Submitted, ComplaintStatus.Acknowledged, ComplaintStatus.Rejected];

    private static readonly ComplaintStatus[] NotOverdue =
        [ComplaintStatus.Submitted, ComplaintStatus.Resolved, ComplaintStatus.Closed, ComplaintStatus.Rejected, ComplaintStatus.Cancelled];

    private static readonly Dictionary<ComplaintStatus, ComplaintStatus[]> WorkTransitions = new()
    {
        [ComplaintStatus.Assigned] = [ComplaintStatus.InProgress, ComplaintStatus.WaitingOnResident, ComplaintStatus.Resolved],
        [ComplaintStatus.InProgress] = [ComplaintStatus.WaitingOnResident, ComplaintStatus.Resolved],
        [ComplaintStatus.WaitingOnResident] = [ComplaintStatus.InProgress, ComplaintStatus.Resolved],
        [ComplaintStatus.Reopened] = [ComplaintStatus.Assigned, ComplaintStatus.InProgress, ComplaintStatus.Resolved]
    };

    /// <summary>Complaints an administrator has approved. Everything else lives only in the approval queue.</summary>
    public static IQueryable<Complaint> ApprovedOnly(IQueryable<Complaint> q)
    {
        var hidden = ModerationStatuses;
        return q.Where(c => !hidden.Contains(c.Status));
    }

    public static bool IsVisible(Complaint c, ComplaintViewer v) =>
        c.CreatedByMembershipId == v.MembershipId || v.CanApprove ||
        (!ModerationStatuses.Contains(c.Status) && (v.CanViewAll || c.AssignedToMembershipId == v.MembershipId));

    public static IQueryable<Complaint> VisibleTo(IQueryable<Complaint> q, ComplaintViewer v)
    {
        if (v.CanApprove) return q;
        var id = v.MembershipId;
        var hidden = ModerationStatuses;
        return v.CanViewAll
            ? q.Where(c => c.CreatedByMembershipId == id || !hidden.Contains(c.Status))
            : q.Where(c => c.CreatedByMembershipId == id || (!hidden.Contains(c.Status) && c.AssignedToMembershipId == id));
    }

    public static bool CanTransition(Complaint c, ComplaintStatus to, ComplaintViewer v)
    {
        var isOwner = c.CreatedByMembershipId == v.MembershipId;
        var isWorker = c.AssignedToMembershipId == v.MembershipId || (v.CanUpdateStatus && IsVisible(c, v) && !isOwner);
        return c.Status switch
        {
            ComplaintStatus.Submitted or ComplaintStatus.Acknowledged =>
                v.CanApprove && to is ComplaintStatus.Approved or ComplaintStatus.Rejected,
            ComplaintStatus.Approved => false, // assignment happens through approve/assign, which set an assignee
            ComplaintStatus.Resolved => isOwner && to is ComplaintStatus.Closed or ComplaintStatus.Reopened,
            ComplaintStatus.Closed => v.CanApprove && to == ComplaintStatus.Reopened,
            _ => isWorker && WorkTransitions.TryGetValue(c.Status, out var allowed) && allowed.Contains(to)
        };
    }

    public static ComplaintStatus[] AllowedTransitions(Complaint c, ComplaintViewer v) =>
        Enum.GetValues<ComplaintStatus>().Where(to => to != c.Status && CanTransition(c, to, v)).ToArray();

    public static bool IsOverdue(Complaint c, DateTimeOffset now) => !NotOverdue.Contains(c.Status) && c.DueAt < now;

    public static string Label(ComplaintStatus s) => s switch
    {
        ComplaintStatus.Submitted => "Submitted – awaiting approval",
        ComplaintStatus.Approved => "Approved",
        ComplaintStatus.Assigned => "Assigned",
        ComplaintStatus.InProgress => "In progress",
        ComplaintStatus.WaitingOnResident => "Waiting on resident",
        ComplaintStatus.Resolved => "Completed",
        ComplaintStatus.Closed => "Closed",
        ComplaintStatus.Reopened => "Reopened",
        ComplaintStatus.Rejected => "Declined",
        ComplaintStatus.Acknowledged => "Acknowledged",
        ComplaintStatus.Cancelled => "Cancelled",
        _ => s.ToString()
    };
}
