using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PracticeMate.Api.Privacy;

public enum PersonKind { Patient, Staff }

/// <summary>A person whose identifiers are known locally (from the practice system mirror).</summary>
public sealed record KnownPerson(
    PersonKind Kind,
    string Key,
    string FirstName,
    string LastName,
    DateOnly? DateOfBirth = null,
    string? Address = null,
    string? Phone = null,
    string? Email = null,
    string? NationalId = null)
{
    public string FullName => $"{FirstName} {LastName}".Trim();
}

/// <summary>One placeholder that was substituted into outbound text. <see cref="Original"/> never leaves the machine.</summary>
public sealed record Replacement(string Token, string Type, string Original);

public sealed class AnonymizerOptions
{
    public string? PracticeName { get; init; }
    /// <summary>When false, only dates that look like a date of birth / historical date are masked.</summary>
    public bool MaskAllDates { get; init; }
    public DateOnly Today { get; init; } = DateOnly.FromDateTime(DateTime.Today);
}

public sealed record LeakCheckResult(bool Ok, IReadOnlyList<string> Problems);

internal static class TextNorm
{
    public static string Normalize(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c == 'ß') { sb.Append("ss"); continue; }
            if (c is '’' or '`') { sb.Append('\''); continue; }
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>Normalised forms of a name, including the German transliteration (ü → ue).</summary>
    public static IEnumerable<string> Variants(string s)
    {
        yield return Normalize(s);
        if (s.IndexOfAny(['ä', 'ö', 'ü', 'Ä', 'Ö', 'Ü']) >= 0)
        {
            var t = s.Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue")
                     .Replace("Ä", "Ae").Replace("Ö", "Oe").Replace("Ü", "Ue");
            yield return Normalize(t);
        }
    }

    public static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());
}

/// <summary>
/// Index over everybody known to the practice system. Used to recognise full names anywhere in free text
/// without sending anything anywhere.
/// </summary>
public sealed class PersonDirectory
{
    private readonly Dictionary<string, KnownPerson> _byFullName = new();
    private readonly HashSet<string> _postcodeCities = new();
    public int MaxNameTokens { get; private set; } = 2;
    public IReadOnlyList<KnownPerson> People { get; }

    private static readonly Regex PostcodeCity = new(@"\b(\d{4,5})\s+(\p{Lu}[\p{L}\-]+(?:\s\p{Lu}[\p{L}\-]+)?)", RegexOptions.Compiled);

    public PersonDirectory(IEnumerable<KnownPerson> people)
    {
        People = people.ToList();
        foreach (var p in People)
        {
            if (p.FirstName.Length == 0 || p.LastName.Length == 0) continue;
            foreach (var f in TextNorm.Variants(p.FirstName))
                foreach (var l in TextNorm.Variants(p.LastName))
                {
                    _byFullName.TryAdd($"{f} {l}", p);
                    _byFullName.TryAdd($"{l} {f}", p);
                }
            var tokens = Anonymizer.WordRegex.Matches(p.FullName).Count;
            if (tokens > MaxNameTokens) MaxNameTokens = Math.Min(tokens, 5);
            if (p.Address is { Length: > 0 })
                foreach (Match m in PostcodeCity.Matches(p.Address))
                    _postcodeCities.Add(TextNorm.Normalize($"{m.Groups[1].Value} {m.Groups[2].Value}"));
        }
    }

    public KnownPerson? FindByFullName(string normalized) => _byFullName.GetValueOrDefault(normalized);
    public bool IsKnownPostcodeCity(string normalized) => _postcodeCities.Contains(normalized);
}

/// <summary>
/// Local, deterministic de-identification engine. No network access, no model: only the practice's own
/// directory plus pattern rules. Create one <see cref="AnonymizationSession"/> per AI request.
/// </summary>
public sealed class Anonymizer(PersonDirectory directory, AnonymizerOptions options)
{
    internal static readonly Regex WordRegex = new(@"\p{L}[\p{L}'’\-]*", RegexOptions.Compiled);

    public PersonDirectory Directory { get; } = directory;
    public AnonymizerOptions Options { get; } = options;

    public AnonymizationSession CreateSession(IEnumerable<KnownPerson>? focus = null) => new(this, focus ?? []);
}

