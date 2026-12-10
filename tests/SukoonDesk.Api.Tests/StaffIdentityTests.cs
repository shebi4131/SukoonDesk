using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Security;

namespace SukoonDesk.Api.Tests;

public class StaffIdentityTests
{
    [Theory]
    [InlineData("35202-1234567-1", "3520212345671")]
    [InlineData(" 3520212345671 ", "3520212345671")]
    [InlineData("35202-123456-1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Cnic_must_have_13_digits(string? input, string? expected) =>
        Assert.Equal(expected, StaffIdentity.NormalizeCnic(input));

    [Fact]
    public async Task Staff_are_found_by_cnic_or_email()
    {
        using var t = await TestDb.CreateAsync();
        var staff = await t.Db.Users.SingleAsync(x => x.Email == "supervisor@test.local");
        staff.Cnic = "4210111111111";
        await t.Db.SaveChangesAsync();

        Assert.Equal(staff.Id, await StaffIdentity.FindUserIdAsync(t.Db, "42101-1111111-1"));
        Assert.Equal(staff.Id, await StaffIdentity.FindUserIdAsync(t.Db, "Supervisor@Test.local"));
        Assert.Null(await StaffIdentity.FindUserIdAsync(t.Db, "42101-0000000-1"));
    }

    [Fact]
    public async Task A_resident_cnic_finds_the_residents_account()
    {
        using var t = await TestDb.CreateAsync();
        var residentUser = await t.Db.Users.SingleAsync(x => x.Email == "resident@test.local");
        Assert.Equal(residentUser.Id, await StaffIdentity.FindUserIdAsync(t.Db, "35202-1234567-1"));
    }
}
