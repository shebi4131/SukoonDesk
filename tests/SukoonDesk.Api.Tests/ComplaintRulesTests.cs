using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;

namespace SukoonDesk.Api.Tests;

public class ComplaintRulesTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Sup = Guid.NewGuid();

    private static Complaint C(ComplaintStatus s, Guid? assigned = null) => new()
    {
        Number = "N", Title = "T", Description = "D", Status = s, CreatedByMembershipId = Owner, AssignedToMembershipId = assigned,
        DueAt = DateTimeOffset.UtcNow.AddHours(-1)
    };

    private static readonly ComplaintViewer Admin = new(Guid.NewGuid(), CanApprove: true, CanViewAll: true, CanUpdateStatus: true);
    private static readonly ComplaintViewer Supervisor = new(Sup, CanApprove: false, CanViewAll: true, CanUpdateStatus: true);
    private static readonly ComplaintViewer OtherSupervisorNoViewAll = new(Guid.NewGuid(), false, false, true);
    private static readonly ComplaintViewer Resident = new(Owner, false, false, false);

    [Fact]
    public async Task Staff_without_approve_cannot_see_submitted()
    {
        Assert.False(ComplaintRules.IsVisible(C(ComplaintStatus.Submitted), Supervisor));
        Assert.False(ComplaintRules.IsVisible(C(ComplaintStatus.Rejected), Supervisor));
        using var t = await TestDb.CreateAsync();
        t.Db.Complaints.AddRange(t.NewComplaint(ComplaintStatus.Submitted), t.NewComplaint(ComplaintStatus.Assigned, assignedTo: t.Seed.SupervisorId));
        await t.Db.SaveChangesAsync();
        var viewer = new ComplaintViewer(t.Seed.SupervisorId, false, true, true);
        var visible = await ComplaintRules.VisibleTo(t.Db.Complaints, viewer).Select(x => x.Status).ToListAsync();
        Assert.Equal([ComplaintStatus.Assigned], visible);
    }

    [Fact]
    public void Admin_sees_submitted() => Assert.True(ComplaintRules.IsVisible(C(ComplaintStatus.Submitted), Admin));

    [Fact]
    public void Owner_sees_own_declined() => Assert.True(ComplaintRules.IsVisible(C(ComplaintStatus.Rejected), Resident));

    [Fact]
    public void Staff_without_view_all_sees_only_assigned()
    {
        Assert.False(ComplaintRules.IsVisible(C(ComplaintStatus.Assigned, Sup), OtherSupervisorNoViewAll));
        Assert.True(ComplaintRules.IsVisible(C(ComplaintStatus.Assigned, Sup), Supervisor with { CanViewAll = false }));
    }

    [Fact]
    public void Supervisor_cannot_approve()
    {
        Assert.False(ComplaintRules.CanTransition(C(ComplaintStatus.Submitted), ComplaintStatus.Assigned, Supervisor));
        Assert.True(ComplaintRules.CanTransition(C(ComplaintStatus.Submitted), ComplaintStatus.Approved, Admin));
        Assert.True(ComplaintRules.CanTransition(C(ComplaintStatus.Submitted), ComplaintStatus.Rejected, Admin));
    }

    [Fact]
    public void Assigned_supervisor_moves_work_forward()
    {
        var c = C(ComplaintStatus.Assigned, Sup);
        Assert.True(ComplaintRules.CanTransition(c, ComplaintStatus.InProgress, Supervisor with { CanUpdateStatus = false }));
        Assert.False(ComplaintRules.CanTransition(c, ComplaintStatus.InProgress, Resident));
        Assert.False(ComplaintRules.CanTransition(c, ComplaintStatus.Closed, Supervisor));
    }

    [Fact]
    public void Only_owner_confirms_completed()
    {
        var c = C(ComplaintStatus.Resolved, Sup);
        Assert.True(ComplaintRules.CanTransition(c, ComplaintStatus.Closed, Resident));
        Assert.True(ComplaintRules.CanTransition(c, ComplaintStatus.Reopened, Resident));
        Assert.False(ComplaintRules.CanTransition(c, ComplaintStatus.Closed, Supervisor));
        Assert.False(ComplaintRules.CanTransition(c, ComplaintStatus.Closed, Admin));
    }

    [Fact]
    public void Closed_reopen_requires_approve()
    {
        var c = C(ComplaintStatus.Closed, Sup);
        Assert.False(ComplaintRules.CanTransition(c, ComplaintStatus.Reopened, Resident));
        Assert.False(ComplaintRules.CanTransition(c, ComplaintStatus.Reopened, Supervisor));
        Assert.True(ComplaintRules.CanTransition(c, ComplaintStatus.Reopened, Admin));
    }

    [Fact]
    public void Approved_counts_overdue_Resolved_does_not()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.True(ComplaintRules.IsOverdue(C(ComplaintStatus.Approved), now));
        Assert.True(ComplaintRules.IsOverdue(C(ComplaintStatus.InProgress), now));
        Assert.False(ComplaintRules.IsOverdue(C(ComplaintStatus.Resolved), now));
        Assert.False(ComplaintRules.IsOverdue(C(ComplaintStatus.Submitted), now));
        Assert.False(ComplaintRules.IsOverdue(C(ComplaintStatus.Rejected), now));
    }

    [Fact]
    public void Labels_follow_new_wording()
    {
        Assert.Equal("Submitted – awaiting approval", ComplaintRules.Label(ComplaintStatus.Submitted));
        Assert.Equal("Completed", ComplaintRules.Label(ComplaintStatus.Resolved));
        Assert.Equal("Declined", ComplaintRules.Label(ComplaintStatus.Rejected));
        Assert.Equal("In progress", ComplaintRules.Label(ComplaintStatus.InProgress));
    }

    [Fact]
    public async Task Allowed_transitions_follow_viewer_role()
    {
        using var t = await TestDb.CreateAsync();
        var supervisor = await ComplaintViewerFactory.ForStaffAsync(t.Db, t.Seed.SupervisorId);
        var admin = await ComplaintViewerFactory.ForStaffAsync(t.Db, t.Seed.AdminId);

        var submitted = t.NewComplaint(ComplaintStatus.Submitted);
        Assert.Empty(ComplaintRules.AllowedTransitions(submitted, supervisor));
        Assert.Contains(ComplaintStatus.Approved, ComplaintRules.AllowedTransitions(submitted, admin));
        Assert.Contains(ComplaintStatus.Rejected, ComplaintRules.AllowedTransitions(submitted, admin));

        var assigned = t.NewComplaint(ComplaintStatus.Assigned, assignedTo: t.Seed.SupervisorId);
        var work = ComplaintRules.AllowedTransitions(assigned, supervisor);
        Assert.Contains(ComplaintStatus.InProgress, work);
        Assert.Contains(ComplaintStatus.Resolved, work);
        Assert.DoesNotContain(ComplaintStatus.Closed, work);
    }

    [Fact]
    public async Task Status_route_cannot_assign_without_approval_or_assignee()
    {
        using var t = await TestDb.CreateAsync();
        var admin = await ComplaintViewerFactory.ForStaffAsync(t.Db, t.Seed.AdminId);
        var supervisor = await ComplaintViewerFactory.ForStaffAsync(t.Db, t.Seed.SupervisorId);
        Assert.False(ComplaintRules.CanTransition(t.NewComplaint(ComplaintStatus.Submitted), ComplaintStatus.Assigned, admin));
        Assert.False(ComplaintRules.CanTransition(t.NewComplaint(ComplaintStatus.Approved), ComplaintStatus.Assigned, supervisor));
        Assert.False(ComplaintRules.CanTransition(t.NewComplaint(ComplaintStatus.Approved), ComplaintStatus.Assigned, admin));
    }
}
