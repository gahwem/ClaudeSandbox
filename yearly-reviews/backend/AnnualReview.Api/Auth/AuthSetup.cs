using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace AnnualReview.Api.Auth;

/// <summary>
/// Three ways to know who is using the app, chosen with <c>Auth:Mode</c>:
/// <list type="bullet">
/// <item><b>Windows</b>: integrated Windows authentication (Kerberos/NTLM) against the on-premises AD. No login screen on domain PCs.</item>
/// <item><b>Oidc</b>: Microsoft Entra ID (Azure AD) single sign-on, for AD accounts synchronised to Entra.</item>
/// <item><b>Dev</b>: pick a person from the demo directory. Refused outside the Development environment unless explicitly allowed.</item>
/// </list>
/// In every mode the authenticated account is then matched to an <see cref="Data.Employee"/> from the directory sync.
/// </summary>
public static class AuthSetup
{
    public const string DevLoginClaim = "review_login";

    public static string Mode(IConfiguration config) => config["Auth:Mode"] ?? "Dev";

    public static void AddReviewAuth(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var mode = Mode(config);
        var services = builder.Services;

        switch (mode)
        {
            case "Windows":
                services.AddAuthentication(NegotiateDefaults.AuthenticationScheme).AddNegotiate();
                break;

            case "Oidc":
                services.AddAuthentication(o =>
                    {
                        o.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                        o.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
                    })
                    .AddCookie(o => ConfigureCookie(o, apiReturns401: true))
                    .AddOpenIdConnect(o =>
                    {
                        o.Authority = config["Auth:Oidc:Authority"]; // e.g. https://login.microsoftonline.com/{tenant-id}/v2.0
                        o.ClientId = config["Auth:Oidc:ClientId"];
                        o.ClientSecret = config["Auth:Oidc:ClientSecret"];
                        o.ResponseType = "code";
                        o.UsePkce = true;
                        o.MapInboundClaims = false;
                        o.Scope.Clear();
                        o.Scope.Add("openid");
                        o.Scope.Add("profile");
                        o.Scope.Add("email");
                        o.TokenValidationParameters.NameClaimType = config["Auth:Oidc:LoginClaim"] ?? "preferred_username";
                    });
                break;

            case "Dev":
                if (!builder.Environment.IsDevelopment() && config["Auth:AllowDevLogin"] != "true")
                    throw new InvalidOperationException(
                        "Auth:Mode is 'Dev' outside the Development environment. Use 'Windows' or 'Oidc', or set Auth:AllowDevLogin=true for a demo server.");
                services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                    .AddCookie(o => ConfigureCookie(o, apiReturns401: true));
                break;

            default:
                throw new InvalidOperationException($"Unknown Auth:Mode '{mode}'. Expected Windows, Oidc or Dev.");
        }

        services.AddAuthorization();
        services.AddScoped<CurrentUser>();
    }

    static void ConfigureCookie(CookieAuthenticationOptions o, bool apiReturns401)
    {
        o.Cookie.Name = "annualreview.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.SlidingExpiration = true;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        if (apiReturns401)
        {
            // The Vue app calls the API with fetch: answer 401/403 instead of redirecting to a login page.
            o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
        }
    }

    public static async Task SignInDevAsync(HttpContext http, string login)
    {
        var identity = new ClaimsIdentity([new Claim(DevLoginClaim, login), new Claim(ClaimTypes.Name, login)],
            CookieAuthenticationDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }

    /// <summary>
    /// Normalises whatever the authentication handler gives into a lookup key:
    /// "CDI\jdupont" → login "jdupont"; "jean.dupont@cdi.ch" → e-mail; "jdupont" → login.
    /// </summary>
    public static (string? Login, string? Email) AccountKey(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(DevLoginClaim) ?? user.Identity?.Name;
        if (string.IsNullOrWhiteSpace(raw)) return (null, null);
        raw = raw.Trim();
        var backslash = raw.LastIndexOf('\\');
        if (backslash >= 0) return (raw[(backslash + 1)..].ToLowerInvariant(), null);
        if (raw.Contains('@')) return (raw[..raw.IndexOf('@')].ToLowerInvariant(), raw.ToLowerInvariant());
        return (raw.ToLowerInvariant(), null);
    }
}
