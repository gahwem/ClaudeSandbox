using AnnualReview.Api.Auth;
using AnnualReview.Api.Data;
using AnnualReview.Api.Directory;
using AnnualReview.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AnnualReview.Api.Endpoints;

/// <summary>Campaign management and company-wide follow-up, for members of the HR group.</summary>
public static class HrEndpoints
{
    public sealed record CampaignInput(int Year, string? Title, DateOnly SelfDeadline, DateOnly ManagerDeadline, DateOnly MeetingDeadline);
    public sealed record StatusInput(CampaignStatus Status);

    static async Task<Employee> RequireHr(CurrentUser current)
    {
        var me = await current.GetAsync();
        if (!me.IsHr) throw new ForbiddenException("Réservé aux ressources humaines.");
        return me;
    }

    /// <summary>One review per active employee who has a manager. Returns how many were added.</summary>
    public static async Task<int> CreateMissingReviewsAsync(AppDb db, Campaign campaign)
    {
        var existing = await db.Reviews.Where(r => r.CampaignId == campaign.Id).Select(r => r.EmployeeId).ToListAsync();
        var people = await db.Employees.Where(e => e.IsActive && e.ManagerId != null && !existing.Contains(e.Id)).ToListAsync();
        foreach (var e in people)
            db.Reviews.Add(new Review { CampaignId = campaign.Id, EmployeeId = e.Id, ManagerId = e.ManagerId!.Value });
        await db.SaveChangesAsync();
        return people.Count;
    }

    public static void MapHr(this WebApplication app)
    {
        var hr = app.MapGroup("/api/hr").RequireAuthorization();

        hr.MapGet("/campaigns", async (CurrentUser current, AppDb db) =>
        {
            await RequireHr(current);
            var campaigns = await db.Campaigns.OrderByDescending(c => c.Year).ToListAsync();
            var counts = await db.Reviews.GroupBy(r => r.CampaignId).Select(g => new
            {
                CampaignId = g.Key,
                Total = g.Count(),
                SelfSubmitted = g.Count(r => r.SelfStatus == FormStatus.Submitted),
                ManagerSubmitted = g.Count(r => r.ManagerStatus == FormStatus.Submitted),
                MeetingsDone = g.Count(r => r.MeetingStatus == MeetingStatus.Completed),
                Signed = g.Count(r => r.EmployeeSignedAt != null && r.ManagerSignedAt != null),
            }).ToDictionaryAsync(x => x.CampaignId);
            return campaigns.Select(c => new
            {
                c.Id, c.Year, c.Title, c.Status, c.SelfDeadline, c.ManagerDeadline, c.MeetingDeadline,
                progress = counts.GetValueOrDefault(c.Id),
            });
        });

        hr.MapPost("/campaigns", async (CampaignInput input, CurrentUser current, AppDb db) =>
        {
            await RequireHr(current);
            if (input.Year < 2000 || input.Year > 2100) throw new ValidationException("Année invalide.");
            if (await db.Campaigns.AnyAsync(c => c.Year == input.Year)) throw new ConflictException($"Une campagne {input.Year} existe déjà.");
            if (!(input.SelfDeadline <= input.ManagerDeadline && input.ManagerDeadline <= input.MeetingDeadline))
                throw new ValidationException("Les échéances doivent se suivre : autoévaluation, évaluation manager, entretien.");
            var c = new Campaign
            {
                Year = input.Year,
                Title = string.IsNullOrWhiteSpace(input.Title) ? $"Entretiens annuels {input.Year}" : input.Title.Trim(),
                Status = CampaignStatus.Draft,
                SelfDeadline = input.SelfDeadline,
                ManagerDeadline = input.ManagerDeadline,
                MeetingDeadline = input.MeetingDeadline,
                CreatedAt = DateTime.UtcNow,
            };
            db.Campaigns.Add(c);
            await db.SaveChangesAsync();
            var created = await CreateMissingReviewsAsync(db, c);
            return Results.Ok(new { c.Id, reviews = created });
        });

        hr.MapPost("/campaigns/{id:int}/status", async (int id, StatusInput input, CurrentUser current, AppDb db) =>
        {
            await RequireHr(current);
            var c = await db.Campaigns.FindAsync(id) ?? throw new NotFoundException("Campagne introuvable.");
            c.Status = input.Status;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        // Newcomers since the campaign was created (after a directory sync).
        hr.MapPost("/campaigns/{id:int}/add-missing", async (int id, CurrentUser current, AppDb db) =>
        {
            await RequireHr(current);
            var c = await db.Campaigns.FindAsync(id) ?? throw new NotFoundException("Campagne introuvable.");
            return Results.Ok(new { added = await CreateMissingReviewsAsync(db, c) });
        });

        hr.MapGet("/campaigns/{id:int}/reviews", async (int id, CurrentUser current, AppDb db) =>
        {
            var me = await RequireHr(current);
            var reviews = await db.Reviews.Include(r => r.Campaign).Include(r => r.Employee).Include(r => r.Manager)
                .Where(r => r.CampaignId == id)
                .OrderBy(r => r.Employee.Department).ThenBy(r => r.Employee.DisplayName).ToListAsync();
            return reviews.Select(r => ReviewService.Header(r, ReviewPermissions.For(r, me)));
        });

        hr.MapGet("/directory", async (CurrentUser current, AppDb db, IDirectorySource source) =>
        {
            await RequireHr(current);
            var people = await db.Employees.OrderBy(e => e.Department).ThenBy(e => e.DisplayName).ToListAsync();
            var names = people.ToDictionary(e => e.Id, e => e.DisplayName);
            return new
            {
                source = source.Name,
                lastSync = people.Count == 0 ? (DateTime?)null : people.Max(e => e.SyncedAt),
                people = people.Select(e => new
                {
                    e.Id, e.Login, e.DisplayName, e.Email, e.Title, e.Department, e.IsActive, e.IsHr,
                    manager = e.ManagerId == null ? null : names.GetValueOrDefault(e.ManagerId.Value),
                }),
            };
        });

        hr.MapPost("/directory/sync", async (CurrentUser current, DirectorySync sync, CancellationToken ct) =>
        {
            await RequireHr(current);
            return await sync.RunAsync(ct);
        });
    }
}
