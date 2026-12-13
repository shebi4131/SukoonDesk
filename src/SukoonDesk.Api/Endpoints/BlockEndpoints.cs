using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Infrastructure;
using SukoonDesk.Api.Security;

namespace SukoonDesk.Api.Endpoints;

public sealed record BlockRequest(Guid ProjectId, string Name, string Code, Guid? SupervisorMembershipId, bool IsActive, int SortOrder);
public sealed record BlockResult(Block? Block, string? Error);
public enum BlockDeleteOutcome { Deleted, NotFound, InUse }

public static class BlockService
{
    /// <summary>Statuses that do not count towards a block's open complaints.</summary>
    public static readonly ComplaintStatus[] NotOpen = [ComplaintStatus.Submitted, ComplaintStatus.Acknowledged, ComplaintStatus.Closed, ComplaintStatus.Rejected, ComplaintStatus.Cancelled];

    public static bool CountsAsOpen(ComplaintStatus status) => !NotOpen.Contains(status);

    public static string NormalizeCode(string? code, string name) =>
        (string.IsNullOrWhiteSpace(code) ? name : code).Trim().ToUpperInvariant().Replace("BLOCK ", "").Trim();

    public static async Task<string?> ValidateAsync(AppDbContext db, Guid tenantId, BlockRequest request, Guid? existingId)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 80) return "Enter a block name up to 80 characters.";
        if (!await db.TenantProjects.AnyAsync(x => x.Id == request.ProjectId && x.TenantId == tenantId)) return "Select a valid phase or project.";
        var code = NormalizeCode(request.Code, request.Name);
        if (code.Length is 0 or > 30) return "Enter a block code up to 30 characters.";
        if (await db.Blocks.AnyAsync(x => x.TenantId == tenantId && x.ProjectId == request.ProjectId && x.Code == code && x.Id != existingId))
            return "A block with this code already exists in this phase.";
        if (request.SupervisorMembershipId is { } supervisorId &&
            !await db.TenantMemberships.AnyAsync(x => x.Id == supervisorId && x.TenantId == tenantId && x.Status == MembershipStatus.Active &&
                db.MembershipRoles.Any(r => r.MembershipId == x.Id && r.Role.IsActive && r.Role.CanReceiveAssignments)))
            return "The supervisor must be an active staff member whose role can receive assignments.";
        return null;
    }

    public static async Task<BlockResult> CreateAsync(AppDbContext db, Guid tenantId, BlockRequest request)
    {
        if (await ValidateAsync(db, tenantId, request, null) is { } error) return new(null, error);
        var block = new Block
        {
            TenantId = tenantId, ProjectId = request.ProjectId, Name = request.Name.Trim(), Code = NormalizeCode(request.Code, request.Name),
            SupervisorMembershipId = request.SupervisorMembershipId, IsActive = request.IsActive, SortOrder = request.SortOrder
        };
        db.Blocks.Add(block);
        await db.SaveChangesAsync();
        return new(block, null);
    }

    public static async Task<BlockResult> UpdateAsync(AppDbContext db, Guid tenantId, Guid id, BlockRequest request)
    {
        var block = await db.Blocks.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        if (block is null) return new(null, null);
        if (await ValidateAsync(db, tenantId, request, id) is { } error) return new(null, error);
        block.ProjectId = request.ProjectId;
        block.Name = request.Name.Trim();
        block.Code = NormalizeCode(request.Code, request.Name);
        block.SupervisorMembershipId = request.SupervisorMembershipId;
        block.IsActive = request.IsActive;
        block.SortOrder = request.SortOrder;
        await db.SaveChangesAsync();
        return new(block, null);
    }

    public static async Task<BlockDeleteOutcome> DeleteAsync(AppDbContext db, Guid tenantId, Guid id)
    {
        var block = await db.Blocks.SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId);
        if (block is null) return BlockDeleteOutcome.NotFound;
        if (await db.Complaints.AnyAsync(x => x.BlockId == id) || await db.PublicMembers.AnyAsync(x => x.BlockId == id)) return BlockDeleteOutcome.InUse;
        db.Blocks.Remove(block);
        await db.SaveChangesAsync();
        return BlockDeleteOutcome.Deleted;
    }

    public static Task<Block?> FindForRegistrationAsync(AppDbContext db, Guid tenantId, Guid? projectId, Guid? blockId) =>
        blockId is null || projectId is null ? Task.FromResult<Block?>(null) :
        db.Blocks.SingleOrDefaultAsync(x => x.Id == blockId && x.TenantId == tenantId && x.ProjectId == projectId && x.IsActive);
}

