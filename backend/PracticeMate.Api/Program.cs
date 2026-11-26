using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using PracticeMate.Api.Ai;
using PracticeMate.Api.Data;
using PracticeMate.Api.Endpoints;
using PracticeMate.Api.Pms;
using PracticeMate.Api.Privacy;

var builder = WebApplication.CreateBuilder(args);

// Local-first: unless explicitly overridden, listen on the loopback interface only.
if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")) && builder.Configuration["urls"] == null)
    builder.WebHost.UseUrls("http://127.0.0.1:5080");

var dataDir = Path.GetFullPath(builder.Configuration["PracticeMate:DataDir"] ?? Path.Combine(builder.Environment.ContentRootPath, "data"));
Directory.CreateDirectory(dataDir);

builder.Services.AddDbContext<AppDb>(o => o.UseSqlite($"Data Source={Path.Combine(dataDir, "practicemate.db")}"));
builder.Services.AddDataProtection()
    .SetApplicationName("PracticeMate")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));

builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<PatientMatcher>();
builder.Services.AddScoped<PrivacyGateway>();
builder.Services.AddScoped<PmsSyncService>();
builder.Services.AddScoped<IAiProvider, DemoAiProvider>();
builder.Services.AddScoped<IAiProvider, ClaudeAiProvider>();
// Swap this registration to connect a real practice system.
builder.Services.AddSingleton<IPracticeSystemConnector, DemoFileConnector>();

var app = builder.Build();

// Uniform JSON errors; privacy blocks and provider failures get their own status codes.
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, body) = error switch
    {
        PrivacyBlockedException e => (StatusCodes.Status422UnprocessableEntity, (object)new { error = e.Message, kind = "privacy-blocked", problems = e.Problems }),
        AiProviderException e => (StatusCodes.Status502BadGateway, new { error = e.Message, kind = "ai-provider" }),
        BadHttpRequestException e => (StatusCodes.Status400BadRequest, new { error = e.Message, kind = "bad-request" }),
        _ => (StatusCodes.Status500InternalServerError, new { error = "Something went wrong on the local server. See the server log for details.", kind = "server" }),
    };
    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(body);
}));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    await db.Database.EnsureCreatedAsync();
    await scope.ServiceProvider.GetRequiredService<PmsSyncService>().SyncAsync(CancellationToken.None);
    await DemoSeed.SeedAsync(db, scope.ServiceProvider.GetRequiredService<PatientMatcher>(), scope.ServiceProvider.GetRequiredService<SettingsService>());
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => new { ok = true });
app.MapDashboard();
app.MapInbox();
app.MapTasks();
app.MapLetters();
app.MapAssistant();
app.MapPracticeSystem();
app.MapPrivacy();
app.MapSettings();

app.MapFallback("/api/{**rest}", () => Results.NotFound(new { error = "Unknown API route." }));
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
