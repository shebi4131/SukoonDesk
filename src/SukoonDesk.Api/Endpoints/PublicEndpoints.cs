using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Endpoints;

public static class PublicEndpoints
{
    private const string CookieName = "sukoondesk.public";

    public static IEndpointRouteBuilder MapPublicEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public").AllowAnonymous().WithTags("Public complaints").RequireRateLimiting("public");
        group.MapGet("/societies", SearchSocietiesAsync);
        group.MapGet("/societies/{slug}", SocietyAsync);
        group.MapPost("/register", RegisterDirectAsync);
        group.MapPost("/sign-in", SignInDirectAsync);
        group.MapPost("/societies/{slug}/register", RegisterAsync);
        group.MapPost("/societies/{slug}/sign-in", SignInAsync);
        group.MapPost("/sign-out", SignOut);
        group.MapGet("/me", MeAsync);
        group.MapPut("/me/block", SetBlockAsync);
        group.MapGet("/complaints", ListAsync);
        group.MapGet("/notifications", ListNotificationsAsync);
        group.MapPost("/notifications/read-all", ReadAllNotificationsAsync);
        group.MapPost("/complaints", CreateComplaintAsync);
        group.MapGet("/complaints/{number}", GetComplaintAsync);
        group.MapPost("/complaints/{number}/comments", AddCommentAsync);
        group.MapPost("/complaints/{number}/confirm", ConfirmAsync);
        group.MapPost("/complaints/{number}/not-resolved", NotResolvedAsync);
        group.MapPost("/complaints/{number}/attachments", UploadComplaintAttachmentAsync).DisableAntiforgery();
        group.MapPost("/complaints/{number}/comments/{commentId:guid}/attachments", UploadCommentAttachmentAsync).DisableAntiforgery();
        app.MapGet("/api/files/{id:guid}", DownloadAttachmentAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> SearchSocietiesAsync(string? query, AppDbContext db, IConfiguration configuration)
    {
        var term = query?.Trim().ToLowerInvariant() ?? string.Empty;
        var platformSlug = configuration["PlatformAdmin:Seed:SocietySlug"]?.Trim().ToLowerInvariant() ?? "sukoondesk-admin";
        var societiesQuery = db.Tenants.AsNoTracking()
            .Where(x => x.IsActive && x.SubscriptionStatus != SubscriptionStatus.Suspended && x.SubscriptionStatus != SubscriptionStatus.Expired && x.Slug != platformSlug);
        if (term.Length > 0)
            societiesQuery = societiesQuery.Where(x => x.Name.ToLower().Contains(term) || x.Slug.ToLower().Contains(term));
        var matches = await societiesQuery
            .OrderByDescending(x => x.Name.ToLower() == term || x.Slug == term)
            .ThenByDescending(x => x.Name.ToLower().StartsWith(term) || x.Slug.StartsWith(term))
            .ThenBy(x => x.Name)
            .Take(100)
            .Select(x => new { x.Id, x.Name, x.Slug })
            .ToListAsync();

        return Results.Ok(matches);
    }

    private static async Task<IResult> SocietyAsync(string slug, AppDbContext db, IConfiguration configuration)
    {
        var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(x => x.Slug == slug.ToLower() && x.IsActive);
        var platformSlug = configuration["PlatformAdmin:Seed:SocietySlug"]?.Trim().ToLowerInvariant() ?? "sukoondesk-admin";
        if (tenant is null || tenant.Slug == platformSlug || !TenantAccess.IsAvailable(tenant))
            return Results.NotFound(new { message = "Society not found." });
        var categories = await db.ComplaintCategories.AsNoTracking().Where(x => x.TenantId == tenant.Id && x.IsActive)
            .OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.Description, x.Color, x.DefaultSlaHours }).ToListAsync();
        var projects = await db.TenantProjects.AsNoTracking().Where(x => x.TenantId == tenant.Id && x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => new
            {
                x.Id, x.Name, x.Code, x.Description,
                blocks = db.Blocks.Where(b => b.ProjectId == x.Id && b.IsActive).OrderBy(b => b.SortOrder).ThenBy(b => b.Name).Select(b => new { b.Id, b.Name, b.Code }).ToList()
            }).ToListAsync();
        return Results.Ok(new { tenant.Id, tenant.Name, tenant.Slug, categories, projects });
    }

    private static async Task<IResult> RegisterAsync(string slug, PublicRegistrationRequest request, HttpContext http,
        AppDbContext db, UserManager<ApplicationUser> userManager, IDataProtectionProvider protection)
        => await RegisterCoreAsync(slug, request, db, userManager);

    private static async Task<IResult> RegisterDirectAsync(PublicRegistrationRequest request,
        AppDbContext db, UserManager<ApplicationUser> userManager)
        => await RegisterCoreAsync(request.SocietySlug ?? string.Empty, request, db, userManager);

    private static async Task<IResult> RegisterCoreAsync(string slug, PublicRegistrationRequest request,
        AppDbContext db, UserManager<ApplicationUser> userManager)
    {
        var tenant = await db.Tenants.SingleOrDefaultAsync(x => x.Slug == slug.ToLower() && x.IsActive);
        if (tenant is null) return Results.NotFound(new { message = "Society not found." });
        if (!TenantAccess.IsAvailable(tenant)) return Results.StatusCode(StatusCodes.Status402PaymentRequired);
        if (await db.PublicMembers.CountAsync(x => x.TenantId == tenant.Id && x.IsActive) >= tenant.ResidentLimit)
            return Results.Problem("This society has reached its resident allowance. Contact the society administrator.", statusCode: StatusCodes.Status403Forbidden);
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var cnic = Digits(request.Cnic);
        var phone = Digits(request.Phone);
        var whatsappNumber = Digits(request.WhatsAppNumber);
        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        var plotNo = request.PlotNo?.Trim() ?? string.Empty;
        var streetNo = request.StreetNo?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (fullName.Length < 2) errors["fullName"] = ["Enter the member's full name."];
        if (cnic.Length != 13) errors["cnic"] = ["CNIC must contain exactly 13 digits."];
        if (phone.Length is < 10 or > 13) errors["phone"] = ["Enter a valid phone number including its country or local prefix."];
        if (Digits(whatsappNumber).Length is < 10 or > 13) errors["whatsAppNumber"] = ["Enter a valid WhatsApp number including its country or local prefix."];
        if (!new EmailAddressAttribute().IsValid(email)) errors["email"] = ["Enter a valid email address."];
        if (plotNo.Length == 0) errors["plotNo"] = ["Plot number is required."];
        if (streetNo.Length == 0) errors["streetNo"] = ["Street number is required."];
        var project = request.ProjectId.HasValue
            ? await db.TenantProjects.SingleOrDefaultAsync(x => x.Id == request.ProjectId && x.TenantId == tenant.Id && x.IsActive)
            : null;
        if (project is null) errors["projectId"] = ["Select a valid project or phase."];
        var block = await BlockService.FindForRegistrationAsync(db, tenant.Id, project?.Id, request.BlockId);
        if (block is null) errors["blockId"] = ["Select your block."];
        if (!request.NotifyByEmail && !request.NotifyByWhatsApp) errors["notifications"] = ["Select at least one update channel."];
        if (string.IsNullOrWhiteSpace(request.Password)) errors["password"] = ["Password is required."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        if (await db.PublicMembers.AnyAsync(x => x.Cnic == cnic))
            return Results.Conflict(new { message = "This CNIC is already registered. Sign in instead." });
        if (await db.PublicMembers.AnyAsync(x => x.Phone == phone))
            return Results.Conflict(new { message = "This phone number is already registered." });
        if (await db.PublicMembers.AnyAsync(x => x.WhatsAppNumber == whatsappNumber))
            return Results.Conflict(new { message = "This WhatsApp number is already registered." });
        if (await db.PublicMembers.AnyAsync(x => x.Email.ToLower() == email) || await userManager.FindByEmailAsync(email) is not null)
            return Results.Conflict(new { message = "This email address is already registered. Sign in instead." });

        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = new ApplicationUser { UserName = email, Email = email, DisplayName = fullName, PhoneNumber = phone, EmailConfirmed = true };
        var result = await userManager.CreateAsync(user, request.Password!);
        if (!result.Succeeded)
        {
            await transaction.RollbackAsync();
            return Results.ValidationProblem(result.Errors.GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(e => e.Description).ToArray()));
        }
        var membership = new TenantMembership { TenantId = tenant.Id, UserId = user.Id, Status = MembershipStatus.Pending, UnitLabel = Address(plotNo, streetNo, block!.Name, project!.Name) };
        var member = new PublicMember
        {
            TenantId = tenant.Id, Membership = membership, Cnic = cnic, FullName = fullName,
            Phone = phone, WhatsAppNumber = whatsappNumber, Email = email, PlotNo = plotNo, StreetNo = streetNo,
            Block = block.Name, BlockId = block.Id, ProjectId = project.Id,
            NotifyByEmail = request.NotifyByEmail, NotifyByWhatsApp = request.NotifyByWhatsApp
        };
        db.PublicMembers.Add(member);
        var residentRoleId = await db.TenantRoles.Where(x => x.TenantId == tenant.Id && x.Name == "Resident").Select(x => x.Id).FirstOrDefaultAsync();
        if (residentRoleId != Guid.Empty) db.MembershipRoles.Add(new MembershipRole { Membership = membership, RoleId = residentRoleId });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.Accepted(value: new
        {
            pendingApproval = true,
            message = "Registration submitted successfully. Your account will be activated after society administrator approval, normally within 1 hour."
        });
    }

    private static async Task<IResult> SignInAsync(string slug, PublicSignInRequest request, HttpContext http,
        AppDbContext db, UserManager<ApplicationUser> userManager, IDataProtectionProvider protection)
        => await SignInCoreAsync(request.Identifier ?? request.Cnic, request.Password, slug, http, db, userManager, protection);

    private static async Task<IResult> SignInDirectAsync(PublicSignInRequest request, HttpContext http,
        AppDbContext db, UserManager<ApplicationUser> userManager, IDataProtectionProvider protection)
        => await SignInCoreAsync(request.Identifier ?? request.Cnic, request.Password, null, http, db, userManager, protection);

    private static async Task<IResult> SignInCoreAsync(string? rawIdentifier, string password, string? slug, HttpContext http,
        AppDbContext db, UserManager<ApplicationUser> userManager, IDataProtectionProvider protection)
    {
        var identifier = rawIdentifier?.Trim() ?? string.Empty;
        var cnic = Digits(identifier);
        var email = identifier.ToLowerInvariant();
        var members = await db.PublicMembers.Include(x => x.Tenant).Include(x => x.Project).Include(x => x.Membership).ThenInclude(x => x.User)
            .Where(x => x.IsActive && (x.Cnic == cnic || x.Email.ToLower() == email) && (slug == null || x.Tenant.Slug == slug.ToLower()))
            .Take(2).ToListAsync();
        if (members.Count != 1) return Results.Unauthorized();
        var member = members[0];
        if (member.Membership.Status == MembershipStatus.Pending)
            return Results.Json(new { message = "Your registration is awaiting administrator approval. Accounts are normally activated within 1 hour." }, statusCode: StatusCodes.Status403Forbidden);
        if (member.Membership.Status == MembershipStatus.Suspended && !CanUsePortal(member.Membership))
            return Results.Json(new { message = "Your account is temporarily suspended. Contact your society administrator." }, statusCode: StatusCodes.Status403Forbidden);
        if (!CanUsePortal(member.Membership) || !TenantAccess.IsAvailable(member.Tenant) ||
            !await userManager.CheckPasswordAsync(member.Membership.User, password)) return Results.Unauthorized();
        SetCookie(http, protection, member);
        return Results.Ok(MemberPayload(member, member.Tenant));
    }

    private static IResult SignOut(HttpContext http)
    {
        http.Response.Cookies.Delete(CookieName, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = http.Request.IsHttps });
        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(HttpContext http, AppDbContext db, IDataProtectionProvider protection)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        return member is null ? Results.Unauthorized() : Results.Ok(MemberPayload(member, member.Tenant));
    }

    private static async Task<IResult> SetBlockAsync(PublicBlockRequest request, HttpContext http, AppDbContext db, IDataProtectionProvider protection)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        if (member.BlockId is not null) return Results.BadRequest(new { message = "Your block is already set. Contact the society administration to change it." });
        var block = await BlockService.FindForRegistrationAsync(db, member.TenantId, request.ProjectId, request.BlockId);
        if (block is null) return Results.BadRequest(new { message = "Select a valid block in your phase." });
        var tracked = await db.PublicMembers.SingleAsync(x => x.Id == member.Id);
        tracked.BlockId = block.Id;
        tracked.Block = block.Name;
        tracked.ProjectId = block.ProjectId;
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> ListAsync(HttpContext http, AppDbContext db, IDataProtectionProvider protection)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        var rows = await db.Complaints.AsNoTracking().Where(x => x.TenantId == member.TenantId && x.CreatedByMembershipId == member.MembershipId)
            .Include(x => x.Category).Include(x => x.Attachments).ToListAsync();
        var items = rows.OrderByDescending(x => x.CreatedAt).Select(x => new
        {
            x.Number, x.Title, x.Status, x.Priority, x.Location, x.CreatedAt, x.UpdatedAt, x.DueAt,
            category = x.Category.Name, attachmentCount = x.Attachments.Count
        });
        return Results.Ok(items);
    }

    private static async Task<IResult> CreateComplaintAsync(PublicComplaintRequest request, HttpContext http, AppDbContext db, IDataProtectionProvider protection, ComplaintModeration moderation, CancellationToken cancellationToken)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        if (SuspendedMessage(member) is { } suspended) return Results.Json(new { message = suspended }, statusCode: StatusCodes.Status403Forbidden);
        if (await TenantAccess.MonthlyComplaintCountAsync(db, member.TenantId, DateTimeOffset.UtcNow, cancellationToken) >= member.Tenant.MonthlyComplaintLimit)
            return Results.Problem("This society has reached its monthly complaint allowance.", statusCode: StatusCodes.Status403Forbidden);
        var result = await moderation.SubmitAsync(member, request, cancellationToken);
        if (result.Error is not null) return Results.BadRequest(new { message = result.Error });
        var complaint = result.Complaint!;
        return Results.Created($"/api/public/complaints/{complaint.Number}", new { complaint.Number, complaint.Id, message = "Complaint submitted. It will be reviewed by the society administration before it is assigned." });
    }

    private static async Task<IResult> ConfirmAsync(string number, HttpContext http, AppDbContext db, IDataProtectionProvider protection, ComplaintLifecycle lifecycle, CancellationToken cancellationToken)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.TenantId == member.TenantId && x.Number == number && x.CreatedByMembershipId == member.MembershipId, cancellationToken);
        if (complaint is null) return Results.NotFound();
        var error = await lifecycle.ConfirmAsync(complaint, member.MembershipId, cancellationToken);
        return error is null ? Results.NoContent() : Results.BadRequest(new { message = error });
    }

    private static async Task<IResult> NotResolvedAsync(string number, PublicCommentRequest request, HttpContext http, AppDbContext db, IDataProtectionProvider protection, ComplaintLifecycle lifecycle, CancellationToken cancellationToken)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.TenantId == member.TenantId && x.Number == number && x.CreatedByMembershipId == member.MembershipId, cancellationToken);
        if (complaint is null) return Results.NotFound();
        var error = await lifecycle.NotResolvedAsync(complaint, member.MembershipId, request.Body, cancellationToken);
        return error is null ? Results.NoContent() : Results.BadRequest(new { message = error });
    }

    private static async Task<IResult> ListNotificationsAsync(HttpContext http, AppDbContext db, IDataProtectionProvider protection)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        var rows = await db.Notifications.AsNoTracking().Where(x => x.TenantId == member.TenantId && x.MembershipId == member.MembershipId).ToListAsync();
        var items = rows.OrderByDescending(x => x.CreatedAt).Take(30).Select(x => new { x.Id, x.Title, x.Message, x.Type, x.Link, x.IsRead, x.CreatedAt }).ToList();
        return Results.Ok(new { unreadCount = rows.Count(x => !x.IsRead), items });
    }

    private static async Task<IResult> ReadAllNotificationsAsync(HttpContext http, AppDbContext db, IDataProtectionProvider protection)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        await db.Notifications.Where(x => x.TenantId == member.TenantId && x.MembershipId == member.MembershipId && !x.IsRead)
            .ExecuteUpdateAsync(x => x.SetProperty(n => n.IsRead, true));
        return Results.NoContent();
    }

    /// <summary>Active members, and members on a timed (policy) suspension who may read but not post.</summary>
    public static bool CanUsePortal(TenantMembership membership) =>
        membership.Status == MembershipStatus.Active || (membership.Status == MembershipStatus.Suspended && membership.SuspendedUntil.HasValue);

    internal static string? SuspendedMessage(PublicMember member) =>
        member.Membership.Status == MembershipStatus.Suspended
            ? $"Your account is suspended until {ComplaintNotifier.Local(member.Membership.SuspendedUntil ?? DateTimeOffset.UtcNow)}. {member.Membership.SuspensionReason}".Trim()
            : null;

    private static async Task<IResult> GetComplaintAsync(string number, HttpContext http, AppDbContext db, IDataProtectionProvider protection, ComplaintLifecycle lifecycle, CancellationToken cancellationToken)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        if (await db.Complaints.SingleOrDefaultAsync(x => x.TenantId == member.TenantId && x.Number == number && x.CreatedByMembershipId == member.MembershipId, cancellationToken) is { } tracked)
            await lifecycle.AutoCloseIfDueAsync(tracked, DateTimeOffset.UtcNow, cancellationToken);
        var row = await db.Complaints.AsNoTracking().AsSplitQuery()
            .Where(x => x.TenantId == member.TenantId && x.Number == number && x.CreatedByMembershipId == member.MembershipId)
            .Include(x => x.Category).Include(x => x.Comments).ThenInclude(x => x.AuthorMembership).ThenInclude(x => x.User)
            .Include(x => x.Comments).ThenInclude(x => x.Attachments).Include(x => x.Attachments)
            .Include(x => x.StatusHistory).Include(x => x.Block)
            .Include(x => x.AssignedToMembership).ThenInclude(x => x!.User).SingleOrDefaultAsync();
        if (row is null) return Results.NotFound(new { message = "Complaint not found for this member." });
        var approved = !ComplaintRules.ModerationStatuses.Contains(row.Status);
        return Results.Ok(new
        {
            row.Number, row.Title, row.Description, row.Location, row.Priority, row.Status, row.DueAt, row.CreatedAt, row.UpdatedAt,
            statusLabel = ComplaintRules.Label(row.Status), row.ApprovedAt, row.ResolvedAt, row.ClosedAt, row.DeclineReason,
            block = row.Block == null ? null : row.Block.Name,
            supervisor = approved && row.AssignedToMembership != null ? new { name = row.AssignedToMembership.User.DisplayName, phone = row.AssignedToMembership.User.PhoneNumber } : null,
            autoCloseAt = await lifecycle.AutoCloseAtAsync(row, cancellationToken),
            category = row.Category.Name,
            attachments = row.Attachments.Where(x => x.CommentId == null).Select(AttachmentPayload),
            comments = row.Comments.Where(x => !x.IsInternal).OrderBy(x => x.CreatedAt).Select(x => new
            {
                x.Id, x.Body, x.CreatedAt, author = x.AuthorMembership.User.DisplayName,
                attachments = x.Attachments.Select(AttachmentPayload)
            }),
            history = row.StatusHistory.OrderBy(x => x.CreatedAt).Select(x => new { x.ToStatus, x.Note, x.CreatedAt })
        });
    }

    private static async Task<IResult> AddCommentAsync(string number, PublicCommentRequest request, HttpContext http, AppDbContext db, IDataProtectionProvider protection, ComplaintNotifier notifier, CancellationToken cancellationToken)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        if (SuspendedMessage(member) is { } suspended) return Results.Json(new { message = suspended }, statusCode: StatusCodes.Status403Forbidden);
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.TenantId == member.TenantId && x.Number == number && x.CreatedByMembershipId == member.MembershipId);
        if (complaint is null) return Results.NotFound();
        if (string.IsNullOrWhiteSpace(request.Body)) return Results.BadRequest(new { message = "Reply cannot be empty." });
        var comment = new ComplaintComment { TenantId = member.TenantId, ComplaintId = complaint.Id, AuthorMembershipId = member.MembershipId, Body = request.Body.Trim() };
        db.ComplaintComments.Add(comment);
        complaint.UpdatedAt = DateTimeOffset.UtcNow;
        if (!ComplaintRules.ModerationStatuses.Contains(complaint.Status)) await notifier.ResidentReplyAsync(complaint, cancellationToken);
        await db.SaveChangesAsync();
        return Results.Created($"/api/public/complaints/{number}/comments/{comment.Id}", new { comment.Id });
    }

    private static async Task<IResult> UploadComplaintAttachmentAsync(string number, IFormFile file, HttpContext http, AppDbContext db, IDataProtectionProvider protection, IFileStorage storage, CancellationToken cancellationToken)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        if (SuspendedMessage(member) is { } suspended) return Results.Json(new { message = suspended }, statusCode: StatusCodes.Status403Forbidden);
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.TenantId == member.TenantId && x.Number == number && x.CreatedByMembershipId == member.MembershipId);
        return complaint is null ? Results.NotFound() : await SaveAttachmentAsync(file, complaint, null, member.MembershipId, db, storage, cancellationToken);
    }

    private static async Task<IResult> UploadCommentAttachmentAsync(string number, Guid commentId, IFormFile file, HttpContext http, AppDbContext db, IDataProtectionProvider protection, IFileStorage storage, CancellationToken cancellationToken)
    {
        var member = await CurrentMemberAsync(http, db, protection);
        if (member is null) return Results.Unauthorized();
        if (SuspendedMessage(member) is { } suspended) return Results.Json(new { message = suspended }, statusCode: StatusCodes.Status403Forbidden);
        var complaint = await db.Complaints.SingleOrDefaultAsync(x => x.TenantId == member.TenantId && x.Number == number && x.CreatedByMembershipId == member.MembershipId);
        var comment = complaint is null ? null : await db.ComplaintComments.SingleOrDefaultAsync(x => x.Id == commentId && x.ComplaintId == complaint.Id && x.AuthorMembershipId == member.MembershipId);
        return complaint is null || comment is null ? Results.NotFound() : await SaveAttachmentAsync(file, complaint, comment.Id, member.MembershipId, db, storage, cancellationToken);
    }

    internal static async Task<IResult> SaveAttachmentAsync(IFormFile file, Complaint complaint, Guid? commentId, Guid uploaderId, AppDbContext db, IFileStorage storage, CancellationToken cancellationToken)
    {
        var result = await AttachmentStore.SaveAsync(file, complaint, commentId, uploaderId, db, storage, cancellationToken);
        return result.Error is not null ? Results.BadRequest(new { message = result.Error }) : Results.Created($"/api/files/{result.Attachment!.Id}", AttachmentPayload(result.Attachment));
    }

    private static async Task<IResult> DownloadAttachmentAsync(Guid id, HttpContext http, ClaimsPrincipal principal, AppDbContext db, IDataProtectionProvider protection, IFileStorage storage, CancellationToken cancellationToken)
    {
        var attachment = await db.ComplaintAttachments.AsNoTracking().Include(x => x.Complaint).Include(x => x.Comment).SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (attachment is null) return Results.NotFound();
        var allowed = false;
        if (Guid.TryParse(principal.FindFirstValue("tenant_id"), out var tenantId) && Guid.TryParse(principal.FindFirstValue("membership_id"), out var membershipId))
            allowed = AttachmentAccess.CanStaffDownload(attachment, tenantId, await ComplaintViewerFactory.ForStaffAsync(db, membershipId, cancellationToken));
        if (!allowed && await CurrentMemberAsync(http, db, protection) is { } member)
            allowed = AttachmentAccess.CanResidentDownload(attachment, member.TenantId, member.MembershipId);
        if (!allowed) return Results.NotFound();
        var stored = await storage.ReadAsync(StorageKeys.Complaint(attachment.TenantId, attachment.ComplaintId, attachment.StoredName), cancellationToken);
        if (stored is null) return Results.NotFound();
        http.Response.Headers.CacheControl = "private, max-age=300";
        return Results.File(stored.Content, attachment.ContentType, enableRangeProcessing: true);
    }

    private static async Task<PublicMember?> CurrentMemberAsync(HttpContext http, AppDbContext db, IDataProtectionProvider protection)
    {
        if (!http.Request.Cookies.TryGetValue(CookieName, out var value)) return null;
        try
        {
            var raw = protection.CreateProtector("SukoonDesk.PublicMember.v1").Unprotect(value);
            if (!Guid.TryParse(raw, out var id)) return null;
            var member = await db.PublicMembers.Include(x => x.Project).Include(x => x.Tenant).Include(x => x.Membership).ThenInclude(x => x.User)
                .SingleOrDefaultAsync(x => x.Id == id && x.IsActive);
            return member is not null && CanUsePortal(member.Membership) && TenantAccess.IsAvailable(member.Tenant) ? member : null;
        }
        catch { return null; }
    }

    private static void SetCookie(HttpContext http, IDataProtectionProvider protection, PublicMember member)
    {
        var value = protection.CreateProtector("SukoonDesk.PublicMember.v1").Protect(member.Id.ToString());
        http.Response.Cookies.Append(CookieName, value, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = http.Request.IsHttps || !http.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment(), Expires = DateTimeOffset.UtcNow.AddDays(30), IsEssential = true });
    }

    private static object MemberPayload(PublicMember member, Tenant tenant) => new
    {
        member.Id, member.FullName, member.Phone, member.WhatsAppNumber, member.Email, member.PlotNo, member.StreetNo, member.Block,
        member.ProjectId, project = member.Project == null ? null : new { member.Project.Id, member.Project.Name, member.Project.Code },
        member.BlockId, membershipStatus = member.Membership.Status.ToString(), suspendedUntil = member.Membership.SuspendedUntil, suspensionReason = member.Membership.SuspensionReason,
        member.NotifyByEmail, member.NotifyByWhatsApp,
        tenant = new { tenant.Id, tenant.Name, tenant.Slug }
    };
    private static object AttachmentPayload(ComplaintAttachment x) => new { x.Id, x.FileName, x.ContentType, x.Size, url = $"/api/files/{x.Id}" };
    private static string Digits(string? value) => Regex.Replace(value ?? string.Empty, "[^0-9]", string.Empty);
    private static string Address(string plotNo, string streetNo, string? block, string project) => $"Plot {plotNo}, Street {streetNo}{(string.IsNullOrWhiteSpace(block) ? "" : $", Block {block.Trim()}")}, {project}";
}

public sealed record PublicRegistrationRequest(string? SocietySlug, string? FullName, string? Cnic, string? Phone, string? WhatsAppNumber, string? Email, string? Password, string? PlotNo, string? StreetNo, string? Block, Guid? ProjectId, bool NotifyByEmail = true, bool NotifyByWhatsApp = false, Guid? BlockId = null);
public sealed record PublicBlockRequest(Guid ProjectId, Guid BlockId);
public sealed record PublicSignInRequest(string? Identifier, string? Cnic, string Password);
public sealed record PublicComplaintRequest(string Title, string Description, string? Location, Guid CategoryId, ComplaintPriority? Priority, bool PolicyAccepted = false);
public sealed record PublicCommentRequest(string Body);
