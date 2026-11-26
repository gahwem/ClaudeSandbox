using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using PracticeMate.Api.Data;

namespace PracticeMate.Api.Ai;

/// <summary>
/// Sends the (already anonymised) request to the Claude API through the official Anthropic SDK.
/// </summary>
public sealed class ClaudeAiProvider(SettingsService settings) : IAiProvider
{
    public const string DefaultModel = "claude-opus-5-5";

    public string Key => "claude";
    public bool IsRemote => true;

    public async Task<AiProviderResponse> CompleteAsync(AiProviderRequest request, CancellationToken ct)
    {
        var apiKey = await settings.GetApiKeyAsync();
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new AiProviderException("No Claude API key is configured. Add one under Settings, or switch to the offline demo provider.");

        var model = await settings.GetAsync(SettingKeys.ClaudeModel) is { Length: > 0 } m ? m : DefaultModel;
        var client = new AnthropicClient { ApiKey = apiKey };

        var messages = request.Messages.Select(msg => msg.Role == "assistant"
            ? (MessageParam)new AssistantMessageParam { Content = msg.Content }
            : new UserMessageParam { Content = msg.Content }).ToList();

        var effort = request.Effort switch { "high" => Effort.High, "medium" => Effort.Medium, _ => Effort.Low };
        var outputConfig = request.JsonSchema is { } schema
            ? new OutputConfig
            {
                Effort = effort,
                Format = new JsonOutputFormat
                {
                    Schema = schema.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone()),
                },
            }
            : new OutputConfig { Effort = effort };

        var parameters = new MessageCreateParams
        {
            Model = model,
            MaxTokens = 16000,
            System = request.System,
            Messages = messages,
            OutputConfig = outputConfig,
        };

        Message response;
        try
        {
            response = await client.Messages.Create(parameters, cancellationToken: ct);
        }
        catch (AnthropicUnauthorizedException e)
        {
            throw new AiProviderException("The Claude API rejected the API key (401). Check the key under Settings.", e);
        }
        catch (AnthropicRateLimitException e)
        {
            throw new AiProviderException("The Claude API is rate limiting requests (429). Try again in a moment.", e);
        }
        catch (Anthropic5xxException e)
        {
            throw new AiProviderException("The Claude API is temporarily unavailable. Try again in a moment.", e);
        }
        catch (AnthropicApiException e)
        {
            throw new AiProviderException($"The Claude API returned an error: {e.Message}", e);
        }
        catch (HttpRequestException e)
        {
            throw new AiProviderException($"Could not reach the Claude API: {e.Message}", e);
        }

        if (response.StopReason == "refusal")
            throw new AiProviderException("The model declined this request. Nothing was changed – handle this item manually.");
        if (response.StopReason == "max_tokens")
            throw new AiProviderException("The model's answer was cut off before it finished. Try again with a shorter input.");

        var text = string.Concat(response.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
        return new AiProviderResponse(text, response.Model, response.Usage.InputTokens, response.Usage.OutputTokens);
    }
}
