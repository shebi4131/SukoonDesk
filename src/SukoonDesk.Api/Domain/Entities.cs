using Microsoft.AspNetCore.Identity;

namespace SukoonDesk.Api.Domain;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; }
    public bool IsPlatformAdmin { get; set; }
    /// <summary>13-digit CNIC without dashes. Required for staff, who can sign in with it instead of an email.</summary>
    public string? Cnic { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public bool IsActive { get; set; } = true;
    public SubscriptionPlan SubscriptionPlan { get; set; } = SubscriptionPlan.Professional;
    public SubscriptionStatus SubscriptionStatus { get; set; } = SubscriptionStatus.Active;
    public DateTimeOffset? TrialEndsAt { get; set; }
    public DateTimeOffset? SubscriptionEndsAt { get; set; }
    public int ResidentLimit { get; set; } = 2000;
    public int StaffLimit { get; set; } = 50;
    public int MonthlyComplaintLimit { get; set; } = 5000;
    public string BillingNotes { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum SubscriptionPlan { Trial, Starter, Professional, Business, Enterprise, Perpetual }
public enum SubscriptionStatus { Trial, Active, PastDue, Suspended, Expired }

public enum MembershipStatus { Pending, Active, Suspended, Rejected, Deleted }
public enum SocietyPhase { JGI, JGII, KT, KTExt }

public sealed class TenantProject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public required string Name { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Block
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public Guid ProjectId { get; set; }
    public TenantProject Project { get; set; } = null!;
    public required string Name { get; set; }
    public string Code { get; set; } = string.Empty;
    public Guid? SupervisorMembershipId { get; set; }
    public TenantMembership? SupervisorMembership { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TenantMembership
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public MembershipStatus Status { get; set; } = MembershipStatus.Active;
    public string UnitLabel { get; set; } = string.Empty;
    public DateTimeOffset? SuspendedUntil { get; set; }
    public string SuspensionReason { get; set; } = string.Empty;
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PublicMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public Guid MembershipId { get; set; }
    public TenantMembership Membership { get; set; } = null!;
    public required string Cnic { get; set; }
    public required string FullName { get; set; }
    public required string Phone { get; set; }
    public string WhatsAppNumber { get; set; } = string.Empty;
    public required string Email { get; set; }
    public required string PlotNo { get; set; }
    public required string StreetNo { get; set; }
    public string Block { get; set; } = string.Empty;
    public SocietyPhase Phase { get; set; }
    public Guid? ProjectId { get; set; }
    public TenantProject? Project { get; set; }
    public Guid? BlockId { get; set; }
    public Block? BlockRef { get; set; }
    public bool NotifyByEmail { get; set; } = true;
    public bool NotifyByWhatsApp { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TenantRole
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public required string Name { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;
    public bool CanReceiveAssignments { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<RolePermission> Permissions { get; set; } = [];
    public ICollection<MembershipRole> Members { get; set; } = [];
}

public sealed class Permission
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Key { get; set; }
    public required string Name { get; set; }
    public required string Group { get; set; }
    public string Description { get; set; } = string.Empty;
    public ICollection<RolePermission> Roles { get; set; } = [];
}

public sealed class RolePermission
{
    public Guid RoleId { get; set; }
    public TenantRole Role { get; set; } = null!;
    public Guid PermissionId { get; set; }
    public Permission Permission { get; set; } = null!;
}

public sealed class MembershipRole
{
    public Guid MembershipId { get; set; }
    public TenantMembership Membership { get; set; } = null!;
    public Guid RoleId { get; set; }
    public TenantRole Role { get; set; } = null!;
}

public sealed class AppSetting
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? TenantId { get; set; }
    public Tenant? Tenant { get; set; }
    public required string Key { get; set; }
    public required string Value { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsPublic { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum ComplaintPriority { Low, Normal, High, Urgent }
public enum ComplaintStatus { Submitted = 0, Acknowledged = 1, Assigned = 2, InProgress = 3, WaitingOnResident = 4, Resolved = 5, Closed = 6, Reopened = 7, Rejected = 8, Cancelled = 9, Approved = 10 }

public sealed class ComplaintCategory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public required string Name { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Color { get; set; } = "#155E75";
    public int DefaultSlaHours { get; set; } = 48;
    public ComplaintPriority DefaultPriority { get; set; } = ComplaintPriority.Normal;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Complaint
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public required string Number { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public string Location { get; set; } = string.Empty;
    public ComplaintPriority Priority { get; set; } = ComplaintPriority.Normal;
    public ComplaintStatus Status { get; set; } = ComplaintStatus.Submitted;
    public Guid CategoryId { get; set; }
    public ComplaintCategory Category { get; set; } = null!;
    public Guid CreatedByMembershipId { get; set; }
    public TenantMembership CreatedByMembership { get; set; } = null!;
    public Guid? AssignedToMembershipId { get; set; }
    public TenantMembership? AssignedToMembership { get; set; }
    public Guid? BlockId { get; set; }
    public Block? Block { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public Guid? ApprovedByMembershipId { get; set; }
    public string DeclineReason { get; set; } = string.Empty;
    public DateTimeOffset? PolicyAcceptedAt { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<ComplaintComment> Comments { get; set; } = [];
    public ICollection<ComplaintAttachment> Attachments { get; set; } = [];
    public ICollection<ComplaintStatusEvent> StatusHistory { get; set; } = [];
    public ComplaintFeedback? Feedback { get; set; }
}

public sealed class ComplaintComment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ComplaintId { get; set; }
    public Complaint Complaint { get; set; } = null!;
    public Guid AuthorMembershipId { get; set; }
    public TenantMembership AuthorMembership { get; set; } = null!;
    public required string Body { get; set; }
    public bool IsInternal { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<ComplaintAttachment> Attachments { get; set; } = [];
}

public sealed class ComplaintAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ComplaintId { get; set; }
    public Complaint Complaint { get; set; } = null!;
    public Guid? CommentId { get; set; }
    public ComplaintComment? Comment { get; set; }
    public Guid UploaderMembershipId { get; set; }
    public TenantMembership UploaderMembership { get; set; } = null!;
    public required string FileName { get; set; }
    public required string StoredName { get; set; }
    public required string ContentType { get; set; }
    public long Size { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ComplaintStatusEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ComplaintId { get; set; }
    public Complaint Complaint { get; set; } = null!;
    public ComplaintStatus? FromStatus { get; set; }
    public ComplaintStatus ToStatus { get; set; }
    public Guid ChangedByMembershipId { get; set; }
    public TenantMembership ChangedByMembership { get; set; } = null!;
    public string Note { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ComplaintFeedback
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid ComplaintId { get; set; }
    public Complaint Complaint { get; set; } = null!;
    public Guid MembershipId { get; set; }
    public TenantMembership Membership { get; set; } = null!;
    public int Rating { get; set; }
    public string Comment { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AssignmentRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public required string Name { get; set; }
    public Guid? CategoryId { get; set; }
    public ComplaintCategory? Category { get; set; }
    public string LocationContains { get; set; } = string.Empty;
    public Guid SupervisorMembershipId { get; set; }
    public TenantMembership SupervisorMembership { get; set; } = null!;
    public int Order { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class Notification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid MembershipId { get; set; }
    public TenantMembership Membership { get; set; } = null!;
    public required string Title { get; set; }
    public required string Message { get; set; }
    public string Type { get; set; } = "info";
    public string Link { get; set; } = string.Empty;
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
