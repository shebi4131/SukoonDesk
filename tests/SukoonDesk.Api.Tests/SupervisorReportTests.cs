using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;

namespace SukoonDesk.Api.Tests;

public class SupervisorReportTests
{
    [Fact]
    public async Task Report_counts_and_averages()
    {
        using var t = await TestDb.CreateAsync();
        var db = t.Db;
        var start = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        db.Blocks.Add(new Block { TenantId = t.Seed.TenantId, ProjectId = t.Seed.ProjectId, Name = "Block A", Code = "A", SupervisorMembershipId = t.Seed.SupervisorId });

        Complaint Add(Guid supervisor, ComplaintStatus status, DateTimeOffset due, params (ComplaintStatus To, double Hours)[] events)
        {
            var c = t.NewComplaint(status, assignedTo: supervisor);
            c.CreatedAt = start;
            c.DueAt = due;
            db.Complaints.Add(c);
            foreach (var (to, hours) in events)
                db.ComplaintStatusEvents.Add(new ComplaintStatusEvent
                {
                    TenantId = c.TenantId, Complaint = c, ToStatus = to, ChangedByMembershipId = supervisor, CreatedAt = start.AddHours(hours)
                });
            return c;
        }

        // Supervisor: one closed (start 2h, complete 30h, close 40h), one in progress and overdue.
        var closed = Add(t.Seed.SupervisorId, ComplaintStatus.Closed, start.AddDays(5),
            (ComplaintStatus.Assigned, 0), (ComplaintStatus.InProgress, 2), (ComplaintStatus.Resolved, 30), (ComplaintStatus.Closed, 40));
        Add(t.Seed.SupervisorId, ComplaintStatus.InProgress, start.AddHours(1), (ComplaintStatus.Assigned, 0), (ComplaintStatus.InProgress, 4));
        // Manager: one assigned only.
        Add(t.Seed.ManagerId, ComplaintStatus.Assigned, start.AddDays(10), (ComplaintStatus.Assigned, 0));
        db.ComplaintFeedback.Add(new ComplaintFeedback { TenantId = t.Seed.TenantId, Complaint = closed, MembershipId = t.Seed.ResidentId, Rating = 4 });
        await db.SaveChangesAsync();

        var rows = await SupervisorReport.BuildAsync(db, t.Seed.TenantId, start.AddDays(-1), start.AddDays(30), start.AddDays(2), default);

        var sup = rows.Single(x => x.MembershipId == t.Seed.SupervisorId);
        Assert.Equal("supervisor", sup.Name);
        Assert.Equal(["Block A"], sup.Blocks);
        Assert.Equal(2, sup.Assigned);
        Assert.Equal(1, sup.Open);
        Assert.Equal(1, sup.InProgress);
        Assert.Equal(1, sup.Completed);
        Assert.Equal(1, sup.Closed);
        Assert.Equal(0, sup.Reopened);
        Assert.Equal(1, sup.Overdue);
        Assert.Equal(3.0, sup.AvgHoursToStart);
        Assert.Equal(30.0, sup.AvgHoursToComplete);
        Assert.Equal(40.0, sup.AvgHoursToClose);
        Assert.Equal(0.5, sup.CompletionRate);
        Assert.Equal(4.0, sup.AvgRating);

        var mgr = rows.Single(x => x.MembershipId == t.Seed.ManagerId);
        Assert.Equal(1, mgr.Assigned);
        Assert.Null(mgr.AvgHoursToComplete);
        Assert.Equal(0, mgr.CompletionRate);
    }
}
