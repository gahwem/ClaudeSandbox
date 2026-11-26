using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace PracticeMate.Api.Data;

public static class SettingKeys
{
    public const string PracticeName = "practiceName";
    public const string AiProvider = "aiProvider";
    public const string ClaudeModel = "claudeModel";
    public const string ClaudeApiKey = "claudeApiKeyProtected";
    public const string MaskAllDates = "maskAllDates";
    public const string LastPmsSync = "lastPmsSync";
}

public class SettingsService(AppDb db, IDataProtectionProvider protection)
{
    private readonly IDataProtector _protector = protection.CreateProtector("PracticeMate.ApiKeys.v1");

    public async Task<string?> GetAsync(string key) =>
        (await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == key))?.Value;

    public async Task SetAsync(string key, string value)
    {
        var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        if (s == null) db.Settings.Add(new AppSetting { Key = key, Value = value });
        else s.Value = value;
        await db.SaveChangesAsync();
    }

    /// <summary>The key is encrypted at rest with a machine-local key and is never returned by the API.</summary>
    public async Task SetApiKeyAsync(string? apiKey) =>
        await SetAsync(SettingKeys.ClaudeApiKey, string.IsNullOrWhiteSpace(apiKey) ? "" : _protector.Protect(apiKey.Trim()));

    public async Task<string?> GetApiKeyAsync()
    {
        var stored = await GetAsync(SettingKeys.ClaudeApiKey);
        if (!string.IsNullOrEmpty(stored))
        {
            try { return _protector.Unprotect(stored); }
            catch (System.Security.Cryptography.CryptographicException) { /* key ring was reset – fall through */ }
        }
        return Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
    }

    public async Task<string> ApiKeySourceAsync()
    {
        var stored = await GetAsync(SettingKeys.ClaudeApiKey);
        if (!string.IsNullOrEmpty(stored))
        {
            try { _protector.Unprotect(stored); return "settings"; }
            catch (System.Security.Cryptography.CryptographicException) { }
        }
        return string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY")) ? "none" : "environment";
    }
}