public sealed class AnonymizationSession
{
    // Priorities: lower wins when two detections overlap.
    private const int PPractice = 0, PEmail = 1, PId = 2, PDate = 3, PPhone = 4, PKnownName = 5, PKnownPart = 6,
        PAddress = 7, PHeuristicName = 8, PPropagatedName = 9;

    private static readonly HashSet<string> HardTypes = ["EMAIL", "PHONE", "ID", "IBAN", "PATIENT", "STAFF", "URL"];

    private readonly Anonymizer _a;
    private readonly Dictionary<string, string> _tokenToOriginal = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _tokenType = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _surfaceToToken = new();
    private readonly Dictionary<string, int> _counters = new();
    private readonly List<(KnownPerson Person, string Base)> _persons = [];
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _usedOrder = [];
    private readonly HashSet<string> _heuristicNames = new();

    internal AnonymizationSession(Anonymizer anonymizer, IEnumerable<KnownPerson> focus)
    {
        _a = anonymizer;
        if (!string.IsNullOrWhiteSpace(_a.Options.PracticeName))
        {
            _tokenToOriginal["[PRACTICE]"] = _a.Options.PracticeName!.Trim();
            _tokenType["[PRACTICE]"] = "PRACTICE";
        }
        foreach (var p in focus) Register(p);
    }

    /// <summary>Placeholders that were actually substituted into outbound text so far.</summary>
    public IReadOnlyList<Replacement> Replacements =>
        _usedOrder.Select(t => new Replacement(t, _tokenType[t], _tokenToOriginal[t])).ToList();

    public IReadOnlyDictionary<string, int> EntityCounts =>
        _usedOrder.GroupBy(t => _tokenType[t]).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>
    /// Tokens the model may use in its answer for the people in focus, even when the underlying value
    /// was never part of the prompt (e.g. the address block of a letter). Filled in locally afterwards.
    /// </summary>
    public string DescribePersonTokens()
    {
        var sb = new StringBuilder();
        foreach (var (p, b) in _persons)
        {
            var extras = new List<string> { $"[{b}_FIRSTNAME]", $"[{b}_LASTNAME]" };
            foreach (var suffix in new[] { "DOB", "ADDRESS", "PHONE", "EMAIL", "ID" })
                if (_tokenToOriginal.ContainsKey($"[{b}_{suffix}]")) extras.Add($"[{b}_{suffix}]");
            sb.AppendLine($"- [{b}] = full name of a {(p.Kind == PersonKind.Patient ? "patient" : "staff member")}; related tokens: {string.Join(", ", extras)}");
        }
        if (_tokenToOriginal.ContainsKey("[PRACTICE]")) sb.AppendLine("- [PRACTICE] = name of the practice");
        return sb.ToString().TrimEnd();
    }

    public string? TokenFor(KnownPerson person) =>
        _persons.Where(x => x.Person.Kind == person.Kind && x.Person.Key == person.Key).Select(x => $"[{x.Base}]").FirstOrDefault();

