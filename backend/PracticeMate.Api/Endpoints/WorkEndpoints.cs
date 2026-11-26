using System.Text;
using Microsoft.EntityFrameworkCore;
using PracticeMate.Api.Ai;
using PracticeMate.Api.Data;
using PracticeMate.Api.Privacy;

namespace PracticeMate.Api.Endpoints;

public sealed record TaskRequest(string? Title, string? Notes, DateOnly? DueDate, string? Assignee, string? Priority, string? Status,
    int? PatientId, int? SourceMessageId, bool? ClearDueDate);
public sealed record LetterDraftRequest(string? TemplateKey, int? PatientId, string? Instructions, string? SignedBy);
public sealed record LetterUpdateRequest(string? Title, string? Body);
public sealed record ChatTurn(string Role, string Content);
public sealed record ChatRequest(List<ChatTurn>? Messages, int? PatientId);

public static class WorkEndpoints
{
    private static object Dto(TaskItem t) => new
    {
        t.Id, t.Title, t.Notes, t.DueDate, t.Assignee, t.Priority, t.Status, t.SourceMessageId, t.CreatedAt,
        patient = t.Patient.Ref(),
    };

    private static object Dto(Letter l, bool full) => new
    {
        l.Id, l.Title, l.TemplateKey, l.Instructions, body = full ? l.Body : null, l.CreatedAt, l.UpdatedAt, l.AuditId,
        patient = l.Patient.Ref(),
    };

    public static void MapTasks(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/tasks");

        g.MapGet("", async (AppDb db) =>
            (await db.Tasks.Include(t => t.Patient).AsNoTracking().ToListAsync())
            .OrderBy(t => t.Status == "Done").ThenBy(t => t.DueDate ?? DateOnly.MaxValue).ThenByDescending(t => t.CreatedAt)
            .Select(Dto));

        g.MapPost("", async (TaskRequest req, AppDb db) =>
        {
            if (string.IsNullOrWhiteSpace(req.Title)) return Results.BadRequest(new { error = "A task needs a title." });
            var t = new TaskItem
            {
                Title = req.Title.Trim(),
                Notes = req.Notes ?? "",
                DueDate = req.DueDate,
                Assignee = req.Assignee ?? "",
                Priority = req.Priority is "Low" or "High" ? req.Priority : "Normal",
                Status = "Open",
                SourceMessageId = req.SourceMessageId,
                CreatedAt = DateTime.Now,
            };
            if (req.PatientId is { } pid) t.Patient = await db.Patients.FindAsync(pid);
            db.Tasks.Add(t);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(t));
        });

