using System.Text.RegularExpressions;

namespace PracticeMate.Api.Privacy;

/// <summary>
/// Local, rule-based safety net that runs on every incoming message before (and independently of) any AI.
/// It exists so that a possibly urgent message is surfaced to staff even if the AI is offline, blocked or wrong.
/// It is a prompt for a human to look, not a clinical assessment.
/// </summary>
public static class RedFlagDetector
{
    private static readonly (string Label, Regex Pattern)[] Rules =
    [
        ("chest pain", R(@"chest (pain|tight|pressure)|pain in (my|the|his|her) chest|brustschmerz|douleur (à la|dans la) poitrine")),
        ("breathing difficulty", R(@"can'?t breathe|cannot breathe|short(ness)? of breath|struggling to breathe|difficulty breathing|atemnot")),
        ("possible stroke", R(@"face (is )?droop|slurred speech|sudden weakness|can'?t move (my|his|her) (arm|leg)|stroke")),
        ("self-harm or suicide", R(@"suicid|kill myself|end my life|self[- ]harm|don'?t want to (live|be here)|overdose")),
        ("severe bleeding", R(@"(heavy|severe|won'?t stop) bleeding|bleeding (heavily|a lot)|coughing (up )?blood|vomiting blood|blood in (my )?(stool|vomit)")),
        ("severe allergic reaction", R(@"anaphyla|throat (is )?(swelling|closing)|swollen (tongue|lips|throat)")),
        ("loss of consciousness", R(@"collapsed|passed out|unconscious|unresponsive|fainted|seizure|fitting")),
        ("safeguarding concern", R(@"being (hit|abused|hurt) by|afraid of (my|her|his) (partner|husband|wife|father|mother)|not safe at home|domestic (abuse|violence)")),
        ("unwell infant", R(@"baby (is )?(floppy|not feeding|not waking)|infant .{0,20}(fever|floppy)")),
    ];

    private static Regex R(string p) => new(p, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyList<string> Detect(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : Rules.Where(r => r.Pattern.IsMatch(text)).Select(r => r.Label).ToList();
}
