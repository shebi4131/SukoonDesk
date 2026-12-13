namespace SukoonDesk.Api.Domain;

/// <summary>A status set by hand from People. It replaces any timed suspension from moderation.</summary>
public static class MembershipStatusChange
{
    public static void Apply(TenantMembership member, MembershipStatus status)
    {
        member.Status = status;
        member.SuspendedUntil = null;
        member.SuspensionReason = string.Empty;
    }
}
