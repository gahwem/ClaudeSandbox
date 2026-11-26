using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PracticeMate.Api.Ai;
using PracticeMate.Api.Data;
using PracticeMate.Api.Privacy;

namespace PracticeMate.Api.Endpoints;

public sealed record NewMessageRequest(string? Channel, string? SenderName, string? SenderContact, string? Subject, string? Body);
public sealed record UpdateMessageRequest(string? DraftReply, string? Status, int? PatientId, bool? ClearPatient);
public sealed record SuggestedTask(string Title, string AssigneeRole, int DueInDays);

public static class InboxEndpoints
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static object Dto(InboxMessage m, bool full) => new
    {
        m.Id,
        m.ReceivedAt,
        m.Channel,
        m.SenderName,
        m.SenderContact,
        m.Subject,
        body = full ? m.Body : null,
        preview = m.Body.Length > 140 ? m.Body[..140].ReplaceLineEndings(" ") + "…" : m.Body.ReplaceLineEndings(" "),
        m.Status,
        redFlags = Common.SplitFlags(m.RedFlags),
        m.Category,
        m.Urgency,
        m.Summary,
        m.SuggestedAction,
        m.NeedsClinician,
        m.DraftReply,
        suggestedTasks = m.SuggestedTasksJson == null ? [] : JsonSerializer.Deserialize<List<SuggestedTask>>(m.SuggestedTasksJson, Web),
        m.TriagedAt,
        m.AuditId,
        patient = m.Patient.Ref(),
    };

    public static void MapInbox(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/inbox");

        g.MapGet("", async (AppDb db, string? status) =>
        {
            var q = db.Inbox.Include(m => m.Patient).AsNoTracking();
            if (!string.IsNullOrEmpty(status)) q = q.Where(m => m.Status == status);
            var list = await q.OrderByDescending(m => m.ReceivedAt).ToListAsync();
            return list.Select(m => Dto(m, false));
        });

        g.MapGet("{id:int}", async (int id, AppDb db) =>
            await db.Inbox.Include(m => m.Patient).AsNoTracking().FirstOrDefaultAsync(m => m.Id == id) is { } m
                ? Results.Ok(Dto(m, true)) : Results.NotFound());

        g.MapPost("", async (NewMessageRequest req, AppDb db, PatientMatcher matcher) =>
        {
            if (string.IsNullOrWhiteSpace(req.Body)) return Results.BadRequest(new { error = "The message text is required." });
            var m = await CreateAsync(db, matcher, req.Channel ?? "Email", req.SenderName ?? "", req.SenderContact ?? "",
                req.Subject ?? "", req.Body, DateTime.Now);
            await db.SaveChangesAsync();
            return Results.Ok(Dto(m, true));
        });

        g.MapPut("{id:int}", async (int id, UpdateMessageRequest req, AppDb db) =>
        {
            var m = await db.Inbox.Include(x => x.Patient).FirstOrDefaultAsync(x => x.Id == id);
            if (m == null) return Results.NotFound();
            if (req.DraftReply != null) m.DraftReply = req.DraftReply;
            if (req.Status is "New" or "Triaged" or "Done") m.Status = req.Status;
            if (req.ClearPatient == true) { m.PatientId = null; m.Patient = null; }
            else if (req.PatientId is { } pid && await db.Patients.FindAsync(pid) is { } p) { m.PatientId = pid; m.Patient = p; }
            await db.SaveChangesAsync();
            return Results.Ok(Dto(m, true));
        });

        g.MapDelete("{id:int}", async (int id, AppDb db) =>
        {
            var m = await db.Inbox.FindAsync(id);
            if (m == null) return Results.NotFound();
            db.Inbox.Remove(m);
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        g.MapPost("{id:int}/triage", async (int id, AppDb db, PrivacyGateway gateway, CancellationToken ct) =>
        {
            var m = await db.Inbox.Include(x => x.Patient).FirstOrDefaultAsync(x => x.Id == id, ct);
            if (m == null) return Results.NotFound();

            var prompt = new StringBuilder("Triage this incoming message.\n\n");
            prompt.AppendLine($"Today: {DateTime.Today:yyyy-MM-dd}");
            prompt.AppendLine($"Channel: {m.Channel}");
            prompt.AppendLine($"Received: {m.ReceivedAt:yyyy-MM-dd HH:mm}");
            prompt.AppendLine($"Sender: {m.SenderName} {(m.SenderContact.Length > 0 ? $"<{m.SenderContact}>" : "")}".TrimEnd());
            prompt.AppendLine($"Subject: {m.Subject}");
            prompt.AppendLine($"\n<message>\n{m.Body.Trim()}\n</message>\n");
            if (m.Patient is { } p)
            {
                prompt.Append($"Practice record (looked up locally): this message is about registered patient {p.FullName}, age band {p.AgeBand()}, registered with {p.RegisteredGp}. ");
                var next = await db.Appointments.Where(a => a.PatientId == p.Id && a.Start >= DateTime.Now && a.Status == "Booked")
                    .OrderBy(a => a.Start).FirstOrDefaultAsync(ct);
                prompt.AppendLine(next == null
                    ? "No future appointment is booked."
                    : $"Next booked appointment: {next.Start:dddd d MMMM, HH:mm}, {next.Type} with {next.Clinician}.");
            }
            else prompt.AppendLine("Practice record (looked up locally): the sender could not be matched to a registered patient.");
            var flags = Common.SplitFlags(m.RedFlags);
            prompt.AppendLine($"Local safety rules flagged: {(flags.Length > 0 ? string.Join(", ", flags) : "none")}");

            var focus = m.Patient is null ? Array.Empty<KnownPerson>() : [m.Patient.ToKnownPerson()];
            var result = await gateway.SendAsync(new GatewayRequest(AiPurposes.Triage, Prompts.Triage,
                [new AiMessage("user", prompt.ToString())], focus, Prompts.TriageSchema), ct);

            JsonElement json;
            try { json = JsonDocument.Parse(ExtractJson(result.AnonymizedText)).RootElement; }
            catch (JsonException) { throw new AiProviderException("The AI answer could not be read as a triage result. Try again."); }

            string S(string name) => json.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? result.Reidentify(v.GetString()) : "";
            m.Category = S("category");
            m.Urgency = S("urgency");
            m.NeedsClinician = json.TryGetProperty("needs_clinician", out var nc) && nc.ValueKind == JsonValueKind.True;
            m.Summary = S("summary");
            m.SuggestedAction = S("suggested_action");
            m.DraftReply = S("draft_reply");
            var tasks = new List<SuggestedTask>();
            if (json.TryGetProperty("suggested_tasks", out var st) && st.ValueKind == JsonValueKind.Array)
                foreach (var t in st.EnumerateArray())
                    tasks.Add(new SuggestedTask(
                        result.Reidentify(t.TryGetProperty("title", out var tt) ? tt.GetString() : ""),
                        t.TryGetProperty("assignee_role", out var ar) ? ar.GetString() ?? "reception" : "reception",
                        t.TryGetProperty("due_in_days", out var dd) && dd.TryGetInt32(out var days) ? Math.Clamp(days, 0, 60) : 1));
            m.SuggestedTasksJson = JsonSerializer.Serialize(tasks, Web);

            // The local safety rules always win over the model's opinion.
            if (flags.Length > 0) { m.Urgency = "urgent"; m.NeedsClinician = true; }

            m.TriagedAt = DateTime.Now;
            m.AuditId = result.AuditId;
            if (m.Status == "New") m.Status = "Triaged";
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { message = Dto(m, true), privacy = result.ToPrivacyInfo() });
        });
    }

    /// <summary>Tolerates a model that wraps its JSON in a code fence or a sentence.</summary>
    private static string ExtractJson(string text)
    {
        int a = text.IndexOf('{'), b = text.LastIndexOf('}');
        return a >= 0 && b > a ? text[a..(b + 1)] : text;
    }

    public static async Task<InboxMessage> CreateAsync(AppDb db, PatientMatcher matcher, string channel, string senderName,
        string senderContact, string subject, string body, DateTime receivedAt)
    {
        var patient = await matcher.MatchAsync(senderName, senderContact, subject + "\n" + body);
        var m = new InboxMessage
        {
            Channel = channel,
            SenderName = senderName.Trim(),
            SenderContact = senderContact.Trim(),
            Subject = subject.Trim(),
            Body = body.Trim(),
            ReceivedAt = receivedAt,
            Patient = patient,
            RedFlags = string.Join(";", RedFlagDetector.Detect(subject + "\n" + body)),
        };
        db.Inbox.Add(m);
        return m;
    }
}
