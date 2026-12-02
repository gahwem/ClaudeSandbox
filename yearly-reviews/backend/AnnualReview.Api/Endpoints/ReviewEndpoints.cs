using AnnualReview.Api.Auth;
using AnnualReview.Api.Data;
using AnnualReview.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace AnnualReview.Api.Endpoints;

public static class ReviewEndpoints
{
    public sealed record TextInput(string? Text);
    public sealed record ReopenInput(string Target);

    static Side ParseSide(string side) => side switch
    {
        "self" => Side.Self,
        "manager" => Side.Manager,
        _ => throw new ValidationException("Côté inconnu : self ou manager."),
    };

    /// <summary>The campaign shown by default: the open one with the latest year, otherwise the latest.</summary>
    public static async Task<Campaign?> CurrentCampaignAsync(AppDb db) =>
        await db.Campaigns.Where(c => c.Status == CampaignStatus.Open).OrderByDescending(c => c.Year).FirstOrDefaultAsync()
        ?? await db.Campaigns.Where(c => c.Status != CampaignStatus.Draft).OrderByDescending(c => c.Year).FirstOrDefaultAsync();

    public static void MapReviews(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        api.MapGet("/meta", () => new
        {
            scales = ReviewTemplate.Scales.Values.Select(s => new { s.Key, s.Labels }),
        });

        // Landing page: my own review + a summary of my team.
        api.MapGet("/home", async (CurrentUser current, AppDb db) =>
        {
            var me = await current.GetAsync();
            var campaign = await CurrentCampaignAsync(db);
            if (campaign == null) return Results.Ok(new { campaign = (object?)null, myReview = (object?)null, team = (object?)null });

            var mine = await db.Reviews.Include(r => r.Campaign).Include(r => r.Employee).Include(r => r.Manager)
                .FirstOrDefaultAsync(r => r.CampaignId == campaign.Id && r.EmployeeId == me.Id);
            var team = await db.Reviews.Where(r => r.CampaignId == campaign.Id && r.ManagerId == me.Id)
                .Select(r => new { r.SelfStatus, r.ManagerStatus, r.MeetingStatus, r.EmployeeSignedAt, r.ManagerSignedAt }).ToListAsync();

            return Results.Ok(new
            {
                campaign = new { campaign.Id, campaign.Year, campaign.Title, campaign.Status, campaign.SelfDeadline, campaign.ManagerDeadline, campaign.MeetingDeadline },
                myReview = mine == null ? null : ReviewService.Header(mine, ReviewPermissions.For(mine, me)),
                team = team.Count == 0 ? null : new
                {
                    total = team.Count,
                    selfSubmitted = team.Count(t => t.SelfStatus == FormStatus.Submitted),
                    managerSubmitted = team.Count(t => t.ManagerStatus == FormStatus.Submitted),
                    meetingsDone = team.Count(t => t.MeetingStatus == MeetingStatus.Completed),
                    signed = team.Count(t => t.EmployeeSignedAt != null && t.ManagerSignedAt != null),
                },
            });
        });

        // The reviews I conduct as a manager.
        api.MapGet("/team", async (int? campaignId, CurrentUser current, AppDb db) =>
        {
            var me = await current.GetAsync();
            var campaign = campaignId != null ? await db.Campaigns.FindAsync(campaignId.Value) : await CurrentCampaignAsync(db);
            if (campaign == null) return Results.Ok(new { campaign = (object?)null, reviews = Array.Empty<object>() });
            var reviews = await db.Reviews.Include(r => r.Campaign).Include(r => r.Employee).Include(r => r.Manager)
                .Where(r => r.CampaignId == campaign.Id && r.ManagerId == me.Id)
                .OrderBy(r => r.Employee.DisplayName).ToListAsync();
            return Results.Ok(new
            {
                campaign = new { campaign.Id, campaign.Year, campaign.Title, campaign.Status },
                reviews = reviews.Select(r => ReviewService.Header(r, ReviewPermissions.For(r, me))),
            });
        });

        api.MapGet("/reviews/{id:int}", async (int id, CurrentUser current, ReviewService svc) =>
        {
            var me = await current.GetAsync();
            var r = await svc.LoadAsync(id, withAnswers: false);
            return ReviewService.Header(r, ReviewService.Access(r, me));
        });

        // Self-evaluation (side = self) or manager evaluation (side = manager).
        api.MapGet("/reviews/{id:int}/form/{side}", async (int id, string side, CurrentUser current, ReviewService svc) =>
            await svc.GetFormAsync(id, ParseSide(side), await current.GetAsync()));

        api.MapPut("/reviews/{id:int}/form/{side}/answers", async (int id, string side, List<AnswerInput> answers, CurrentUser current, ReviewService svc) =>
        {
            await svc.SaveAnswersAsync(id, ParseSide(side), await current.GetAsync(), answers);
            return Results.NoContent();
        });

        api.MapPost("/reviews/{id:int}/form/{side}/submit", async (int id, string side, CurrentUser current, ReviewService svc) =>
        {
            await svc.SubmitAsync(id, ParseSide(side), await current.GetAsync());
            return Results.NoContent();
        });

        // Meeting mode.
        api.MapPost("/reviews/{id:int}/meeting/start", async (int id, CurrentUser current, ReviewService svc) =>
        {
            await svc.StartMeetingAsync(id, await current.GetAsync());
            return Results.NoContent();
        });

        api.MapGet("/reviews/{id:int}/meeting", async (int id, CurrentUser current, ReviewService svc) =>
            await svc.GetMeetingAsync(id, await current.GetAsync()));

        api.MapPut("/reviews/{id:int}/meeting/items", async (int id, MeetingItemInput input, CurrentUser current, ReviewService svc) =>
        {
            await svc.UpdateMeetingItemAsync(id, await current.GetAsync(), input);
            return Results.NoContent();
        });

        api.MapPut("/reviews/{id:int}/meeting/summary", async (int id, TextInput input, CurrentUser current, ReviewService svc) =>
        {
            await svc.UpdateSummaryAsync(id, await current.GetAsync(), input.Text ?? "");
            return Results.NoContent();
        });

        api.MapPost("/reviews/{id:int}/meeting/objectives", async (int id, ObjectiveInput input, CurrentUser current, ReviewService svc) =>
            await svc.AddObjectiveAsync(id, await current.GetAsync(), input));

        api.MapPut("/reviews/{id:int}/meeting/objectives/{objectiveId:int}", async (int id, int objectiveId, ObjectiveInput input, CurrentUser current, ReviewService svc) =>
        {
            await svc.UpdateObjectiveAsync(id, objectiveId, await current.GetAsync(), input);
            return Results.NoContent();
        });

        api.MapDelete("/reviews/{id:int}/meeting/objectives/{objectiveId:int}", async (int id, int objectiveId, CurrentUser current, ReviewService svc) =>
        {
            await svc.UpdateObjectiveAsync(id, objectiveId, await current.GetAsync(), null);
            return Results.NoContent();
        });

        api.MapPost("/reviews/{id:int}/meeting/complete", async (int id, CurrentUser current, ReviewService svc) =>
        {
            await svc.CompleteMeetingAsync(id, await current.GetAsync());
            return Results.NoContent();
        });

        api.MapPost("/reviews/{id:int}/meeting/reopen", async (int id, CurrentUser current, ReviewService svc) =>
        {
            await svc.ReopenMeetingAsync(id, await current.GetAsync());
            return Results.NoContent();
        });

        api.MapPost("/reviews/{id:int}/sign", async (int id, TextInput input, CurrentUser current, ReviewService svc) =>
        {
            await svc.SignAsync(id, await current.GetAsync(), input.Text);
            return Results.NoContent();
        });

        api.MapPost("/reviews/{id:int}/reopen", async (int id, ReopenInput input, CurrentUser current, ReviewService svc) =>
        {
            await svc.ReopenAsHrAsync(id, await current.GetAsync(), input.Target);
            return Results.NoContent();
        });
    }
}