public static class BlockEndpoints
{
    public static IEndpointRouteBuilder MapBlockEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/blocks").RequireAuthorization().WithTags("Blocks");
        group.MapGet("/", ListAsync);
        group.MapGet("/unassigned-residents", UnassignedResidentsAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.SettingsManage));
        group.MapPost("/", CreateAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.SettingsManage));
        group.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.SettingsManage));
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.SettingsManage));
        group.MapGet("/supervisors", SupervisorsAsync).RequireAuthorization(PermissionPolicyProvider.For(Permissions.SettingsManage));
        return app;
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal principal, AppDbContext db)
    {
        var (tenantId, _) = ComplaintEndpoints.Context(principal);
        var notOpen = BlockService.NotOpen;
        var rows = await db.Blocks.AsNoTracking().Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.Project.SortOrder).ThenBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id, x.Name, x.Code, x.IsActive, x.SortOrder, x.ProjectId,
                project = new { x.Project.Id, x.Project.Name, x.Project.Code },
                supervisor = x.SupervisorMembership == null ? null : new { x.SupervisorMembership.Id, x.SupervisorMembership.User.DisplayName },
                openComplaints = db.Complaints.Count(c => c.BlockId == x.Id && !notOpen.Contains(c.Status)),
                residents = db.PublicMembers.Count(m => m.BlockId == x.Id)
            }).ToListAsync();
        return Results.Ok(rows);
    }

    private static async Task<IResult> SupervisorsAsync(ClaimsPrincipal principal, AppDbContext db)
    {
        var (tenantId, _) = ComplaintEndpoints.Context(principal);
        var rows = await SupportAccess.WithoutPlatformAdmins(db.TenantMemberships.AsNoTracking())
            .Where(x => x.TenantId == tenantId && x.Status == MembershipStatus.Active && db.MembershipRoles.Any(r => r.MembershipId == x.Id && r.Role.IsActive && r.Role.CanReceiveAssignments))
            .OrderBy(x => x.User.DisplayName).Select(x => new { x.Id, x.User.DisplayName, x.User.Email }).ToListAsync();
        return Results.Ok(rows);
    }

    private static async Task<IResult> UnassignedResidentsAsync(ClaimsPrincipal principal, AppDbContext db)
    {
        var (tenantId, _) = ComplaintEndpoints.Context(principal);
        var rows = await db.PublicMembers.AsNoTracking().Where(x => x.TenantId == tenantId && x.IsActive && x.BlockId == null)
            .OrderBy(x => x.FullName)
            .Select(x => new { x.Id, x.FullName, x.Phone, x.PlotNo, x.StreetNo, blockText = x.Block, project = x.Project == null ? null : x.Project.Name })
            .ToListAsync();
        return Results.Ok(rows);
    }

    private static async Task<IResult> CreateAsync(BlockRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var (tenantId, _) = ComplaintEndpoints.Context(principal);
        var result = await BlockService.CreateAsync(db, tenantId, request);
        return result.Error is not null ? Results.BadRequest(new { message = result.Error }) : Results.Created($"/api/blocks/{result.Block!.Id}", new { result.Block.Id });
    }

    private static async Task<IResult> UpdateAsync(Guid id, BlockRequest request, ClaimsPrincipal principal, AppDbContext db)
    {
        var (tenantId, _) = ComplaintEndpoints.Context(principal);
        var result = await BlockService.UpdateAsync(db, tenantId, id, request);
        if (result.Error is not null) return Results.BadRequest(new { message = result.Error });
        return result.Block is null ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> DeleteAsync(Guid id, ClaimsPrincipal principal, AppDbContext db) =>
        await BlockService.DeleteAsync(db, ComplaintEndpoints.Context(principal).TenantId, id) switch
        {
            BlockDeleteOutcome.Deleted => Results.NoContent(),
            BlockDeleteOutcome.InUse => Results.Conflict(new { message = "This block has residents or complaints. Deactivate it instead." }),
            _ => Results.NotFound()
        };
}

public sealed record PublicConfigResult(string? SingleSocietySlug, string? SocietyName, string[] ComplaintPolicy, string[] ComplaintPolicyUrdu);

public static class PublicConfig
{
    public static async Task<PublicConfigResult> BuildAsync(AppDbContext db, IConfiguration configuration, string? tenantSlug)
    {
        var single = configuration["SingleSociety:Slug"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(single)) single = null;
        var slug = single ?? tenantSlug?.Trim().ToLowerInvariant();
        var tenant = slug is null ? null : await db.Tenants.AsNoTracking().Where(x => x.Slug == slug && x.IsActive).Select(x => new { x.Id, x.Name }).SingleOrDefaultAsync();
        var settings = tenant is null ? [] : await db.AppSettings.AsNoTracking()
            .Where(x => x.TenantId == tenant.Id && (x.Key == "complaints.policy" || x.Key == "complaints.policyUrdu")).ToListAsync();
        string[] Lines(string key, string[] fallback) =>
            (settings.SingleOrDefault(x => x.Key == key)?.Value ?? (tenant is null ? string.Empty : string.Join('\n', fallback)))
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new(single, tenant?.Name, Lines("complaints.policy", SeedData.DefaultComplaintPolicy), Lines("complaints.policyUrdu", SeedData.DefaultComplaintPolicyUrdu));
    }

    public static IEndpointRouteBuilder MapPublicConfig(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/public/config", async (string? tenant, AppDbContext db, IConfiguration configuration) =>
            Results.Ok(await BuildAsync(db, configuration, tenant))).AllowAnonymous().RequireRateLimiting("public").WithTags("Public");
        return app;
    }
}
