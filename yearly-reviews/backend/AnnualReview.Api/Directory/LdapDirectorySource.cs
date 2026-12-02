using System.DirectoryServices.Protocols;
using System.Net;

namespace AnnualReview.Api.Directory;

/// <summary>
/// Reads people and their manager from on-premises Active Directory over LDAP(S).
/// Configuration section <c>Directory:Ldap</c>: Server, Port, UseSsl, BaseDn, Filter, BindUser, BindPassword, HrGroupDn.
/// The bind password must come from a secret store or an environment variable (Directory__Ldap__BindPassword), never from appsettings.json.
/// </summary>
public sealed class LdapDirectorySource(IConfiguration config, ILogger<LdapDirectorySource> log) : IDirectorySource
{
    // Enabled user accounts only (bit 2 of userAccountControl = disabled).
    const string DefaultFilter = "(&(objectCategory=person)(objectClass=user)(!(userAccountControl:1.2.840.113556.1.4.803:=2)))";
    // LDAP_MATCHING_RULE_IN_CHAIN: also returns members of nested groups.
    const string InChain = "1.2.840.113556.1.4.1941";

    static readonly string[] Attributes = ["sAMAccountName", "displayName", "mail", "title", "department", "manager", "distinguishedName"];

    public string Name => "Active Directory (" + (config["Directory:Ldap:Server"] ?? "?") + ")";

    public Task<IReadOnlyList<DirectoryPerson>> LoadAsync(CancellationToken ct) => Task.Run(() => Load(ct), ct);

    IReadOnlyList<DirectoryPerson> Load(CancellationToken ct)
    {
        var section = config.GetSection("Directory:Ldap");
        var server = section["Server"] ?? throw new InvalidOperationException("Directory:Ldap:Server is not configured.");
        var useSsl = section.GetValue("UseSsl", true);
        var port = section.GetValue("Port", useSsl ? 636 : 389);
        var baseDn = section["BaseDn"] ?? throw new InvalidOperationException("Directory:Ldap:BaseDn is not configured.");
        var filter = section["Filter"] ?? DefaultFilter;
        var hrGroup = section["HrGroupDn"];

        using var connection = new LdapConnection(new LdapDirectoryIdentifier(server, port));
        connection.SessionOptions.ProtocolVersion = 3;
        connection.SessionOptions.SecureSocketLayer = useSsl;
        var bindUser = section["BindUser"];
        if (!string.IsNullOrEmpty(bindUser))
        {
            connection.AuthType = AuthType.Basic;
            connection.Bind(new NetworkCredential(bindUser, section["BindPassword"]));
        }
        else
        {
            connection.AuthType = AuthType.Negotiate; // the service account the app runs under
            connection.Bind();
        }

        var hrMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(hrGroup))
            foreach (var entry in PagedSearch(connection, baseDn, $"(&{filter}(memberOf:{InChain}:={Escape(hrGroup)}))", ["distinguishedName"], ct))
                hrMembers.Add(entry.DistinguishedName);

        var people = new List<DirectoryPerson>();
        foreach (var entry in PagedSearch(connection, baseDn, filter, Attributes, ct))
        {
            var login = Get(entry, "sAMAccountName");
            if (string.IsNullOrEmpty(login)) continue;
            people.Add(new DirectoryPerson(
                login,
                Get(entry, "displayName") ?? login,
                Get(entry, "mail") ?? "",
                Get(entry, "title") ?? "",
                Get(entry, "department") ?? "",
                entry.DistinguishedName,
                Get(entry, "manager"),
                null,
                hrMembers.Contains(entry.DistinguishedName)));
        }

        log.LogInformation("LDAP: {Count} people read, {Hr} in the HR group", people.Count, hrMembers.Count);
        return people;
    }

    static IEnumerable<SearchResultEntry> PagedSearch(LdapConnection connection, string baseDn, string filter, string[] attributes, CancellationToken ct)
    {
        var page = new PageResultRequestControl(500);
        var request = new SearchRequest(baseDn, filter, SearchScope.Subtree, attributes);
        request.Controls.Add(page);
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var response = (SearchResponse)connection.SendRequest(request);
            foreach (SearchResultEntry entry in response.Entries) yield return entry;
            var cookie = response.Controls.OfType<PageResultResponseControl>().FirstOrDefault()?.Cookie;
            if (cookie == null || cookie.Length == 0) yield break;
            page.Cookie = cookie;
        }
    }

    static string? Get(SearchResultEntry entry, string attribute) =>
        entry.Attributes.Contains(attribute) && entry.Attributes[attribute].Count > 0 ? entry.Attributes[attribute][0]?.ToString() : null;

    /// <summary>RFC 4515 escaping for a value placed inside a filter.</summary>
    internal static string Escape(string value) => value
        .Replace("\\", "\\5c").Replace("*", "\\2a").Replace("(", "\\28").Replace(")", "\\29").Replace("\0", "\\00");
}
