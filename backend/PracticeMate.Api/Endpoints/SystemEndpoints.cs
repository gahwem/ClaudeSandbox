using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PracticeMate.Api.Ai;
using PracticeMate.Api.Data;
using PracticeMate.Api.Pms;
using PracticeMate.Api.Privacy;

namespace PracticeMate.Api.Endpoints;

public sealed record PreviewRequest(string? Text, int? PatientId);
public sealed record SettingsRequest(string? PracticeName, string? AiProvider, string? ClaudeModel, string? ApiKey, bool? ClearApiKey, bool? MaskAllDates);

public static class SystemEndpoints
{
    private static object Dto(Appointment a) => new
    {
        a.Id, a.Start, a.DurationMinutes, a.Clinician, a.Type, a.Status, patient = a.Patient.Ref(),
    };

    private static object AuditDto(AiAuditEntry a, bool full) => new
    {
        a.Id, a.Timestamp, a.Purpose, a.Provider, a.Model, a.LeftDevice, a.Blocked, a.BlockReason, a.Success, a.Error,
        a.ReplacementCount, entityCounts = JsonSerializer.Deserialize<Dictionary<string, int>>(a.EntityCountsJson),
        a.InputTokens, a.OutputTokens, a.DurationMs,
        outboundText = full ? a.OutboundText : null,
        inboundText = full ? a.InboundText : null,
        outboundChars = a.OutboundText.Length,
    };

    public static void MapPracticeSystem(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/pms/status", async (AppDb db, IPracticeSystemConnector connector, SettingsService settings) => new
        {
            connector = connector.Name,
            lastSync = await settings.GetAsync(SettingKeys.LastPmsSync),
            patients = await db.Patients.CountAsync(),
            staff = await db.Staff.CountAsync(),
            appointments = await db.Appointments.CountAsync(),
        });

        app.MapPost("/api/pms/sync", async (PmsSyncService sync, CancellationToken ct) => await sync.SyncAsync(ct));

        app.MapGet("/api/staff", async (AppDb db) =>
            (await db.Staff.AsNoTracking().OrderBy(s => s.LastName).ToListAsync())
            .Select(s => new { s.Id, name = (s.Role == "GP" ? "Dr " : "") + s.FirstName + " " + s.LastName, s.Role }));