    private string Register(KnownPerson p)
    {
        var existing = _persons.FirstOrDefault(x => x.Person.Kind == p.Kind && x.Person.Key == p.Key);
        if (existing.Base != null) return existing.Base;
        var type = p.Kind == PersonKind.Patient ? "PATIENT" : "STAFF";
        var n = _counters[type] = _counters.GetValueOrDefault(type) + 1;
        var b = $"{type}_{n}";
        _persons.Add((p, b));
        void Add(string suffix, string? value, string tokenType)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            var token = suffix.Length == 0 ? $"[{b}]" : $"[{b}_{suffix}]";
            _tokenToOriginal[token] = value!;
            _tokenType[token] = tokenType;
        }
        Add("", p.FullName, type);
        Add("FIRSTNAME", p.FirstName, type);
        Add("LASTNAME", p.LastName, type);
        Add("DOB", p.DateOfBirth?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), "DATE");
        Add("ADDRESS", p.Address, "ADDRESS");
        Add("PHONE", p.Phone, "PHONE");
        Add("EMAIL", p.Email, "EMAIL");
        Add("ID", p.NationalId, "ID");
        return b;
    }

    private string GenericToken(string type, string surface)
    {
        var key = type + "|" + (type is "PHONE" or "ID" or "IBAN" ? TextNorm.Digits(surface) + TextNorm.Normalize(new string(surface.Where(char.IsLetter).ToArray()))
                                                                   : TextNorm.Normalize(surface.Trim()));
        if (_surfaceToToken.TryGetValue(key, out var t)) return t;
        var n = _counters[type] = _counters.GetValueOrDefault(type) + 1;
        t = $"[{type}_{n}]";
        _surfaceToToken[key] = t;
        _tokenToOriginal[t] = surface.Trim();
        _tokenType[t] = type;
        return t;
    }

    /// <summary>Token is empty for generic (surface-keyed) spans; it is allocated only if the span is accepted.</summary>
    private sealed record Span(int Start, int Length, int Priority, string Type, string Token, string Surface = "")
    {
        public int End => Start + Length;
    }

    // ------------------------------------------------------------------ detection rules

    private const string N = @"\p{Lu}[\p{L}'’\-]+";

    private static readonly Regex ExistingToken = new(@"\[(?:[A-Z]+_\d+(?:_[A-Z]+)?|PRACTICE)\]", RegexOptions.Compiled);
    private static readonly Regex Email = new(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", RegexOptions.Compiled);
    private static readonly Regex Url = new(@"\b(?:https?://|www\.)[^\s<>""]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Iban = new(@"\b[A-Z]{2}\d{2}(?: ?[A-Z0-9]{4}){3,7}(?: ?[A-Z0-9]{1,3})?\b", RegexOptions.Compiled);
    private static readonly Regex Ahv = new(@"\b756[.\s]?\d{4}[.\s]?\d{4}[.\s]?\d{2}\b", RegexOptions.Compiled);
    private static readonly Regex Nhs = new(@"\b\d{3}[ \-]?\d{3}[ \-]?\d{4}\b", RegexOptions.Compiled);
    private static readonly Regex LabelledId = new(
        @"\b(?:patient (?:id|no|number)|nhs (?:no|number)|ahv|avs|insurance (?:no|number|card)|policy (?:no|number)|versichertennummer|record (?:no|number)|member(?:ship)? (?:no|number))\b\.?[\s:#\-]*((?=[A-Z0-9.\-/ ]*\d)[A-Z0-9][A-Z0-9.\-/ ]{3,22}[A-Z0-9])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Phone = new(@"(?<![\w.\[])(?:\+|00)?\(?\d[\d \t\-/().]{6,20}\d(?![\w\]])", RegexOptions.Compiled);

    private const string Months = "January|February|March|April|May|June|July|August|September|October|November|December|Jan|Feb|Mar|Apr|Jun|Jul|Aug|Sep|Sept|Oct|Nov|Dec|Januar|Februar|März|Mai|Juni|Juli|Oktober|Dezember|janvier|février|mars|avril|mai|juin|juillet|août|septembre|octobre|novembre|décembre";
    private static readonly Regex DateNumeric = new(@"(?<!\d)(\d{1,2})([./\-])(\d{1,2})\2(\d{4}|\d{2})(?!\d)", RegexOptions.Compiled);
    private static readonly Regex DateIso = new(@"(?<!\d)(\d{4})-(\d{2})-(\d{2})(?!\d)", RegexOptions.Compiled);
    private static readonly Regex DateTextual = new(
        $@"\b(?:(\d{{1,2}})(?:st|nd|rd|th|\.)?\s+(?:of\s+)?({Months})\.?,?\s+(\d{{4}})|({Months})\.?\s+(\d{{1,2}})(?:st|nd|rd|th)?,?\s+(\d{{4}}))\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex BirthContext = new(@"\b(born|d\.?o\.?b\.?|date of birth|birth\s?date|birthday|geb\.|geboren|geburtsdatum|née?|naissance)[^\n]{0,25}$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex StreetDe = new(@"\b\p{Lu}[\p{L}.\-]*(?:strasse|straße|str\.|gasse|weg|platz|allee|ring|rain|matte)\s+\d+[a-zA-Z]?\b", RegexOptions.Compiled);
    private static readonly Regex StreetEn = new(@"\b\d+[a-zA-Z]?,?\s+(?:\p{Lu}[\p{L}'\-]+\s+){1,3}(?:Street|St|Road|Rd|Avenue|Ave|Lane|Ln|Drive|Close|Way|Court|Crescent|Terrace|Gardens|Place|Square|Grove|Hill)\b\.?", RegexOptions.Compiled);
    private const string FrStreet = @"(?i:rue|avenue|chemin|route|place|boulevard|impasse|via|viale|piazza)\s+(?i:de la |de l'|du |des |de |d')?\p{Lu}[\p{L}'\-]+(?:[ \-]\p{Lu}[\p{L}'\-]+)*";
    private static readonly Regex StreetFr = new($@"\b(?:\d+[a-zA-Z]?,?\s+{FrStreet}|{FrStreet}\s+\d+[a-zA-Z]?)\b", RegexOptions.Compiled);
    private static readonly Regex UkPostcode = new(@"\b[A-Z]{1,2}\d[A-Z\d]?\s?\d[A-Z]{2}\b", RegexOptions.Compiled);
    private static readonly Regex PostcodeCity = new(@"\b(\d{4,5})\s+(\p{Lu}[\p{L}\-]+(?:\s\p{Lu}[\p{L}\-]+)?)", RegexOptions.Compiled);

    private static readonly Regex TitleName = new(
        $@"\b(?:Mr|Mrs|Ms|Miss|Mx|Dr|Prof|Herr|Herrn|Frau|Monsieur|Madame|Mme|Mlle|Signor|Signora|Nurse|Sister)\b\.?[ \t]+({N}(?:[ \t]+{N})?)", RegexOptions.Compiled);
    private static readonly Regex IntroName = new(
        $@"(?i:\bmy name is|\bi am called|\bthis is|\bname is|\bich heisse|\bich heiße|\bmein name ist|\bje m'appelle|\bmi chiamo|\bon behalf of|\bregarding my (?:\w+ )?(?:patient|client))[ \t]+({N}(?:[ \t]+{N}){{0,2}})", RegexOptions.Compiled);
    private static readonly Regex SignOff = new(
        $@"(?i:regards|sincerely|faithfully|thanks|thank you|cheers|best wishes|best|many thanks|grüsse|grüße|grüssen|grüßen|cordialement|salutations|saluti)[,!.]?[ \t]*\r?\n\s*({N}(?:[ \t]+{N}){{0,2}})[ \t]*$", RegexOptions.Compiled | RegexOptions.Multiline);
    private static readonly Regex Relation = new(
        $@"(?i:\bmy (?:husband|wife|son|daughter|mother|father|mum|mom|dad|partner|brother|sister|child|baby|grandmother|grandfather|nan|gran|friend|neighbour|neighbor|carer)),?[ \t]+({N}(?:[ \t]+{N})?)", RegexOptions.Compiled);
    private static readonly Regex LabelName = new(
        $@"(?im)^[ \t]*(?:from|name|patient|sender|caller|signed)[ \t]*:[ \t]*({N}(?:[ \t]+{N}){{0,2}})[ \t]*$", RegexOptions.Compiled);

    private static bool Cap(string w) => w.Length > 0 && char.IsUpper(w[0]);

    private List<Span> Detect(string text)
    {
        var spans = new List<Span>();
        var opt = _a.Options;

        // Placeholders already in the text are protected from further matching.
        var protectedSpans = ExistingToken.Matches(text).Select(m => (m.Index, End: m.Index + m.Length)).ToList();

        if (!string.IsNullOrWhiteSpace(opt.PracticeName))
        {
            var name = opt.PracticeName!.Trim();
            for (var i = text.IndexOf(name, StringComparison.OrdinalIgnoreCase); i >= 0;
                 i = text.IndexOf(name, i + name.Length, StringComparison.OrdinalIgnoreCase))
                spans.Add(new Span(i, name.Length, PPractice, "PRACTICE", "[PRACTICE]"));
        }

        foreach (Match m in Email.Matches(text)) spans.Add(new Span(m.Index, m.Length, PEmail, "EMAIL", "", m.Value));
        foreach (Match m in Url.Matches(text))
        {
            var v = m.Value.TrimEnd('.', ',', ';', ')', '!', '?');
            spans.Add(new Span(m.Index, v.Length, PEmail, "URL", "", v));
        }

        foreach (Match m in Iban.Matches(text)) spans.Add(new Span(m.Index, m.Length, PId, "IBAN", "", m.Value));
        foreach (Match m in Ahv.Matches(text)) spans.Add(new Span(m.Index, m.Length, PId, "ID", "", m.Value));
        foreach (Match m in Nhs.Matches(text))
            if (IsValidNhsNumber(TextNorm.Digits(m.Value)))
                spans.Add(new Span(m.Index, m.Length, PId, "ID", "", m.Value));
        foreach (Match m in LabelledId.Matches(text))
        {
            var g = m.Groups[1];
            spans.Add(new Span(g.Index, g.Length, PId, "ID", "", g.Value));
        }
        // Any identifier we hold for a person in focus, verbatim.
        foreach (var (p, _) in _persons)
            if (p.NationalId is { Length: >= 5 } id)
                for (var i = text.IndexOf(id, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(id, i + id.Length, StringComparison.OrdinalIgnoreCase))
                    spans.Add(new Span(i, id.Length, PId, "ID", "", id));

        // Every date-shaped match, masked or not, so that "2026-11-26 07:52" is never mistaken for a phone number.
        var dateRanges = DetectDates(text, spans);

        foreach (Match m in Phone.Matches(text))
        {
            var v = m.Value.TrimEnd('.', '-', '/', '(', ' ', '\t');
            var digits = TextNorm.Digits(v).Length;
            if (digits is >= 9 and <= 15 && !dateRanges.Any(d => m.Index < d.End && d.Start < m.Index + v.Length))
                spans.Add(new Span(m.Index, v.Length, PPhone, "PHONE", "", v));
        }

        // Known people: full names anywhere in the text, matched against the whole local directory.
        var words = Anonymizer.WordRegex.Matches(text)
            .Select(m => m.Value.EndsWith("'s") || m.Value.EndsWith("’s") ? (m.Index, Value: m.Value[..^2]) : (m.Index, m.Value))
            .Select(w => (w.Index, w.Value, Norm: TextNorm.Normalize(w.Value))).ToList();
        for (var i = 0; i < words.Count; i++)
        {
            for (var n = Math.Min(_a.Directory.MaxNameTokens, words.Count - i); n >= 2; n--)
            {
                var last = words[i + n - 1];
                var between = text.AsSpan(words[i].Index, last.Index + last.Value.Length - words[i].Index);
                if (between.Contains('\n') || between.Length > 80) continue;
                var key = string.Join(' ', words.Skip(i).Take(n).Select(w => w.Norm));
                var person = _a.Directory.FindByFullName(key);
                if (person == null) continue;
                var b = Register(person);
                spans.Add(new Span(words[i].Index, between.Length, PKnownName, person.Kind == PersonKind.Patient ? "PATIENT" : "STAFF", $"[{b}]"));
                break;
            }
        }
        // ...and single first/last names for everybody now in the session.
        foreach (var (p, b) in _persons.ToList())
        {
            var type = p.Kind == PersonKind.Patient ? "PATIENT" : "STAFF";
            var lastParts = TextNorm.Variants(p.LastName).ToHashSet();
            var firstParts = TextNorm.Variants(p.FirstName).ToHashSet();
            foreach (var w in words)
            {
                if (!Cap(w.Value) || w.Norm.Length < 2) continue;
                if (lastParts.Contains(w.Norm)) spans.Add(new Span(w.Index, w.Value.Length, PKnownPart, type, $"[{b}_LASTNAME]"));
                else if (firstParts.Contains(w.Norm)) spans.Add(new Span(w.Index, w.Value.Length, PKnownPart, type, $"[{b}_FIRSTNAME]"));
            }
        }

        foreach (var rx in new[] { StreetDe, StreetEn, StreetFr })
            foreach (Match m in rx.Matches(text))
                spans.Add(new Span(m.Index, m.Length, PAddress, "ADDRESS", "", m.Value));
        foreach (Match m in UkPostcode.Matches(text))
            spans.Add(new Span(m.Index, m.Length, PAddress, "POSTCODE", "", m.Value));
        foreach (Match m in PostcodeCity.Matches(text))
            if (_a.Directory.IsKnownPostcodeCity(TextNorm.Normalize($"{m.Groups[1].Value} {m.Groups[2].Value}")))
                spans.Add(new Span(m.Index, m.Length, PAddress, "POSTCODE", "", m.Value));

        // Unknown people: heuristics. Over-masking is the safe failure mode here.
        foreach (var rx in new[] { TitleName, IntroName, SignOff, Relation, LabelName })
            foreach (Match m in rx.Matches(text))
                AddHeuristicName(text, m.Groups[1].Index, m.Groups[1].Value, spans);
        for (var i = 0; i < words.Count; i++)
        {
            var w = words[i];
            if (!Cap(w.Value) || !NameLexicon.FirstNames.Contains(w.Norm)) continue;
            var end = w.Index + w.Value.Length;
            if (i + 1 < words.Count && words[i + 1].Index == end + 1 && text[end] == ' ' && Cap(words[i + 1].Value)
                && !NameLexicon.StopWords.Contains(words[i + 1].Norm))
                end = words[i + 1].Index + words[i + 1].Value.Length;
            AddHeuristicName(text, w.Index, text[w.Index..end], spans);
        }
        // Names found by a heuristic once are masked everywhere else in this session, including their parts.
        foreach (var name in _heuristicNames)
        {
            foreach (Match m in Regex.Matches(text, $@"(?<![\p{{L}}]){Regex.Escape(name)}(?![\p{{L}}])"))
                spans.Add(new Span(m.Index, m.Length, PPropagatedName, "NAME", "", name));
        }

        spans.RemoveAll(s => protectedSpans.Any(p => s.Start < p.End && p.Index < s.End));
        return spans;
    }

    private void AddHeuristicName(string text, int index, string value, List<Span> spans)
    {
        // Trim stop words ("Dr Weber Please" → "Weber") from both ends.
        var parts = Anonymizer.WordRegex.Matches(value).Select(m => (m.Index, m.Value)).ToList();
        while (parts.Count > 0 && NameLexicon.StopWords.Contains(TextNorm.Normalize(parts[^1].Value))) parts.RemoveAt(parts.Count - 1);
        while (parts.Count > 0 && NameLexicon.StopWords.Contains(TextNorm.Normalize(parts[0].Value))) parts.RemoveAt(0);
        if (parts.Count == 0) return;
        var start = parts[0].Index;
        var end = parts[^1].Index + parts[^1].Value.Length;
        var name = value[start..end];
        if (name.EndsWith("'s") || name.EndsWith("’s")) name = name[..^2];
        if (name.Length < 2) return;
        spans.Add(new Span(index + start, name.Length, PHeuristicName, "NAME", "", name));
        _heuristicNames.Add(name);
        if (parts.Count > 1)
            foreach (var part in parts)
            {
                var pv = part.Value.EndsWith("'s") ? part.Value[..^2] : part.Value;
                if (pv.Length >= 3) _heuristicNames.Add(pv);
            }
    }

    private List<(int Start, int End)> DetectDates(string text, List<Span> spans)
    {
        var ranges = new List<(int Start, int End)>();
        var opt = _a.Options;
        var dobs = _persons.Where(p => p.Person.DateOfBirth.HasValue).Select(p => p.Person.DateOfBirth!.Value).ToHashSet();

        void Consider(Match m, IEnumerable<DateOnly> candidates, int year)
        {
            ranges.Add((m.Index, m.Index + m.Length));
            var before = text[Math.Max(0, m.Index - 45)..m.Index];
            var sensitive = opt.MaskAllDates
                            || candidates.Any(dobs.Contains)
                            || BirthContext.IsMatch(before)
                            || year < opt.Today.Year - 1;
            if (sensitive) spans.Add(new Span(m.Index, m.Length, PDate, "DATE", "", m.Value));
        }

        foreach (Match m in DateIso.Matches(text))
        {
            int y = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), d = int.Parse(m.Groups[3].Value);
            Consider(m, TryDate(y, mo, d), y);
        }
        foreach (Match m in DateNumeric.Matches(text))
        {
            int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[3].Value), y = int.Parse(m.Groups[4].Value);
            if (m.Groups[4].Length == 2) y += y > opt.Today.Year % 100 ? 1900 : 2000;
            var cands = TryDate(y, b, a).Concat(TryDate(y, a, b)).ToList();
            if (cands.Count == 0) continue; // not a date (e.g. a version number)
            Consider(m, cands, y);
        }
        foreach (Match m in DateTextual.Matches(text))
        {
            var y = int.Parse(m.Groups[3].Success ? m.Groups[3].Value : m.Groups[6].Value);
            IEnumerable<DateOnly> cands = DateTime.TryParse(m.Value.Replace(",", ""), CultureInfo.GetCultureInfo("en-GB"), DateTimeStyles.None, out var dt)
                ? [DateOnly.FromDateTime(dt)] : [];
            Consider(m, cands, y);
        }
        return ranges;
    }

    private static IEnumerable<DateOnly> TryDate(int y, int m, int d)
    {
        if (y is >= 1900 and <= 2100 && m is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, m))
            yield return new DateOnly(y, m, d);
    }

    private static bool IsValidNhsNumber(string digits)
    {
        if (digits.Length != 10) return false;
        var sum = 0;
        for (var i = 0; i < 9; i++) sum += (digits[i] - '0') * (10 - i);
        var check = 11 - sum % 11;
        if (check == 11) check = 0;
        return check != 10 && check == digits[9] - '0';
    }

    private static List<Span> Resolve(List<Span> spans)
    {
        var accepted = new List<Span>();
        foreach (var s in spans.OrderBy(s => s.Priority).ThenByDescending(s => s.Length).ThenBy(s => s.Start))
            if (!accepted.Any(a => s.Start < a.End && a.Start < s.End))
                accepted.Add(s);
        accepted.Sort((x, y) => x.Start.CompareTo(y.Start));
        return accepted;
    }

    // ------------------------------------------------------------------ public operations

    /// <summary>Replace every detected identifier with a stable placeholder. Safe to call for several texts of one request.</summary>
    public string Anonymize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        // Two passes: the first one may discover names (sign-off, self-introduction) that also occur earlier in the text.
        Detect(text);
        var spans = Resolve(Detect(text));
        var sb = new StringBuilder(text.Length);
        var pos = 0;
        foreach (var s in spans)
        {
            var token = s.Token.Length > 0 ? s.Token : GenericToken(s.Type, s.Surface);
            sb.Append(text, pos, s.Start - pos).Append(token);
            pos = s.End;
            if (_used.Add(token)) _usedOrder.Add(token);
        }
        sb.Append(text, pos, text.Length - pos);
        return sb.ToString();
    }

    private static readonly Regex TokenRegex = new(@"\[(?:[A-Za-z]+_\d+(?:_[A-Za-z]+)?|PRACTICE)\]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Put the real values back into text that came from the AI. Runs locally.</summary>
    public string Reidentify(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return TokenRegex.Replace(text, m => _tokenToOriginal.GetValueOrDefault(m.Value, m.Value));
    }

    /// <summary>Placeholders in AI output that we have no value for (the model invented them).</summary>
    public IReadOnlyList<string> UnknownTokens(string? text) =>
        string.IsNullOrEmpty(text) ? [] :
        TokenRegex.Matches(text).Select(m => m.Value).Where(t => !_tokenToOriginal.ContainsKey(t)).Distinct().ToList();

    /// <summary>
    /// Last line of defence before anything is sent: an independent check that no identifier we know about
    /// is still present in the outbound text. A failure blocks the request.
    /// </summary>
    public LeakCheckResult LeakCheck(string outbound)
    {
        var problems = new List<string>();
        var words = Anonymizer.WordRegex.Matches(outbound).Where(m => Cap(m.Value)).Select(m => TextNorm.Normalize(m.Value)).ToHashSet();
        var digitRuns = Regex.Matches(outbound, @"\d[\d \t.\-/()]*\d").Select(m => TextNorm.Digits(m.Value)).Where(d => d.Length >= 7).ToList();
        var lower = outbound.ToLowerInvariant();

        foreach (var (p, b) in _persons)
        {
            foreach (var v in TextNorm.Variants(p.LastName))
                if (v.Length >= 2 && words.Contains(v)) { problems.Add($"surname of {b} still present"); break; }
            if (p.Email is { Length: > 3 } e && lower.Contains(e.ToLowerInvariant())) problems.Add($"e-mail of {b} still present");
            if (p.NationalId is { Length: > 0 } id)
            {
                var d = TextNorm.Digits(id);
                if (d.Length >= 7 && digitRuns.Any(r => r.Contains(d))) problems.Add($"national ID of {b} still present");
            }
            if (p.Phone is { Length: > 0 } ph)
            {
                var d = TextNorm.Digits(ph);
                if (d.Length >= 9 && digitRuns.Any(r => r.Contains(d[^9..]))) problems.Add($"phone number of {b} still present");
            }
            if (p.DateOfBirth is { } dob)
                foreach (var f in new[] { "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd-MM-yyyy" })
                    if (outbound.Contains(dob.ToString(f, CultureInfo.InvariantCulture))) { problems.Add($"date of birth of {b} still present"); break; }
        }

        // Invariant: anonymising already-anonymised text must not find any hard identifier.
        foreach (var s in Resolve(Detect(outbound)))
            if (HardTypes.Contains(s.Type))
                problems.Add($"{s.Type.ToLowerInvariant()} pattern still present");

        return new LeakCheckResult(problems.Count == 0, problems.Distinct().ToList());
    }
}
