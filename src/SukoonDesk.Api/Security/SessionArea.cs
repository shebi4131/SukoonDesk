using Microsoft.AspNetCore.Authentication.Cookies;

namespace SukoonDesk.Api.Security;

/// <summary>
/// The platform console and a society workspace keep separate sign-in cookies, so one browser can be signed in to
/// both and signing out of one leaves the other. The web app names its area in a request header (or an area query value on links the browser loads itself); the header only
/// chooses which of the browser's own cookies is read or written.
/// </summary>
public static class SessionArea
{
    public const string Header = "X-SukoonDesk-Area";
    public const string Platform = "platform";
    public const string Society = "society";
    public const string SocietyCookie = "sukoondesk.session";
    public const string PlatformCookie = "sukoondesk.platform";
    private const string ItemKey = "sukoondesk.area";

    public static string Of(HttpContext http) =>
        http.Items[ItemKey] as string
        ?? (string.Equals(http.Request.Headers[Header].ToString(), Platform, StringComparison.OrdinalIgnoreCase)
            || string.Equals(http.Request.Query["area"].ToString(), Platform, StringComparison.OrdinalIgnoreCase) ? Platform : Society);

    /// <summary>Makes the rest of this request use the given area, whatever the header says.</summary>
    public static void Use(HttpContext http, string area) => http.Items[ItemKey] = area;

    public static string CookieFor(HttpContext http, string key) =>
        Of(http) == Platform && key.StartsWith(SocietyCookie, StringComparison.Ordinal)
            ? PlatformCookie + key[SocietyCookie.Length..]
            : key;
}

public sealed class AreaCookieManager : ICookieManager
{
    private readonly ChunkingCookieManager inner = new();

    public string? GetRequestCookie(HttpContext context, string key) => inner.GetRequestCookie(context, SessionArea.CookieFor(context, key));

    public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options) =>
        inner.AppendResponseCookie(context, SessionArea.CookieFor(context, key), value, options);

    public void DeleteCookie(HttpContext context, string key, CookieOptions options) =>
        inner.DeleteCookie(context, SessionArea.CookieFor(context, key), options);
}
