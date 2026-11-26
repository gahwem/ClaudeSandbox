using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PracticeMate.Api.Data;
using PracticeMate.Api.Privacy;

namespace PracticeMate.Api.Endpoints;

public static class Common
{
    public static object? Ref(this Patient? p) => p == null ? null : new { id = p.Id, name = p.FullName, externalId = p.ExternalId };

    public static int Age(this Patient p, DateOnly? on = null)
    {
        var today = on ?? DateOnly.FromDateTime(DateTime.Today);
        var age = today.Year - p.DateOfBirth.Year;
        if (p.DateOfBirth > today.AddYears(-age)) age--;
        return age;
    }

    /// <summary>Coarse age for prompts: enough for tone, not enough to identify.</summary>
    public static string AgeBand(this Patient p)
    {
        var age = p.Age();
        return age switch
        {
            < 2 => "infant",
            < 12 => "child under 12",
            < 18 => "12–17",
            >= 90 => "90 or older",
            _ => $"{age / 10 * 10}–{age / 10 * 10 + 9}",
        };
    }

    public static string[] SplitFlags(string? flags) =>
        string.IsNullOrEmpty(flags) ? [] : flags.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>Links an incoming message to a patient record using only local data.</summary>
public sealed class PatientMatcher(AppDb db)
{
    public async Task<Patient?> MatchAsync(string senderName, string senderContact, string text)
    {
        var patients = await db.Patients.ToListAsync();
        var sender = TextNorm.Normalize(senderName);
        bool NameIn(Patient p, string haystack) =>
            TextNorm.Variants(p.FirstName).Any(f => TextNorm.Variants(p.LastName).Any(l =>
                Regex.IsMatch(haystack, $@"\b{Regex.Escape(f)}\s+{Regex.Escape(l)}\b|\b{Regex.Escape(l)},?\s+{Regex.Escape(f)}\b")));

        var byName = patients.Where(p => NameIn(p, sender)).ToList();
        if (byName.Count == 1) return byName[0];

        var contact = senderContact.Trim().ToLowerInvariant();
        var digits = TextNorm.Digits(contact);
        var byContact = patients.Where(p =>
            (contact.Contains('@') && p.Email.Length > 0 && contact.Contains(p.Email.ToLowerInvariant())) ||
            (digits.Length >= 9 && TextNorm.Digits(p.Phone) is { Length: >= 9 } d && d[^9..] == digits[^9..])).ToList();
        if (byContact.Count == 1) return byContact[0];
        if (byContact.Count > 1)
            return byContact.FirstOrDefault(p => sender.Contains(TextNorm.Normalize(p.FirstName))) ?? byContact.OrderBy(p => p.DateOfBirth).First();

        var body = TextNorm.Normalize(text);
        var mentioned = patients.Where(p => NameIn(p, body)).ToList();
        if (mentioned.Count == 1) return mentioned[0];

        // "Mrs Meier called" – accept a titled surname only when it is unique in the practice.
        var titled = Regex.Matches(text, @"\b(?:Mr|Mrs|Ms|Miss|Herr|Frau|Madame|Monsieur)\.?\s+(\p{Lu}[\p{L}'\-]+)")
            .Select(m => TextNorm.Normalize(m.Groups[1].Value)).Distinct().ToList();
        var bySurname = patients.Where(p => titled.Contains(TextNorm.Normalize(p.LastName))).ToList();
        return bySurname.Count == 1 ? bySurname[0] : null;
    }
}
