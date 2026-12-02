using AnnualReview.Api.Auth;
using AnnualReview.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace AnnualReview.Api.Endpoints;

public static class AuthEndpoints
{
    public sealed record DevLoginInput(string Login);

    public static void MapAuth(this WebApplication app)
    {
        var mode = AuthSetup.Mode(app.Configuration);
        var auth = app.MapGroup("/api/auth").AllowAnonymous();

        auth.MapGet("/config", () => new { mode });

        // Oidc: the SPA sends the browser here when the API answers 401.
        auth.MapGet("/login", (string? returnUrl) =>
        {
            var target = returnUrl != null && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//") ? returnUrl : "/";
            return Results.Challenge(new AuthenticationProperties { RedirectUri = target });
        });

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            if (mode != "Windows") await http.SignOutAsync();
            return Results.NoContent();
        });

        if (mode == "Dev")
        {
            auth.MapGet("/dev-users", async (AppDb db) =>
            {
                var people = await db.Employees.Where(e => e.IsActive).OrderBy(e => e.DisplayName).ToListAsync();
                var managerIds = people.Where(e => e.ManagerId != null).Select(e => e.ManagerId!.Value).ToHashSet();
                return people.Select(e => new
                {
                    e.Login, e.DisplayName, e.Title, e.Department,
                    isManager = managerIds.Contains(e.Id),
                    e.IsHr,
                    manager = people.FirstOrDefault(m => m.Id == e.ManagerId)?.DisplayName,
                });
            });

            auth.MapPost("/dev-login", async (DevLoginInput input, AppDb db, HttpContext http) =>
            {
                var login = input.Login?.Trim().ToLowerInvariant() ?? "";
                if (!await db.Employees.AnyAsync(e => e.Login == login && e.IsActive))
                    throw new NotFoundException("Personne inconnue dans l'annuaire de démonstration.");
                await AuthSetup.SignInDevAsync(http, login);
                return Results.NoContent();
            });
        }

        app.MapGet("/api/me", async (CurrentUser current, AppDb db) =>
        {
            var me = await current.GetAsync();
            var reports = await db.Employees.CountAsync(e => e.ManagerId == me.Id && e.IsActive);
            return new { me.Id, me.Login, me.DisplayName, me.Title, me.Department, me.Email, me.IsHr, isManager = reports > 0, reports };
        }).RequireAuthorization();
    }
}
