using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Complaints;

public sealed record SupervisorReportRow(
    Guid MembershipId, string Name, string[] Blocks, int Assigned, int Open, int InProgress, int Completed, int Closed, int Reopened, int Overdue,
    double? AvgHoursToStart, double? AvgHoursToComplete, double? AvgHoursToClose, double CompletionRate, double? AvgRating);

public static class SupervisorReport
{
    /// <summary>Approvers and managers who see every complaint get every row; anyone else only their own.</summary>
    public static IReadOnlyList<SupervisorReportRow> ForViewer(IReadOnlyList<SupervisorReportRow> rows, ComplaintViewer viewer) =>
        viewer.CanApprove || viewer.CanViewAll ? rows : rows.Where(x => x.MembershipId == viewer.MembershipId).ToList();

    private static readonly ComplaintStatus[] Finished = [ComplaintStatus.Resolved, ComplaintStatus.Closed, ComplaintStatus.Rejected, ComplaintStatus.Cancelled];

    /// <summary>Per-assignee performance for complaints created in [from, to). Durations are measured from the first Assigned event.</summary>
    public static async Task<IReadOnlyList<SupervisorReportRow>> BuildAsync(AppDbContext db, Guid tenantId, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken ct)
    {
        var complaints = (await db.Complaints.AsNoTracking().Where(x => x.TenantId == tenantId && x.AssignedToMembershipId != null).ToListAsync(ct))
            .Where(x => x.CreatedAt >= from && x.CreatedAt < to).ToList();
        var ids = complaints.Select(x => x.Id).ToList();
        var events = (await db.ComplaintStatusEvents.AsNoTracking().Where(x => ids.Contains(x.ComplaintId)).ToListAsync(ct))
            .GroupBy(x => x.ComplaintId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.CreatedAt).ToList());
        var ratings = await db.ComplaintFeedback.AsNoTracking().Where(x => ids.Contains(x.ComplaintId)).ToDictionaryAsync(x => x.ComplaintId, x => x.Rating, ct);
        var assignees = complaints.Select(x => x.AssignedToMembershipId!.Value).Distinct().ToList();
        var names = (await db.TenantMemberships.AsNoTracking().Where(x => assignees.Contains(x.Id)).Select(x => new { x.Id, x.User.DisplayName }).ToListAsync(ct)).ToDictionary(x => x.Id, x => x.DisplayName);
        var blocks = (await db.Blocks.AsNoTracking().Where(x => x.TenantId == tenantId && x.SupervisorMembershipId != null)
                .Select(x => new { x.SupervisorMembershipId, x.Name }).ToListAsync(ct))
            .GroupBy(x => x.SupervisorMembershipId!.Value).ToDictionary(g => g.Key, g => g.Select(x => x.Name).OrderBy(x => x).ToArray());

        double? Hours(Complaint c, ComplaintStatus to)
        {
            if (!events.TryGetValue(c.Id, out var list)) return null;
            var assigned = list.FirstOrDefault(x => x.ToStatus == ComplaintStatus.Assigned);
            var reached = list.FirstOrDefault(x => x.ToStatus == to);
            return assigned is null || reached is null ? null : (reached.CreatedAt - assigned.CreatedAt).TotalHours;
        }
        static double? Avg(IEnumerable<double?> values)
        {
            var list = values.Where(x => x.HasValue).Select(x => x!.Value).ToList();
            return list.Count == 0 ? null : Math.Round(list.Average(), 1);
        }
        bool Reached(Complaint c, ComplaintStatus s) => events.TryGetValue(c.Id, out var list) && list.Any(x => x.ToStatus == s);

        return complaints.GroupBy(x => x.AssignedToMembershipId!.Value).Select(g =>
        {
            var rows = g.ToList();
            var completed = rows.Count(c => c.Status is ComplaintStatus.Resolved or ComplaintStatus.Closed || Reached(c, ComplaintStatus.Resolved));
            var rated = rows.Where(c => ratings.ContainsKey(c.Id)).Select(c => (double?)ratings[c.Id]);
            return new SupervisorReportRow(
                g.Key, names.GetValueOrDefault(g.Key, "Unknown"), blocks.GetValueOrDefault(g.Key, []),
                rows.Count, rows.Count(c => !Finished.Contains(c.Status)), rows.Count(c => c.Status == ComplaintStatus.InProgress),
                completed, rows.Count(c => c.Status == ComplaintStatus.Closed), rows.Count(c => Reached(c, ComplaintStatus.Reopened)),
                rows.Count(c => ComplaintRules.IsOverdue(c, now)),
                Avg(rows.Select(c => Hours(c, ComplaintStatus.InProgress))), Avg(rows.Select(c => Hours(c, ComplaintStatus.Resolved))),
                Avg(rows.Select(c => Hours(c, ComplaintStatus.Closed))),
                rows.Count == 0 ? 0 : Math.Round((double)completed / rows.Count, 3), Avg(rated));
        }).OrderBy(x => x.Name).ToList();
    }
}
