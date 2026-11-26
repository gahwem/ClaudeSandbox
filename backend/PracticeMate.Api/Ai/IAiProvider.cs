using System.Text.Json;

namespace PracticeMate.Api.Ai;

public sealed record AiMessage(string Role, string Content);

/// <summary>
/// What a provider receives. By the time a request reaches a provider it has already been
/// anonymised and leak-checked by the <see cref="Privacy.PrivacyGateway"/> – providers never see raw data.
/// </summary>
public sealed record AiProviderRequest(
    string Purpose,
    string System,
    IReadOnlyList<AiMessage> Messages,
    JsonElement? JsonSchema = null,
    string Effort = "low");

public sealed record AiProviderResponse(string Text, string Model, long InputTokens = 0, long OutputTokens = 0);

public interface IAiProvider
{
    /// <summary>Stable key stored in settings: "demo" or "claude".</summary>
    string Key { get; }
    /// <summary>True when calling this provider sends data off the machine.</summary>
    bool IsRemote { get; }
    Task<AiProviderResponse> CompleteAsync(AiProviderRequest request, CancellationToken ct);
}

public sealed class AiProviderException(string message, Exception? inner = null) : Exception(message, inner);

public static class AiPurposes
{
    public const string Triage = "inbox-triage";
    public const string Letter = "letter-draft";
    public const string Chat = "assistant-chat";
    public const string Test = "connection-test";
}
