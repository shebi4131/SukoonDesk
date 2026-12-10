using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SukoonDesk.Api.Domain;
using SukoonDesk.Api.Security;

namespace SukoonDesk.Api.Tests;

public class SessionAreaTests
{
    private static DefaultHttpContext Context(string? area = null, string? cookie = null)
    {
        var http = new DefaultHttpContext();
        if (area is not null) http.Request.Headers[SessionArea.Header] = area;
        if (cookie is not null) http.Request.Headers.Cookie = cookie;
        return http;
    }

    [Fact]
    public void Platform_requests_use_their_own_session_cookie()
    {
        var manager = new AreaCookieManager();
        var platform = Context("platform");
        manager.AppendResponseCookie(platform, SessionArea.SocietyCookie, "p", new CookieOptions());
        Assert.Contains("sukoondesk.platform=p", platform.Response.Headers.SetCookie.ToString());

        var society = Context();
        manager.AppendResponseCookie(society, SessionArea.SocietyCookie, "s", new CookieOptions());
        Assert.Contains("sukoondesk.session=s", society.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public void Each_area_reads_only_its_own_cookie()
    {
        var manager = new AreaCookieManager();
        const string both = "sukoondesk.session=society; sukoondesk.platform=platform";
        Assert.Equal("platform", manager.GetRequestCookie(Context("platform", both), SessionArea.SocietyCookie));
        Assert.Equal("society", manager.GetRequestCookie(Context(null, both), SessionArea.SocietyCookie));
    }

    [Fact]
    public void Signing_out_of_one_area_leaves_the_other()
    {
        var manager = new AreaCookieManager();
        var platform = Context("platform");
        manager.DeleteCookie(platform, SessionArea.SocietyCookie, new CookieOptions());
        var header = platform.Response.Headers.SetCookie.ToString();
        Assert.Contains("sukoondesk.platform=", header);
        Assert.DoesNotContain("sukoondesk.session=", header);
    }

    [Fact]
    public void Links_the_browser_loads_can_name_the_platform_area()
    {
        var http = Context(null, "sukoondesk.session=society; sukoondesk.platform=platform");
        http.Request.QueryString = new QueryString("?area=platform");
        Assert.Equal("platform", new AreaCookieManager().GetRequestCookie(http, SessionArea.SocietyCookie));
    }

    [Fact]
    public void Server_can_force_the_society_area()
    {
        var http = Context("platform");
        SessionArea.Use(http, SessionArea.Society);
        new AreaCookieManager().AppendResponseCookie(http, SessionArea.SocietyCookie, "s", new CookieOptions());
        Assert.Contains("sukoondesk.session=s", http.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task Opening_a_society_gives_the_platform_admin_one_hidden_admin_membership()
    {
        using var t = await TestDb.CreateAsync();
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "root@x.test", Email = "root@x.test", NormalizedEmail = "ROOT@X.TEST", DisplayName = "Root" };
        t.Db.Users.Add(user);
        await t.Db.SaveChangesAsync();

        var first = await SupportAccess.EnsureMembershipAsync(t.Db, user.Id, t.Seed.TenantId, default);
        var second = await SupportAccess.EnsureMembershipAsync(t.Db, user.Id, t.Seed.TenantId, default);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(MembershipStatus.Active, first.Status);
        Assert.True((await t.Db.Users.SingleAsync(x => x.Id == user.Id)).IsPlatformAdmin);
        Assert.Contains(await t.Db.MembershipRoles.Where(x => x.MembershipId == first.Id).Select(x => x.Role.Name).ToListAsync(), x => x == "Society Administrator");
        Assert.DoesNotContain(await SupportAccess.WithoutPlatformAdmins(t.Db.TenantMemberships.Where(x => x.TenantId == t.Seed.TenantId)).Select(x => x.Id).ToListAsync(), x => x == first.Id);
    }
}
