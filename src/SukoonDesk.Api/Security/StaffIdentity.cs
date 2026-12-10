using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Security;

/// <summary>Staff sign in with their CNIC or their email address.</summary>
public static class StaffIdentity
{
    /// <summary>The 13 digits of a CNIC, or null when the value is not a CNIC.</summary>
    public static string? NormalizeCnic(string? value)
    {
        var digits = new string((value ?? string.Empty).Where(char.IsDigit).ToArray());
        return digits.Length == 13 ? digits : null;
    }

    /// <summary>Finds the account for a CNIC (staff, then resident registration) or an email address.</summary>
    public static async Task<Guid?> FindUserIdAsync(AppDbContext db, string? identifier, CancellationToken ct = default)
    {
        var value = identifier?.Trim() ?? string.Empty;
        if (value.Length == 0) return null;
        if (value.Contains('@'))
        {
            var email = value.ToLowerInvariant();
            var byEmail = await db.Users.Where(x => x.Email != null && x.Email.ToLower() == email).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            return byEmail ?? await db.PublicMembers.Where(x => x.Email.ToLower() == email).Select(x => (Guid?)x.Membership.UserId).FirstOrDefaultAsync(ct);
        }
        var cnic = NormalizeCnic(value);
        if (cnic is null) return null;
        return await db.Users.Where(x => x.Cnic == cnic).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct)
            ?? await db.PublicMembers.Where(x => x.Cnic == cnic).Select(x => (Guid?)x.Membership.UserId).FirstOrDefaultAsync(ct);
    }
}
