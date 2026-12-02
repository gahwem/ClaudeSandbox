using System.Text.Json.Serialization;
using AnnualReview.Api.Auth;
using AnnualReview.Api.Data;
using AnnualReview.Api.Directory;
using AnnualReview.Api.Domain;
using AnnualReview.Api.Endpoints;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")) && builder.Configuration["urls"] == null)
    builder.WebHost.UseUrls("http://127.0.0.1:5090");

var dataDir = Path.GetFullPath(builder.Configuration["App:DataDir"] ?? Path.Combine(builder.Environment.ContentRootPath, "data"));
System.IO.Directory.CreateDirectory(dataDir);
var connectionString = builder.Configuration.GetConnectionString("Reviews") ?? $"Data Source={Path.Combine(dataDir, "reviews.db")}";
builder.Services.AddDbContext<AppDb>(o => o.UseSqlite(connectionString));

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddHttpContextAccessor();
builder.AddReviewAuth();

var directorySource = builder.Configuration["Directory:Source"] ?? "Demo";
if (directorySource == "Ldap")
{
    builder.Services.AddSingleton<IDirectorySource, LdapDirectorySource>();
    builder.Services.AddHostedService<DirectorySyncJob>();
}
else builder.Services.AddSingleton<IDirectorySource, DemoDirectorySource>();

builder.Services.AddScoped<DirectorySync>();
builder.Services.AddScoped<ReviewService>();

var app = builder.Build();

app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, body) = error switch
    {
        AppException e => (e.Status, (object)new { error = e.Message, details = e.Details }),
        BadHttpRequestException e => (StatusCodes.Status400BadRequest, new { error = "Requête invalide : " + e.Message, details = (object?)null }),
        _ => (StatusCodes.Status500InternalServerError, new { error = "Erreur inattendue sur le serveur.", details = (object?)null }),
    };
    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(body);
}));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    await db.Database.EnsureCreatedAsync();
    try
    {
        await scope.ServiceProvider.GetRequiredService<DirectorySync>().RunAsync(CancellationToken.None);
    }
    catch (Exception e) when (directorySource == "Ldap")
    {
        // Keep serving with the last synchronised copy if AD is unreachable at startup.
        app.Logger.LogError(e, "Directory sync failed at startup; using the existing employee table.");
    }
    if (directorySource != "Ldap")
        await DemoSeed.SeedAsync(db, builder.Configuration.GetValue("Demo:Year", DateTime.Today.Year));
}

// CSRF guard. With Windows authentication the browser authenticates any request automatically, including a form
// posted from another site. A custom header cannot be sent cross-site without a CORS preflight, which we never allow.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api")
        && !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method)
        && context.Request.Headers["X-Requested-With"] != "fetch")
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new { error = "En-tête X-Requested-With manquant." });
        return;
    }
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", () => new { ok = true }).AllowAnonymous();
app.MapAuth();
app.MapReviews();
app.MapHr();

app.MapFallback("/api/{**rest}", () => Results.NotFound(new { error = "Route inconnue." })).AllowAnonymous();
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();

public partial class Program;
