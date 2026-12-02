namespace AnnualReview.Api.Domain;

public enum Alignment
{
    /// <summary>Free-text question: nothing to compare numerically.</summary>
    NotApplicable,
    /// <summary>At least one side did not answer.</summary>
    Missing,
    Aligned,
    /// <summary>One step apart on the 4-point scale.</summary>
    Slight,
    /// <summary>Two steps or more apart.</summary>
    Major,
}

/// <param name="Gap">Self rating minus manager rating (positive: the employee sees it more favourably).</param>
/// <param name="Attention">A low rating on a well-being question, or the lowest value anywhere: worth raising even without a gap.</param>
public sealed record GuideResult(Alignment Alignment, int? Gap, bool Attention, string Headline, string[] Prompts);

/// <summary>
/// Turns the two evaluations into a discussion guide: where the two views differ, and which open questions help
/// understand why. Deterministic rules, no AI: the same answers always give the same guide.
/// </summary>
public static class MeetingGuide
{
    public static readonly string[] OpeningPrompts =
    [
        "Rappeler le déroulé : nous allons comparer nos deux regards, comprendre les écarts et convenir ensemble des suites. Il ne s'agit pas de négocier une note.",
        "En quelques mots, comment s'est passée cette année pour vous ?",
        "Qu'est-ce qui vous a donné le plus d'énergie ? Le moins ?",
        "Y a-t-il un sujet que vous tenez absolument à aborder aujourd'hui ?",
    ];

    public static readonly string[] NextObjectivesPrompts =
    [
        "Quels sont les 2 ou 3 résultats les plus importants attendus l'année prochaine ?",
        "Pour chaque objectif : comment saurons-nous qu'il est atteint (mesure, échéance) ?",
        "Quels moyens ou quel soutien sont nécessaires pour y arriver ?",
        "Un des objectifs peut-il porter sur le développement (formation, nouvelle responsabilité) ?",
    ];

    public static readonly string[] ConclusionPrompts =
    [
        "Qu'est-ce que vous retenez de cet échange ?",
        "Y a-t-il quelque chose que nous n'avons pas abordé et qui compte pour vous ?",
        "À quel moment faisons-nous un point intermédiaire sur les objectifs (par ex. dans 6 mois) ?",
    ];

    static readonly string[] TextComparisonPrompts =
    [
        "Qu'est-ce qui vous surprend ou vous rejoint dans la réponse de l'autre ?",
    ];

    public static GuideResult Analyse(TemplateItem item, string sectionKey, int? self, int? manager)
    {
        var specific = item.Prompts ?? [];

        if (item.Kind == ItemKind.Text)
            return new(Alignment.NotApplicable, null, false, "Réponses libres à mettre en regard", [.. specific, .. TextComparisonPrompts]);

        if (self is null || manager is null)
            return new(Alignment.Missing, null, false, "Une des deux évaluations manque",
                [.. specific, "Faisons le point ensemble sur cette question qui n'a pas été évaluée des deux côtés."]);

        var gap = self.Value - manager.Value;
        var low = Math.Min(self.Value, manager.Value);
        var attention = low == 1 || (sectionKey == "wellbeing" && low <= 2);

        var (alignment, headline, gapPrompts) = Math.Abs(gap) switch
        {
            0 when self >= 3 => (Alignment.Aligned, "Regards alignés : point fort partagé", new[]
            {
                "Qu'est-ce qui fonctionne particulièrement bien ici ?",
                "Comment capitaliser sur ce point fort (partage, mentorat, nouvelle responsabilité) ?",
            }),
            0 => (Alignment.Aligned, "Regards alignés : axe de progrès partagé", new[]
            {
                "Vous partagez le même constat : quelles en sont les causes principales ?",
                "Quel soutien concret (formation, accompagnement, organisation) aiderait le plus ?",
                "Comment saurons-nous dans six mois que la situation s'est améliorée ?",
            }),
            1 when gap > 0 => (Alignment.Slight, "Léger écart : le collaborateur se voit un peu plus haut", new[]
            {
                "Quel exemple illustre le mieux votre appréciation ?",
                "Qu'est-ce qui a conduit le manager à une appréciation un peu plus réservée ?",
            }),
            1 => (Alignment.Slight, "Léger écart : le manager voit plus haut", new[]
            {
                "Qu'est-ce qui vous a fait hésiter à vous situer plus haut ?",
                "Quelles réussites le manager a-t-il en tête sur ce point ?",
            }),
            _ when gap > 0 => (Alignment.Major, "Écart important : le collaborateur se voit nettement plus haut", new[]
            {
                "Quels exemples concrets appuient votre appréciation ?",
                "Quels faits précis ont conduit le manager à son appréciation ?",
                "Y a-t-il des réalisations qui n'ont pas été visibles pour le manager ? Pourquoi ?",
                "Les attentes sur ce point étaient-elles claires et partagées en début d'année ?",
                "Que faudrait-il concrètement pour que vos deux regards se rejoignent l'an prochain ?",
            }),
            _ => (Alignment.Major, "Écart important : le manager voit nettement plus haut", new[]
            {
                "Vous vous évaluez plus sévèrement : qu'est-ce qui vous fait douter sur ce point ?",
                "Quelles réussites concrètes le manager retient-il ?",
                "Le niveau d'exigence que vous vous fixez est-il le même que celui attendu ?",
                "Quel retour vous aurait aidé à mieux percevoir votre contribution en cours d'année ?",
            }),
        };

        if (attention)
            headline += " · point d'attention";

        return new(alignment, gap, attention, headline, [.. gapPrompts, .. specific]);
    }

    /// <summary>Sort order inside a step: biggest gaps and attention points first, then the original order.</summary>
    public static int Priority(GuideResult g) => g.Alignment switch
    {
        Alignment.Major => 0,
        Alignment.Missing => 1,
        _ when g.Attention => 1,
        Alignment.Slight => 2,
        _ => 3,
    };
}
