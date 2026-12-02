using System.Text.Json;
using AnnualReview.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AnnualReview.Api.Directory;

/// <summary>A person as read from the directory. The manager is given by DN (LDAP) or by login (demo file).</summary>
public sealed record DirectoryPerson(
    string Login,
    string DisplayName,
    string Email,
    string Title,
    string Department,
    string? DistinguishedName,
    string? ManagerDn,
    string? ManagerLogin,
    bool IsHr);

public interface IDirectorySource
{
    string Name { get; }
    Task<IReadOnlyList<DirectoryPerson>> LoadAsync(CancellationToken ct);
}

/// <summary>Fictitious organisation used for demos and tests.</summary>
public sealed class DemoDirectorySource(IWebHostEnvironment env) : IDirectorySource
{
    public string Name => "Annuaire de démonstration";

    public async Task<IReadOnlyList<DirectoryPerson>> LoadAsync(CancellationToken ct)
    {
        var path = Path.Combine(env.ContentRootPath, "Directory", "demo-directory.json");
        if (!File.Exists(path)) path = Path.Combine(AppContext.BaseDirectory, "Directory", "demo-directory.json");
        await using var stream = File.OpenRead(path);
        var people = await JsonSerializer.DeserializeAsync<List<DirectoryPerson>>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
        return people ?? [];
    }
}

public sealed record SyncResult(string Source, int Added, int Updated, int Deactivated, int WithoutManager);

/// <summary>Copies the directory into the local Employee table. People who disappear are deactivated, never deleted (their reviews stay).</summary>
public sealed class DirectorySync(AppDb db, IDirectorySource source, ILogger<DirectorySync> log)
{
    public async Task<SyncResult> RunAsync(CancellationToken ct)
    {
        var people = await source.LoadAsync(ct);
        var now = DateTime.UtcNow;
        var existing = await db.Employees.ToDictionaryAsync(e => e.Login, ct);
        int added = 0, updated = 0;

        var byLogin = new Dictionary<string, Employee>();
        foreach (var p in people.Where(p => !string.IsNullOrWhiteSpace(p.Login)))
        {
            var login = p.Login.Trim().ToLowerInvariant();
            if (!existing.TryGetValue(login, out var e))
            {
                e = new Employee { Login = login };
                db.Employees.Add(e);
                added++;
            }
            else updated++;

            e.DisplayName = p.DisplayName;
            e.Email = p.Email;
            e.Title = p.Title;
            e.Department = p.Department;
            e.DistinguishedName = p.DistinguishedName;
            e.IsHr = p.IsHr;
            e.IsActive = true;
            e.SyncedAt = now;
            byLogin[login] = e;
        }

        var deactivated = 0;
        foreach (var e in existing.Values.Where(e => e.IsActive && !byLogin.ContainsKey(e.Login)))
        {
            e.IsActive = false;
            deactivated++;
        }

        await db.SaveChangesAsync(ct); // ids are needed to link managers

        var byDn = byLogin.Values.Where(e => e.DistinguishedName != null)
            .GroupBy(e => e.DistinguishedName!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var withoutManager = 0;
        foreach (var p in people.Where(p => !string.IsNullOrWhiteSpace(p.Login)))
        {
            var e = byLogin[p.Login.Trim().ToLowerInvariant()];
            Employee? manager = null;
            if (p.ManagerDn != null) byDn.TryGetValue(p.ManagerDn, out manager);
            if (manager == null && p.ManagerLogin != null) byLogin.TryGetValue(p.ManagerLogin.ToLowerInvariant(), out manager);
            e.ManagerId = manager?.Id == e.Id ? null : manager?.Id;
            if (e.ManagerId == null) withoutManager++;
        }

        await db.SaveChangesAsync(ct);
        log.LogInformation("Directory sync from {Source}: {Added} added, {Updated} updated, {Deactivated} deactivated", source.Name, added, updated, deactivated);
        return new SyncResult(source.Name, added, updated, deactivated, withoutManager);
    }
}
