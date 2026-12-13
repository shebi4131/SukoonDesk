using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;
using SukoonDesk.Api.Security;

namespace SukoonDesk.Api.Endpoints;

public static class ComplaintEndpoints
{
    public static IEndpointRouteBuilder MapComplaintEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/complaints").RequireAuthorization().WithTags("Complaints");
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/", CreateAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.ComplaintsCreate));
        group.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.ComplaintsEdit));
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.ComplaintsDelete));
        group.MapPost("/{id:guid}/comments", AddCommentAsync);
        group.MapPut("/{id:guid}/comments/{commentId:guid}", UpdateCommentAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.CommentsEdit));
        group.MapDelete("/{id:guid}/comments/{commentId:guid}", DeleteCommentAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.CommentsDelete));
        group.MapPost("/{id:guid}/attachments", UploadAttachmentAsync).DisableAntiforgery();
        group.MapPost("/{id:guid}/comments/{commentId:guid}/attachments", UploadCommentAttachmentAsync).DisableAntiforgery();
        group.MapPost("/{id:guid}/status", ChangeStatusAsync);
        group.MapPost("/{id:guid}/complete", CompleteAsync).DisableAntiforgery();
        group.MapPost("/{id:guid}/approve", ApproveAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.ComplaintsApprove));
        group.MapPost("/{id:guid}/decline", DeclineAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.ComplaintsApprove));
        group.MapPost("/{id:guid}/assign", AssignAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.ComplaintsAssign));
        group.MapPost("/{id:guid}/feedback", SubmitFeedbackAsync);
        return app;
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal principal, AppDbContext db, string? status, Guid? categoryId, string? search, Guid? assigneeId, Guid? blockId,
        int page = 1, int pageSize = 20)
    {
        var (tenantId, membershipId) = Context(principal);
        var viewer = await ComplaintViewerFactory.ForStaffAsync(db, membershipId);
        var query = ComplaintRules.VisibleTo(db.Complaints.AsNoTracking().Where(x => x.TenantId == tenantId), viewer);
        // Unapproved complaints appear only when their status is asked for, as the approval queue does.
        if (string.Equals(status, "AwaitingApproval", StringComparison.OrdinalIgnoreCase))
            query = query.Where(x => x.Status == ComplaintStatus.Submitted || x.Status == ComplaintStatus.Acknowledged);
        else if (Enum.TryParse<ComplaintStatus>(status, true, out var parsedStatus)) query = query.Where(x => x.Status == parsedStatus);
        else query = ComplaintRules.ApprovedOnly(query);
        if (categoryId.HasValue) query = query.Where(x => x.CategoryId == categoryId);
        if (assigneeId.HasValue) query = query.Where(x => x.AssignedToMembershipId == assigneeId);
        if (blockId.HasValue) query = query.Where(x => x.BlockId == blockId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.Number.Contains(term) || x.Title.Contains(term) || x.Location.Contains(term));
        }

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync();
        var rows = await query.Include(x => x.Category).Include(x => x.Block).Include(x => x.CreatedByMembership).ThenInclude(x => x.User)
            .Include(x => x.AssignedToMembership).ThenInclude(x => x!.User).ToListAsync();
        var residentIds = rows.Select(x => x.CreatedByMembershipId).Distinct().ToArray();
        var whatsAppByMembership = await db.PublicMembers.AsNoTracking().Where(x => residentIds.Contains(x.MembershipId))
            .ToDictionaryAsync(x => x.MembershipId, x => x.WhatsAppNumber);
        var items = rows.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id, x.Number, x.Title, x.Location, x.Priority, x.Status, x.DueAt, x.CreatedAt, x.UpdatedAt,
                category = new { x.Category.Id, x.Category.Name, x.Category.Color },
                resident = x.CreatedByMembership.User.DisplayName,
                residentWhatsApp = whatsAppByMembership.GetValueOrDefault(x.CreatedByMembershipId),
                assignedTo = x.AssignedToMembership == null ? null : x.AssignedToMembership.User.DisplayName,
                block = x.Block == null ? null : x.Block.Name,
                isOverdue = ComplaintRules.IsOverdue(x, DateTimeOffset.UtcNow)
            }).ToList();
        return Results.Ok(new { items, total, page, pageSize });
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal principal, AppDbContext db, ComplaintLifecycle lifecycle, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        if (await db.Complaints.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, cancellationToken) is { } tracked)
            await lifecycle.AutoCloseIfDueAsync(tracked, DateTimeOffset.UtcNow, cancellationToken);
        var row = await db.Complaints.AsNoTracking().AsSplitQuery().Where(x => x.Id == id && x.TenantId == tenantId)
            .Include(x => x.Category).Include(x => x.CreatedByMembership).ThenInclude(x => x.User)
            .Include(x => x.AssignedToMembership).ThenInclude(x => x!.User)
            .Include(x => x.Comments).ThenInclude(x => x.AuthorMembership).ThenInclude(x => x.User)
            .Include(x => x.Comments).ThenInclude(x => x.Attachments)
            .Include(x => x.Attachments)
            .Include(x => x.StatusHistory).ThenInclude(x => x.ChangedByMembership).ThenInclude(x => x.User)
            .Include(x => x.Feedback).Include(x => x.Block).SingleOrDefaultAsync();
        if (row is null) return Results.NotFound();
        var viewer = await ComplaintViewerFactory.ForStaffAsync(db, membershipId);
        if (!ComplaintRules.IsVisible(row, viewer)) return Results.NotFound();
        var approvedBy = row.ApprovedByMembershipId is { } approverId
            ? await db.TenantMemberships.AsNoTracking().Where(x => x.Id == approverId).Select(x => x.User.DisplayName).FirstOrDefaultAsync() : null;
        var residentContact = await db.PublicMembers.AsNoTracking().Where(x => x.MembershipId == row.CreatedByMembershipId)
            .Select(x => new { x.Phone, x.WhatsAppNumber }).FirstOrDefaultAsync();
        var complaint = new
        {
            row.Id, row.Number, row.Title, row.Description, row.Location, row.Priority, row.Status, row.DueAt,
            row.ResolvedAt, row.ClosedAt, row.CreatedAt, row.UpdatedAt, row.CreatedByMembershipId, row.AssignedToMembershipId,
            row.ApprovedAt, approvedBy, row.DeclineReason, row.PolicyAcceptedAt,
            statusLabel = ComplaintRules.Label(row.Status),
            block = row.Block == null ? null : new { row.Block.Id, row.Block.Name },
            autoCloseAt = await lifecycle.AutoCloseAtAsync(row, cancellationToken),
            viewer = new { viewer.CanApprove, isOwner = row.CreatedByMembershipId == membershipId, allowed = ComplaintRules.AllowedTransitions(row, viewer).Select(x => x.ToString()) },
            category = new { row.Category.Id, row.Category.Name, row.Category.Color, row.Category.DefaultSlaHours },
            resident = new { row.CreatedByMembership.Id, row.CreatedByMembership.User.DisplayName, row.CreatedByMembership.User.Email, row.CreatedByMembership.UnitLabel, phone = residentContact == null ? null : residentContact.Phone, whatsAppNumber = residentContact == null ? null : residentContact.WhatsAppNumber },
            assignedTo = row.AssignedToMembership == null ? null : new { row.AssignedToMembership.Id, row.AssignedToMembership.User.DisplayName, row.AssignedToMembership.User.Email },
            attachments = row.Attachments.Where(x => x.CommentId == null).Select(AttachmentPayload),
            comments = row.Comments.OrderBy(c => c.CreatedAt).Select(c => new { c.Id, c.Body, c.IsInternal, c.CreatedAt, author = c.AuthorMembership.User.DisplayName, c.AuthorMembershipId, attachments = c.Attachments.Select(AttachmentPayload) }),
            history = row.StatusHistory.OrderBy(h => h.CreatedAt).Select(h => new { h.Id, h.FromStatus, h.ToStatus, h.Note, h.CreatedAt, actor = h.ChangedByMembership.User.DisplayName }),
            feedback = row.Feedback == null ? null : new { row.Feedback.Rating, row.Feedback.Comment, row.Feedback.CreatedAt }
        };
        return Results.Ok(complaint);
    }

    private static async Task<IResult> CreateAsync(CreateComplaintRequest request, ClaimsPrincipal principal, AppDbContext db, ComplaintModeration moderation, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var tenant = await db.Tenants.SingleAsync(x => x.Id == tenantId, cancellationToken);
        if (await TenantAccess.MonthlyComplaintCountAsync(db, tenantId, DateTimeOffset.UtcNow, cancellationToken) >= tenant.MonthlyComplaintLimit)
            return Results.Problem("The monthly complaint allowance has been reached.", statusCode: StatusCodes.Status403Forbidden);
        var result = await moderation.CreateByStaffAsync(tenantId, membershipId, request, cancellationToken);
        if (result.Error is not null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["complaint"] = [result.Error] });
        return Results.Created($"/api/complaints/{result.Complaint!.Id}", new { result.Complaint.Id, result.Complaint.Number });
    }

    private static async Task<IResult> ApproveAsync(Guid id, ApproveRequest request, ClaimsPrincipal principal, AppDbContext db, ComplaintModeration moderation, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await VisibleComplaintAsync(db, tenantId, membershipId, id);
        if (complaint is null) return Results.NotFound();
        var error = await moderation.ApproveAsync(complaint, membershipId, request.CategoryId, request.Priority, cancellationToken);
        return error is null ? Results.NoContent() : Results.BadRequest(new { message = error });
    }

    private static async Task<IResult> DeclineAsync(Guid id, DeclineRequest request, ClaimsPrincipal principal, AppDbContext db, ComplaintModeration moderation, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await VisibleComplaintAsync(db, tenantId, membershipId, id);
        if (complaint is null) return Results.NotFound();
        if (complaint.CreatedByMembershipId == membershipId) return Results.BadRequest(new { message = "You cannot moderate your own complaint." });
        var error = await moderation.DeclineAsync(complaint, membershipId, request.Reason, request.Note, request.Suspend, cancellationToken);
        return error is null ? Results.NoContent() : Results.BadRequest(new { message = error });
    }

    private static async Task<IResult> AddCommentAsync(Guid id, CommentRequest request, ClaimsPrincipal principal, AppDbContext db, ComplaintNotifier notifier, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Body)) return Results.BadRequest(new { message = "Comment cannot be empty." });
        var (tenantId, membershipId) = Context(principal);
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        if (complaint is null) return Results.NotFound();
        var viewer = await ComplaintViewerFactory.ForStaffAsync(db, membershipId);
        if (!ComplaintRules.IsVisible(complaint, viewer)) return Results.NotFound();
        var staff = complaint.CreatedByMembershipId != membershipId && (viewer.CanViewAll || viewer.CanApprove || complaint.AssignedToMembershipId == membershipId);
        var comment = new ComplaintComment { TenantId = tenantId, ComplaintId = id, AuthorMembershipId = membershipId, Body = request.Body.Trim(), IsInternal = staff && request.IsInternal };
        db.ComplaintComments.Add(comment);
        if (!comment.IsInternal && !ComplaintRules.ModerationStatuses.Contains(complaint.Status))
        {
            if (membershipId == complaint.CreatedByMembershipId) await notifier.ResidentReplyAsync(complaint, cancellationToken);
            else await notifier.StaffReplyAsync(complaint, cancellationToken);
        }
        complaint.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return Results.Created($"/api/complaints/{id}/comments/{comment.Id}", new { comment.Id });
    }

    private static async Task<IResult> UpdateAsync(Guid id, UpdateComplaintRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await VisibleComplaintAsync(db, tenantId, membershipId, id);
        var category = await db.ComplaintCategories.SingleOrDefaultAsync(x => x.Id == request.CategoryId && x.TenantId == tenantId && x.IsActive);
        if (complaint is null || category is null) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Description)) return Results.BadRequest(new { message = "Title and description are required." });
        complaint.Title = request.Title.Trim();
        complaint.Description = request.Description.Trim();
        complaint.Location = request.Location.Trim();
        complaint.CategoryId = category.Id;
        complaint.Priority = request.Priority;
        complaint.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteAsync(Guid id, ClaimsPrincipal principal, AppDbContext db, IFileStorage storage, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await VisibleComplaintAsync(db, tenantId, membershipId, id);
        if (complaint is null) return Results.NotFound();
        db.Complaints.Remove(complaint);
        await db.SaveChangesAsync();
        await StorageCleanup.TryDeletePrefixAsync(storage, StorageKeys.ComplaintPrefix(tenantId, id), loggers.CreateLogger("Complaints"), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> UpdateCommentAsync(Guid id, Guid commentId, CommentRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var (tenantId, membershipId) = Context(principal);
        if (await VisibleComplaintAsync(db, tenantId, membershipId, id) is null) return Results.NotFound();
        var comment = await db.ComplaintComments.SingleOrDefaultAsync(x => x.Id == commentId && x.ComplaintId == id && x.TenantId == tenantId);
        if (comment is null) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(request.Body)) return Results.BadRequest(new { message = "Comment cannot be empty." });
        comment.Body = request.Body.Trim();
        comment.IsInternal = request.IsInternal;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteCommentAsync(Guid id, Guid commentId, ClaimsPrincipal principal, AppDbContext db, IFileStorage storage, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        if (await VisibleComplaintAsync(db, tenantId, membershipId, id) is null) return Results.NotFound();
        var comment = await db.ComplaintComments.Include(x => x.Attachments).SingleOrDefaultAsync(x => x.Id == commentId && x.ComplaintId == id && x.TenantId == tenantId);
        if (comment is null) return Results.NotFound();
        var keys = comment.Attachments.Select(attachment => StorageKeys.Complaint(tenantId, id, attachment.StoredName)).ToList();
        db.ComplaintComments.Remove(comment);
        await db.SaveChangesAsync();
        var logger = loggers.CreateLogger("Complaints");
        foreach (var key in keys) await StorageCleanup.TryDeleteAsync(storage, key, logger, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> UploadAttachmentAsync(Guid id, IFormFile file, ClaimsPrincipal principal, AppDbContext db, IFileStorage storage, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        if (complaint is null) return Results.NotFound();
        if (!ComplaintRules.IsVisible(complaint, await ComplaintViewerFactory.ForStaffAsync(db, membershipId))) return Results.NotFound();
        return await PublicEndpoints.SaveAttachmentAsync(file, complaint, null, membershipId, db, storage, cancellationToken);
    }

    private static async Task<IResult> UploadCommentAttachmentAsync(Guid id, Guid commentId, IFormFile file, ClaimsPrincipal principal, AppDbContext db, IFileStorage storage, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        var comment = complaint is null ? null : await db.ComplaintComments.SingleOrDefaultAsync(x => x.Id == commentId && x.ComplaintId == id);
        if (complaint is null || comment is null) return Results.NotFound();
        if (!ComplaintRules.IsVisible(complaint, await ComplaintViewerFactory.ForStaffAsync(db, membershipId))) return Results.NotFound();
        return await PublicEndpoints.SaveAttachmentAsync(file, complaint, comment.Id, membershipId, db, storage, cancellationToken);
    }

    private static async Task<IResult> ChangeStatusAsync(Guid id, StatusRequest request, ClaimsPrincipal principal, AppDbContext db, ComplaintNotifier notifier, ComplaintLifecycle lifecycle, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        if (complaint is null) return Results.NotFound();
        var viewer = await ComplaintViewerFactory.ForStaffAsync(db, membershipId);
        if (!ComplaintRules.IsVisible(complaint, viewer)) return Results.NotFound();
        if (request.Status == ComplaintStatus.Resolved) return Results.BadRequest(new { message = "Use Mark completed and add a note or photo as proof." });
        if (request.Status is ComplaintStatus.Approved or ComplaintStatus.Rejected) return Results.BadRequest(new { message = "Use Approve or Decline." });
        if (complaint.Status == ComplaintStatus.Resolved && complaint.CreatedByMembershipId == membershipId)
        {
            var error = request.Status == ComplaintStatus.Closed
                ? await lifecycle.ConfirmAsync(complaint, membershipId, cancellationToken)
                : await lifecycle.NotResolvedAsync(complaint, membershipId, request.Note, cancellationToken);
            return error is null ? Results.NoContent() : Results.BadRequest(new { message = error });
        }
        if (!ComplaintRules.CanTransition(complaint, request.Status, viewer))
            return Results.BadRequest(new { message = $"Cannot move from {ComplaintRules.Label(complaint.Status)} to {ComplaintRules.Label(request.Status)}." });

        var previous = complaint.Status;
        complaint.Status = request.Status;
        complaint.UpdatedAt = DateTimeOffset.UtcNow;
        if (request.Status == ComplaintStatus.Resolved) complaint.ResolvedAt = complaint.UpdatedAt;
        if (request.Status == ComplaintStatus.Closed) complaint.ClosedAt = complaint.UpdatedAt;
        if (request.Status == ComplaintStatus.Reopened) { complaint.ResolvedAt = null; complaint.ClosedAt = null; }
        db.ComplaintStatusEvents.Add(new ComplaintStatusEvent { TenantId = tenantId, ComplaintId = id, FromStatus = previous, ToStatus = request.Status, ChangedByMembershipId = membershipId, Note = request.Note?.Trim() ?? string.Empty });
        if (complaint.CreatedByMembershipId != membershipId)
            await notifier.StatusChangedAsync(complaint, cancellationToken);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> CompleteAsync(Guid id, HttpRequest http, ClaimsPrincipal principal, AppDbContext db, ComplaintLifecycle lifecycle, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await VisibleComplaintAsync(db, tenantId, membershipId, id);
        if (complaint is null) return Results.NotFound();
        if (!http.HasFormContentType) return Results.BadRequest(new { message = "Send the completion note and photos as a form." });
        var form = await http.ReadFormAsync(cancellationToken);
        var photos = form.Files.GetFiles("photos").ToList();
        var viewer = await ComplaintViewerFactory.ForStaffAsync(db, membershipId, cancellationToken);
        var error = await lifecycle.CompleteAsync(complaint, viewer, form["note"].ToString(), photos, cancellationToken);
        return error is null ? Results.NoContent() : Results.BadRequest(new { message = error });
    }

    private static async Task<IResult> AssignAsync(Guid id, AssignmentRequest request, ClaimsPrincipal principal, AppDbContext db, NotificationDispatcher notifications, CancellationToken cancellationToken)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        var assignee = await db.TenantMemberships.Include(x => x.User).SingleOrDefaultAsync(x => x.Id == request.MembershipId && x.TenantId == tenantId && x.Status == MembershipStatus.Active &&
            db.MembershipRoles.Any(role => role.MembershipId == x.Id && role.Role.IsActive && role.Role.CanReceiveAssignments));
        if (complaint is null || assignee is null) return Results.NotFound();
        if (!ComplaintRules.IsVisible(complaint, await ComplaintViewerFactory.ForStaffAsync(db, membershipId))) return Results.NotFound();
        if (ComplaintRules.ModerationStatuses.Contains(complaint.Status) || complaint.Status is ComplaintStatus.Closed or ComplaintStatus.Cancelled)
            return Results.BadRequest(new { message = "Only approved, open complaints can be assigned." });
        var previous = complaint.Status;
        var previousAssigneeId = complaint.AssignedToMembershipId;
        complaint.AssignedToMembershipId = assignee.Id;
        complaint.Status = complaint.Status is ComplaintStatus.Approved or ComplaintStatus.Acknowledged ? ComplaintStatus.Assigned : complaint.Status;
        complaint.UpdatedAt = DateTimeOffset.UtcNow;
        db.ComplaintStatusEvents.Add(new ComplaintStatusEvent { TenantId = tenantId, ComplaintId = id, FromStatus = previous, ToStatus = complaint.Status, ChangedByMembershipId = membershipId, Note = $"Assigned to {assignee.User.DisplayName}. {request.Note}".Trim() });
        if (previousAssigneeId != assignee.Id)
            await notifications.NotifyAsync(tenantId, assignee.Id, "Complaint assigned to you", $"{complaint.Number}: {complaint.Title}", "assignment", $"/app/complaints/{id}", true, true, cancellationToken);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> SubmitFeedbackAsync(Guid id, FeedbackRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var (tenantId, membershipId) = Context(principal);
        var complaint = await db.Complaints.Include(x => x.Feedback).SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        if (complaint is null) return Results.NotFound();
        if (complaint.CreatedByMembershipId != membershipId) return Results.Forbid();
        if (complaint.Status is not ComplaintStatus.Resolved and not ComplaintStatus.Closed) return Results.BadRequest(new { message = "Feedback is available after resolution." });
        if (complaint.Feedback is not null) return Results.Conflict(new { message = "Feedback has already been submitted." });
        if (request.Rating is < 1 or > 5) return Results.BadRequest(new { message = "Rating must be between 1 and 5." });
        db.ComplaintFeedback.Add(new ComplaintFeedback { TenantId = tenantId, ComplaintId = id, MembershipId = membershipId, Rating = request.Rating, Comment = request.Comment?.Trim() ?? string.Empty });
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    internal static async Task<Complaint?> VisibleComplaintAsync(AppDbContext db, Guid tenantId, Guid membershipId, Guid id)
    {
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        return complaint is not null && ComplaintRules.IsVisible(complaint, await ComplaintViewerFactory.ForStaffAsync(db, membershipId)) ? complaint : null;
    }

    internal static async Task<bool> HasPermissionAsync(AppDbContext db, Guid membershipId, string permission) =>
        await db.MembershipRoles.AnyAsync(x => x.MembershipId == membershipId && x.Role.IsActive && x.Role.Permissions.Any(p => p.Permission.Key == permission));

    internal static (Guid TenantId, Guid MembershipId) Context(ClaimsPrincipal principal)
    {
        Guid.TryParse(principal.FindFirstValue("tenant_id"), out var tenantId);
        Guid.TryParse(principal.FindFirstValue("membership_id"), out var membershipId);
        return (tenantId, membershipId);
    }

    internal static void AddNotification(AppDbContext db, Guid tenantId, Guid membershipId, string title, string message, string type, string link) =>
        db.Notifications.Add(new Notification { TenantId = tenantId, MembershipId = membershipId, Title = title, Message = message, Type = type, Link = link });

    private static object AttachmentPayload(ComplaintAttachment x) => new { x.Id, x.FileName, x.ContentType, x.Size, url = $"/api/files/{x.Id}" };
}

public sealed record CreateComplaintRequest(string Title, string Description, string? Location, Guid CategoryId, ComplaintPriority? Priority, Guid BlockId);
public sealed record ApproveRequest(Guid? CategoryId, ComplaintPriority? Priority);
public sealed record DeclineRequest(DeclineReason Reason, string? Note, bool Suspend);
public sealed record UpdateComplaintRequest(string Title, string Description, string Location, Guid CategoryId, ComplaintPriority Priority);
public sealed record CommentRequest(string Body, bool IsInternal = false);
public sealed record StatusRequest(ComplaintStatus Status, string? Note);
public sealed record AssignmentRequest(Guid MembershipId, string? Note);
public sealed record FeedbackRequest(int Rating, string? Comment);