        g.MapPut("{id:int}", async (int id, TaskRequest req, AppDb db) =>
        {
            var t = await db.Tasks.Include(x => x.Patient).FirstOrDefaultAsync(x => x.Id == id);
            if (t == null) return Results.NotFound();
            if (!string.IsNullOrWhiteSpace(req.Title)) t.Title = req.Title.Trim();
            if (req.Notes != null) t.Notes = req.Notes;
            if (req.DueDate != null) t.DueDate = req.DueDate;
            if (req.ClearDueDate == true) t.DueDate = null;
            if (req.Assignee != null) t.Assignee = req.Assignee;
            if (req.Priority is "Low" or "Normal" or "High") t.Priority = req.Priority;
            if (req.Status is "Open" or "InProgress" or "Done") t.Status = req.Status;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(t));
        });

        g.MapDelete("{id:int}", async (int id, AppDb db) =>
        {
            var t = await db.Tasks.FindAsync(id);
            if (t == null) return Results.NotFound();
            db.Tasks.Remove(t);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    public static void MapLetters(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/letters");

        g.MapGet("templates", () => Prompts.LetterTemplates.Select(t => new { t.Key, t.Name, t.Description }));

        g.MapGet("", async (AppDb db) =>
            (await db.Letters.Include(l => l.Patient).AsNoTracking().OrderByDescending(l => l.UpdatedAt).ToListAsync()).Select(l => Dto(l, false)));

        g.MapGet("{id:int}", async (int id, AppDb db) =>
            await db.Letters.Include(l => l.Patient).AsNoTracking().FirstOrDefaultAsync(l => l.Id == id) is { } l
                ? Results.Ok(Dto(l, true)) : Results.NotFound());

        g.MapPost("draft", async (LetterDraftRequest req, AppDb db, PrivacyGateway gateway, SettingsService settings, CancellationToken ct) =>
        {
            var template = Prompts.LetterTemplates.FirstOrDefault(t => t.Key == req.TemplateKey);
            if (template == null) return Results.BadRequest(new { error = "Choose a letter template." });
            var patient = req.PatientId is { } pid ? await db.Patients.FindAsync([pid], ct) : null;
            var practice = await settings.GetAsync(SettingKeys.PracticeName) ?? "";

            var prompt = new StringBuilder("Draft a letter.\n\n");
            prompt.AppendLine($"Today: {DateTime.Today:d MMMM yyyy}");
            prompt.AppendLine($"Practice: {practice}");
            prompt.AppendLine($"Template: {template.Key} ({template.Name})");
            prompt.AppendLine($"Template guidance: {template.Guidance}");
            prompt.AppendLine(patient == null
                ? "Patient: none selected"
                : $"Patient: {patient.FullName} (age band {patient.AgeBand()}, registered with {patient.RegisteredGp})");
            prompt.AppendLine($"Signed by: {(string.IsNullOrWhiteSpace(req.SignedBy) ? "Practice administration" : req.SignedBy.Trim())}");
            prompt.AppendLine($"\nStaff instructions:\n<instructions>\n{(req.Instructions ?? "").Trim()}\n</instructions>");

            var focus = patient is null ? Array.Empty<KnownPerson>() : [patient.ToKnownPerson()];
            var result = await gateway.SendAsync(new GatewayRequest(AiPurposes.Letter, Prompts.Letter,
                [new AiMessage("user", prompt.ToString())], focus, Effort: "medium"), ct);

            var letter = new Letter
            {
                Title = patient == null ? template.Name : $"{template.Name} – {patient.FullName}",
                TemplateKey = template.Key,
                Patient = patient,
                Instructions = req.Instructions ?? "",
                Body = result.Reidentify(result.AnonymizedText).Trim(),
                AuditId = result.AuditId,
                CreatedAt = DateTime.Now,
                UpdatedAt = DateTime.Now,
            };
            db.Letters.Add(letter);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { letter = Dto(letter, true), privacy = result.ToPrivacyInfo() });
        });

        g.MapPut("{id:int}", async (int id, LetterUpdateRequest req, AppDb db) =>
        {
            var l = await db.Letters.Include(x => x.Patient).FirstOrDefaultAsync(x => x.Id == id);
            if (l == null) return Results.NotFound();
            if (!string.IsNullOrWhiteSpace(req.Title)) l.Title = req.Title.Trim();
            if (req.Body != null) l.Body = req.Body;
            l.UpdatedAt = DateTime.Now;
            await db.SaveChangesAsync();
            return Results.Ok(Dto(l, true));
        });

        g.MapDelete("{id:int}", async (int id, AppDb db) =>
        {
            var l = await db.Letters.FindAsync(id);
            if (l == null) return Results.NotFound();
            db.Letters.Remove(l);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });
    }

    public static void MapAssistant(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/assistant/chat", async (ChatRequest req, AppDb db, PrivacyGateway gateway, CancellationToken ct) =>
        {
            var turns = (req.Messages ?? []).Where(m => !string.IsNullOrWhiteSpace(m.Content)).ToList();
            if (turns.Count == 0 || turns[^1].Role != "user") return Results.BadRequest(new { error = "Type a message first." });

            var patient = req.PatientId is { } pid ? await db.Patients.FindAsync([pid], ct) : null;
            var system = Prompts.Chat;
            if (patient != null)
                system += $"\n\nThe staff member has selected a patient as context for this conversation: {patient.FullName}, age band {patient.AgeBand()}.";

            var focus = patient is null ? Array.Empty<KnownPerson>() : [patient.ToKnownPerson()];
            var result = await gateway.SendAsync(new GatewayRequest(AiPurposes.Chat, system,
                turns.Select(t => new AiMessage(t.Role == "assistant" ? "assistant" : "user", t.Content)).ToList(), focus), ct);

            return Results.Ok(new { reply = result.Reidentify(result.AnonymizedText).Trim(), privacy = result.ToPrivacyInfo() });
        });
    }
}
