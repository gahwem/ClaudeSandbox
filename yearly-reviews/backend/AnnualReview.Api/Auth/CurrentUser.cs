using AnnualReview.Api.Data;
using AnnualReview.Api.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace AnnualReview.Api.Auth;

/// <summary>The employee behind the current request, resolved once per request.</summary>
public sealed class CurrentUser(IHttpContextAccessor http, AppDb db)
{
    Employee? cached;

    public async Task<Employee> GetAsync()
    {
        if (cached != null) return cached;
        var principal = http.HttpContext?.User;
        if (principal?.Identity?.IsAuthenticated != true)
            throw new UnauthorizedException();

        var (login, email) = AuthSetup.AccountKey(principal);
        Employee? employee = null;
        if (email != null)
            employee = await db.Employees.FirstOrDefaultAsync(e => e.Email.ToLower() == email);
        if (employee == null && login != null)
            employee = await db.Employees.FirstOrDefaultAsync(e => e.Login == login);

        if (employee == null || !employee.IsActive)
            throw new ForbiddenException(
                $"Le compte « {principal.Identity?.Name} » est authentifié mais ne figure pas (ou plus) dans l'annuaire synchronisé. Contactez les RH.");

        return cached = employee;
    }
}