        app.MapGet("/api/patients", async (AppDb db, string? q) =>
        {
            var list = await db.Patients.AsNoTracking().OrderBy(p => p.LastName).ThenBy(p => p.FirstName).ToListAsync();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var needle = TextNorm.Normalize(q.Trim());
                list = list.Where(p => TextNorm.Normalize($"{p.FirstName} {p.LastName} {p.ExternalId} {p.DateOfBirth:dd.MM.yyyy}").Contains(needle)).ToList();
            }
            return list.Select(p => new
            {
                p.Id, p.ExternalId, p.FirstName, p.LastName, name = p.FullName, p.DateOfBirth, age = p.Age(), p.Sex, p.Phone, p.Email, p.RegisteredGp,
            });
        });

        app.MapGet("/api/patients/{id:int}", async (int id, AppDb db) =>
        {
            var p = await db.Patients.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p == null) return Results.NotFound();
            return Results.Ok(new
            {
                p.Id, p.ExternalId, p.FirstName, p.LastName, name = p.FullName, p.DateOfBirth, age = p.Age(), p.Sex, p.Address, p.Phone, p.Email,
                p.NationalId, p.RegisteredGp, p.LastSyncedAt,
                appointments = (await db.Appointments.AsNoTracking().Where(a => a.PatientId == id).OrderBy(a => a.Start).ToListAsync()).Select(Dto),
                messages = (await db.Inbox.AsNoTracking().Where(m => m.PatientId == id).OrderByDescending(m => m.ReceivedAt).ToListAsync())
                    .Select(m => new { m.Id, m.Subject, m.ReceivedAt, m.Status, m.Urgency, m.Channel }),
                tasks = (await db.Tasks.AsNoTracking().Where(t => t.PatientId == id).ToListAsync())
                    .Select(t => new { t.Id, t.Title, t.Status, t.DueDate }),
                letters = (await db.Letters.AsNoTracking().Where(l => l.PatientId == id).OrderByDescending(l => l.UpdatedAt).ToListAsync())
                    .Select(l => new { l.Id, l.Title, l.UpdatedAt }),
            });
        });

        app.MapGet("/api/appointments", async (AppDb db, DateOnly? date) =>
        {
            var day = (date ?? DateOnly.FromDateTime(DateTime.Today)).ToDateTime(TimeOnly.MinValue);
            var next = day.AddDays(1);
            return (await db.Appointments.Include(a => a.Patient).AsNoTracking()
                .Where(a => a.Start >= day && a.Start < next).OrderBy(a => a.Start).ToListAsync()).Select(Dto);
        });
    }

    public static void MapPrivacy(this IEndpointRouteBuilder app)
    {
        // Runs the exact pipeline used for AI calls, without calling any AI. Nothing is stored.
        app.MapPost("/api/privacy/preview", async (PreviewRequest req, AppDb db, PrivacyGateway gateway) =>
        {
            var text = req.Text ?? "";
            var patient = req.PatientId is { } pid ? await db.Patients.FindAsync(pid) : null;
            var session = (await gateway.CreateAnonymizerAsync()).CreateSession(patient is null ? [] : [patient.ToKnownPerson()]);
            var anonymized = session.Anonymize(text);
            var leak = session.LeakCheck(anonymized);
            return new
            {
                anonymized,
                replacements = session.Replacements,
                entityCounts = session.EntityCounts,
                leakCheck = leak,
                roundTripOk = session.Reidentify(anonymized) == text,
            };
        });

        app.MapGet("/api/audit", async (AppDb db, int? take) =>
            (await db.Audit.AsNoTracking().OrderByDescending(a => a.Id).Take(Math.Clamp(take ?? 100, 1, 500)).ToListAsync())
            .Select(a => AuditDto(a, false)));

        app.MapGet("/api/audit/{id:int}", async (int id, AppDb db) =>
            await db.Audit.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id) is { } a ? Results.Ok(AuditDto(a, true)) : Results.NotFound());

        app.MapGet("/api/privacy/summary", async (AppDb db, PrivacyGateway gateway) =>
        {
            var audit = await db.Audit.AsNoTracking().ToListAsync();
            var provider = await gateway.CurrentProviderAsync();
            return new
            {
                provider = provider.Key,
                providerIsRemote = provider.IsRemote,
                totalCalls = audit.Count,
                callsLeftDevice = audit.Count(a => a.LeftDevice && !a.Blocked),
                blocked = audit.Count(a => a.Blocked),
                identifiersMasked = audit.Sum(a => a.ReplacementCount),
            };
        });
    }

    public static void MapSettings(this IEndpointRouteBuilder app)
    {
        async Task<object> Read(SettingsService s) => new
        {
            practiceName = await s.GetAsync(SettingKeys.PracticeName) ?? "",
            aiProvider = await s.GetAsync(SettingKeys.AiProvider) ?? "demo",
            claudeModel = await s.GetAsync(SettingKeys.ClaudeModel) is { Length: > 0 } m ? m : ClaudeAiProvider.DefaultModel,
            apiKeySource = await s.ApiKeySourceAsync(),
            maskAllDates = await s.GetAsync(SettingKeys.MaskAllDates) == "true",
            providers = new object[]
            {
                new { key = "demo", name = "Offline demo (built-in rules)", remote = false,
                      description = "No AI model and no network. Simple rules produce example output so you can try every screen. Nothing leaves this computer." },
                new { key = "claude", name = "Claude API (Anthropic)", remote = true,
                      description = "Real AI answers. Only the anonymised text shown in the audit log is sent, over HTTPS, to api.anthropic.com." },
            },
            models = new[] { "claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5" },
        };

        app.MapGet("/api/settings", async (SettingsService s) => await Read(s));

        app.MapPut("/api/settings", async (SettingsRequest req, SettingsService s) =>
        {
            if (req.PracticeName != null) await s.SetAsync(SettingKeys.PracticeName, req.PracticeName.Trim());
            if (req.AiProvider is "demo" or "claude") await s.SetAsync(SettingKeys.AiProvider, req.AiProvider);
            if (req.ClaudeModel != null) await s.SetAsync(SettingKeys.ClaudeModel, req.ClaudeModel.Trim());
            if (req.MaskAllDates != null) await s.SetAsync(SettingKeys.MaskAllDates, req.MaskAllDates.Value ? "true" : "false");
            if (req.ClearApiKey == true) await s.SetApiKeyAsync(null);
            else if (!string.IsNullOrWhiteSpace(req.ApiKey)) await s.SetApiKeyAsync(req.ApiKey);
            return await Read(s);
        });

        app.MapPost("/api/settings/test", async (PrivacyGateway gateway, CancellationToken ct) =>
        {
            var result = await gateway.SendAsync(new GatewayRequest(AiPurposes.Test, Prompts.Test,
                [new AiMessage("user", "Connection test from the practice assistant.")], []), ct);
            return new { ok = true, provider = result.Provider, model = result.Model, reply = result.AnonymizedText.Trim() };
        });
    }

    public static void MapDashboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dashboard", async (AppDb db, PrivacyGateway gateway, SettingsService settings) =>
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var start = DateTime.Today;
            var end = start.AddDays(1);
            var inbox = await db.Inbox.Include(m => m.Patient).AsNoTracking().Where(m => m.Status != "Done").ToListAsync();
            var tasks = await db.Tasks.Include(t => t.Patient).AsNoTracking().Where(t => t.Status != "Done").ToListAsync();
            var audit = await db.Audit.AsNoTracking().ToListAsync();
            var provider = await gateway.CurrentProviderAsync();
            bool Urgent(InboxMessage m) => m.Urgency == "urgent" || m.RedFlags.Length > 0;

            return new
            {
                practiceName = await settings.GetAsync(SettingKeys.PracticeName) ?? "",
                today,
                inbox = new
                {
                    open = inbox.Count,
                    untriaged = inbox.Count(m => m.Status == "New"),
                    urgent = inbox.Count(Urgent),
                    attention = inbox.Where(Urgent).OrderBy(m => m.ReceivedAt).Take(5).Select(m => new
                    {
                        m.Id, m.Subject, m.SenderName, m.ReceivedAt, redFlags = Common.SplitFlags(m.RedFlags), patient = m.Patient.Ref(),
                    }),
                },
                tasks = new
                {
                    open = tasks.Count,
                    overdue = tasks.Count(t => t.DueDate < today),
                    dueToday = tasks.Count(t => t.DueDate == today),
                    next = tasks.Where(t => t.DueDate != null).OrderBy(t => t.DueDate).Take(5)
                        .Select(t => new { t.Id, t.Title, t.DueDate, t.Assignee, t.Priority, patient = t.Patient.Ref() }),
                },
                appointments = (await db.Appointments.Include(a => a.Patient).AsNoTracking()
                    .Where(a => a.Start >= start && a.Start < end).OrderBy(a => a.Start).ToListAsync()).Select(Dto),
                privacy = new
                {
                    provider = provider.Key,
                    providerIsRemote = provider.IsRemote,
                    aiCalls = audit.Count,
                    identifiersMasked = audit.Sum(a => a.ReplacementCount),
                    blocked = audit.Count(a => a.Blocked),
                },
            };
        });
    }
}
