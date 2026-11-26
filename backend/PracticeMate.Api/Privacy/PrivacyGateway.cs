using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PracticeMate.Api.Ai;
using PracticeMate.Api.Data;

namespace PracticeMate.Api.Privacy;

public sealed record GatewayRequest(
    string Purpose,
    string System,
    IReadOnlyList<AiMessage> Messages,
    IReadOnlyList<KnownPerson> Focus,
    JsonElement? JsonSchema = null,
    string Effort = "low");

public sealed class GatewayResult
{
    public required int AuditId { get; init; }
    /// <summary>Raw model output, still containing placeholders.</summary>
    public required string AnonymizedText { get; init; }
    public required string Provider { get; init; }
    public required string Model { get; init; }
    public required bool LeftDevice { get; init; }
    public required string Outbound { get; init; }
    public required AnonymizationSession Session { get; init; }

    public string Reidentify(string? text) => Session.Reidentify(text);

    /// <summary>Shape returned to the local UI so staff can see exactly what the AI saw.</summary>
    public object ToPrivacyInfo() => new
    {
        auditId = AuditId,
        provider = Provider,
        model = Model,
        leftDevice = LeftDevice,
        outbound = Outbound,
        replacements = Session.Replacements,
        unknownTokens = Session.UnknownTokens(AnonymizedText),
    };
}

public sealed class PrivacyBlockedException(IReadOnlyList<string> problems)
    : Exception("The request was blocked before sending because identifying data was still present: " + string.Join("; ", problems))
{
    public IReadOnlyList<string> Problems { get; } = problems;
}

public static class PersonMapping
{
    public static KnownPerson ToKnownPerson(this Patient p) => new(PersonKind.Patient, p.ExternalId, p.FirstName, p.LastName,
        p.DateOfBirth, p.Address, p.Phone, p.Email, p.NationalId);

    public static KnownPerson ToKnownPerson(this StaffMember s) => new(PersonKind.Staff, s.ExternalId, s.FirstName, s.LastName);
}

/// <summary>
/// The only path from this application to an AI provider:
/// anonymise → leak check (blocks on failure) → provider → audit. Re-identification happens in the caller, locally.
/// </summary>
public sealed class PrivacyGateway(AppDb db, SettingsService settings, IEnumerable<IAiProvider> providers, ILogger<PrivacyGateway> log)
{
    public async Task<Anonymizer> CreateAnonymizerAsync()
    {
        var people = (await db.Patients.AsNoTracking().ToListAsync()).Select(p => p.ToKnownPerson())
            .Concat((await db.Staff.AsNoTracking().ToListAsync()).Select(s => s.ToKnownPerson()));
        return new Anonymizer(new PersonDirectory(people), new AnonymizerOptions
        {
            PracticeName = await settings.GetAsync(SettingKeys.PracticeName),
            MaskAllDates = await settings.GetAsync(SettingKeys.MaskAllDates) == "true",
        });
    }

    public async Task<IAiProvider> CurrentProviderAsync()
    {
        var key = await settings.GetAsync(SettingKeys.AiProvider) ?? "demo";
        return providers.FirstOrDefault(p => p.Key == key) ?? providers.First(p => p.Key == "demo");
    }

    public async Task<GatewayResult> SendAsync(GatewayRequest request, CancellationToken ct)
    {
        var provider = await CurrentProviderAsync();
        var anonymizer = await CreateAnonymizerAsync();
        var session = anonymizer.CreateSession(request.Focus);

        var messages = request.Messages.Select(m => new AiMessage(m.Role, session.Anonymize(m.Content))).ToList();
        var system = session.Anonymize(request.System);
        var tokens = session.DescribePersonTokens();
        if (tokens.Length > 0)
            system += "\n\nPlaceholders you may use in this request (the real values are filled in locally):\n" + tokens;

        var outbound = new StringBuilder().Append("[system]\n").Append(system);
        foreach (var m in messages) outbound.Append("\n\n[").Append(m.Role).Append("]\n").Append(m.Content);
        var outboundText = outbound.ToString();

        var audit = new AiAuditEntry
        {
            Timestamp = DateTime.Now,
            Purpose = request.Purpose,
            Provider = provider.Key,
            LeftDevice = false,
            ReplacementCount = session.Replacements.Count,
            EntityCountsJson = JsonSerializer.Serialize(session.EntityCounts),
        };

        var leak = session.LeakCheck(outboundText);
        if (!leak.Ok)
        {
            audit.Blocked = true;
            audit.BlockReason = string.Join("; ", leak.Problems);
            audit.OutboundText = "(blocked before sending – payload not stored)";
            db.Audit.Add(audit);
            await db.SaveChangesAsync(ct);
            log.LogWarning("AI request {Purpose} blocked by leak check: {Problems}", request.Purpose, audit.BlockReason);
            throw new PrivacyBlockedException(leak.Problems);
        }

        audit.OutboundText = outboundText;
        var sw = Stopwatch.StartNew();
        try
        {
            audit.LeftDevice = provider.IsRemote;
            var response = await provider.CompleteAsync(
                new AiProviderRequest(request.Purpose, system, messages, request.JsonSchema, request.Effort), ct);
            audit.Success = true;
            audit.Model = response.Model;
            audit.InboundText = response.Text;
            audit.InputTokens = response.InputTokens;
            audit.OutputTokens = response.OutputTokens;
            audit.DurationMs = (int)sw.ElapsedMilliseconds;
            db.Audit.Add(audit);
            await db.SaveChangesAsync(ct);

            return new GatewayResult
            {
                AuditId = audit.Id,
                AnonymizedText = response.Text,
                Provider = provider.Key,
                Model = response.Model,
                LeftDevice = provider.IsRemote,
                Outbound = outboundText,
                Session = session,
            };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            audit.Success = false;
            audit.Error = e.Message;
            audit.DurationMs = (int)sw.ElapsedMilliseconds;
            db.Audit.Add(audit);
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }
}
