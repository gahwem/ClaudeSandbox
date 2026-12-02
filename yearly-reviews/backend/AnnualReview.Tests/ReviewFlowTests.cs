using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AnnualReview.Tests;

/// <summary>A full review, end to end through the HTTP API, with the demo directory and dev login.</summary>
public sealed class ReviewFlowTests : IClassFixture<ReviewFlowTests.AppFactory>
{
    public sealed class AppFactory : WebApplicationFactory<Program>
    {
        readonly string dataDir = Path.Combine(Path.GetTempPath(), "annualreview-tests-" + Guid.NewGuid().ToString("N"));

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("App:DataDir", dataDir);
            builder.UseSetting("Demo:Year", "2026");
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            try { System.IO.Directory.Delete(dataDir, true); } catch { /* best effort */ }
        }
    }

    readonly AppFactory factory;
    public ReviewFlowTests(AppFactory factory) => this.factory = factory;

    async Task<HttpClient> As(string login)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        client.DefaultRequestHeaders.Add("X-Requested-With", "fetch");
        var res = await client.PostAsJsonAsync("/api/auth/dev-login", new { login });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        return client;
    }

    static async Task<JsonElement> Json(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }

    static object[] FillAll(JsonElement form, int rating) =>
        form.GetProperty("sections").EnumerateArray()
            .SelectMany(s => s.GetProperty("items").EnumerateArray())
            .Select(i => i.GetProperty("kind").GetString() == "Rating"
                ? (object)new { key = i.GetProperty("key").GetString(), rating, text = "" }
                : new { key = i.GetProperty("key").GetString(), rating = (int?)null, text = "Réponse de test" })
            .ToArray();

    [Fact]
    public async Task Complete_review_from_self_evaluation_to_signatures()
    {
        var employee = await As("ecurchod");
        var manager = await As("mfavre");
        var stranger = await As("kperrin");

        // Anonymous calls are refused.
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync("/api/me")).StatusCode);

        var home = await Json(await employee.GetAsync("/api/home"));
        var id = home.GetProperty("myReview").GetProperty("id").GetInt32();
        Assert.Equal("NotStarted", home.GetProperty("myReview").GetProperty("selfStatus").GetString());

        // Self-evaluation: partial save, refused submit, full save, submit.
        var form = await Json(await employee.GetAsync($"/api/reviews/{id}/form/self"));
        Assert.True(form.GetProperty("editable").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await employee.PutAsJsonAsync($"/api/reviews/{id}/form/self/answers", new[] { new { key = "skill.quality", rating = 4, text = "" } })).StatusCode);
        var refused = await employee.PostAsync($"/api/reviews/{id}/form/self/submit", null);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("missing", await refused.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await employee.PutAsJsonAsync($"/api/reviews/{id}/form/self/answers", FillAll(form, 4))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await employee.PostAsync($"/api/reviews/{id}/form/self/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await employee.PutAsJsonAsync($"/api/reviews/{id}/form/self/answers", FillAll(form, 1))).StatusCode);

        // Before the meeting, neither side sees the other.
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync($"/api/reviews/{id}/form/manager")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync($"/api/reviews/{id}/form/self")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stranger.GetAsync($"/api/reviews/{id}")).StatusCode);

        var team = await Json(await manager.GetAsync("/api/team"));
        Assert.Contains(team.GetProperty("reviews").EnumerateArray(), r => r.GetProperty("id").GetInt32() == id);

        var managerForm = await Json(await manager.GetAsync($"/api/reviews/{id}/form/manager"));
        var skills = managerForm.GetProperty("sections").EnumerateArray().First(s => s.GetProperty("key").GetString() == "skills");
        Assert.Equal("La qualité du travail d'Elodie", skills.GetProperty("items")[0].GetProperty("question").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"/api/reviews/{id}/meeting/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/reviews/{id}/form/manager/answers", FillAll(managerForm, 2))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"/api/reviews/{id}/form/manager/submit", null)).StatusCode);

        // Meeting: only the manager starts and edits it; the employee follows it.
        Assert.Equal(HttpStatusCode.Conflict, (await employee.PostAsync($"/api/reviews/{id}/meeting/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"/api/reviews/{id}/meeting/start", null)).StatusCode);

        var meeting = await Json(await employee.GetAsync($"/api/reviews/{id}/meeting"));
        var steps = meeting.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("key").GetString()).ToList();
        Assert.Equal(["opening", "objectives", "skills", "wellbeing", "development", "next", "conclusion"], steps);
        var skill = meeting.GetProperty("steps")[2].GetProperty("items")[0];
        Assert.Equal("Major", skill.GetProperty("alignment").GetString());
        Assert.Equal(2, skill.GetProperty("gap").GetInt32());
        Assert.True(meeting.GetProperty("stats").GetProperty("major").GetInt32() >= 6);

        Assert.Equal(HttpStatusCode.Conflict, (await employee.PutAsJsonAsync($"/api/reviews/{id}/meeting/items", new { key = "skill.quality", rating = 3, text = "x", discussed = true, checkedPrompts = Array.Empty<int>() })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/reviews/{id}/meeting/items", new { key = "skill.quality", rating = 3, text = "Exemples discutés", discussed = true, checkedPrompts = new[] { 0, 2 } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/reviews/{id}/meeting/items", new { key = "meeting.opening", rating = (int?)null, text = "Bonne ambiance", discussed = true, checkedPrompts = new[] { 1 } })).StatusCode);

        var completeRefused = await manager.PostAsync($"/api/reviews/{id}/meeting/complete", null);
        Assert.Equal(HttpStatusCode.BadRequest, completeRefused.StatusCode);

        var objective = await Json(await manager.PostAsJsonAsync($"/api/reviews/{id}/meeting/objectives", new { title = "Automatiser la recette", successMeasure = "Avant juin" }));
        Assert.Equal("Automatiser la recette", objective.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/reviews/{id}/meeting/items", new { key = "overall.rating", rating = 3, text = "", discussed = true, checkedPrompts = Array.Empty<int>() })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PutAsJsonAsync($"/api/reviews/{id}/meeting/summary", new { text = "Bonne année, écarts compris." })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"/api/reviews/{id}/meeting/complete", null)).StatusCode);

        meeting = await Json(await employee.GetAsync($"/api/reviews/{id}/meeting"));
        var agreed = meeting.GetProperty("steps")[2].GetProperty("items").EnumerateArray().First(i => i.GetProperty("key").GetString() == "skill.quality").GetProperty("meeting");
        Assert.Equal(3, agreed.GetProperty("rating").GetInt32());
        Assert.Equal([0, 2], agreed.GetProperty("checkedPrompts").EnumerateArray().Select(x => x.GetInt32()));
        Assert.Single(meeting.GetProperty("nextObjectives").EnumerateArray());

        // Signatures; once signed the manager can no longer reopen.
        Assert.Equal(HttpStatusCode.NoContent, (await employee.PostAsJsonAsync($"/api/reviews/{id}/sign", new { text = "D'accord avec la synthèse." })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsJsonAsync($"/api/reviews/{id}/sign", new { text = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsync($"/api/reviews/{id}/meeting/reopen", null)).StatusCode);

        var header = await Json(await employee.GetAsync($"/api/reviews/{id}"));
        Assert.Equal("Completed", header.GetProperty("meetingStatus").GetString());
        Assert.NotEqual(JsonValueKind.Null, header.GetProperty("employeeSignedAt").ValueKind);
    }

    [Fact]
    public async Task Requests_without_the_csrf_header_are_refused()
    {
        var client = await As("ajaquet");
        client.DefaultRequestHeaders.Remove("X-Requested-With");
        var res = await client.PostAsync("/api/reviews/1/form/self/submit", null);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
    }

    [Fact]
    public async Task Hr_follows_progress_but_others_cannot()
    {
        var hr = await As("nberset");
        var campaigns = await Json(await hr.GetAsync("/api/hr/campaigns"));
        var campaign = campaigns[0];
        Assert.Equal(2026, campaign.GetProperty("year").GetInt32());
        Assert.True(campaign.GetProperty("progress").GetProperty("total").GetInt32() >= 10);

        var reviews = await Json(await hr.GetAsync($"/api/hr/campaigns/{campaign.GetProperty("id").GetInt32()}/reviews"));
        Assert.True(reviews.GetArrayLength() >= 10);

        var employee = await As("tbonvin");
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/hr/campaigns")).StatusCode);
    }
}
