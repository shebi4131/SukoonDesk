using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;

namespace SukoonDesk.Api.Tests;

public class ApprovalVisibilityTests
{
    [Fact]
    public async Task Only_approved_complaints_count_outside_the_approval_queue()
    {
        using var t = await TestDb.CreateAsync();
        foreach (var status in new[] { ComplaintStatus.Submitted, ComplaintStatus.Acknowledged, ComplaintStatus.Rejected, ComplaintStatus.Assigned, ComplaintStatus.Closed })
            t.Db.Complaints.Add(t.NewComplaint(status, assignedTo: status is ComplaintStatus.Assigned or ComplaintStatus.Closed ? t.Seed.SupervisorId : null));
        await t.Db.SaveChangesAsync();

        var shown = await ComplaintRules.ApprovedOnly(t.Db.Complaints).Select(x => x.Status).OrderBy(x => x).ToListAsync();

        Assert.Equal([ComplaintStatus.Assigned, ComplaintStatus.Closed], shown);
    }
}
