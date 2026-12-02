namespace AnnualReview.Api.Domain;

public enum ItemKind { Rating, Text }

/// <summary>A 4-point scale (no middle value, so nobody can sit on the fence). Labels[0] is the value 1.</summary>
public sealed record Scale(string Key, string[] Labels);

/// <summary>
/// One question of the form. The employee and the manager answer the same question, worded for each of them.
/// "{prenom}" in a manager label is replaced with the employee's first name.
/// </summary>
public sealed record TemplateItem(
    string Key,
    ItemKind Kind,
    string Label,
    string SelfLabel,
    string ManagerLabel,
    string Help = "",
    string? ScaleKey = null,
    string[]? Prompts = null,
    bool Required = true);

public sealed record TemplateSection(string Key, string Title, string SelfIntro, string ManagerIntro, TemplateItem[] Items);

/// <summary>
/// The review form. Kept in code (versioned with the app) rather than in the database: changing the questions is a
/// deliberate decision for HR and the developers, not something to edit live during a campaign.
/// The "objectives" section is filled at run time with the employee's objectives for the year.
/// </summary>
public static class ReviewTemplate
{
    public const string ObjectivesSection = "objectives";
    public const string ObjectivePrefix = "obj:";

    public static readonly Scale Achievement = new("achievement", ["Non atteint", "Partiellement atteint", "Atteint", "Dépassé"]);
    public static readonly Scale Skill = new("skill", ["À développer", "En progression", "Maîtrisé", "Point fort"]);
    public static readonly Scale Satisfaction = new("satisfaction", ["Pas satisfaisant", "Plutôt pas satisfaisant", "Plutôt satisfaisant", "Très satisfaisant"]);

    public static readonly IReadOnlyDictionary<string, Scale> Scales =
        new[] { Achievement, Skill, Satisfaction }.ToDictionary(s => s.Key);

    public static readonly TemplateSection[] Sections =
    [
        new(ObjectivesSection, "Objectifs de l'année",
            "Pour chaque objectif fixé l'an dernier, indiquez dans quelle mesure il a été atteint et illustrez par des faits.",
            "Pour chaque objectif fixé l'an dernier, indiquez dans quelle mesure il a été atteint et illustrez par des faits.",
            []),

        new("skills", "Compétences et comportements",
            "Évaluez-vous honnêtement : l'entretien sert à comparer les regards, pas à obtenir la meilleure note.",
            "Appuyez chaque appréciation sur des situations concrètes de l'année.",
            [
                new("skill.quality", ItemKind.Rating, "Qualité du travail",
                    "La qualité de mon travail", "La qualité du travail de {prenom}",
                    "Fiabilité, précision, respect des standards et des délais.", "skill",
                    ["Sur quelle réalisation de l'année la qualité a-t-elle été la plus visible ?"]),
                new("skill.autonomy", ItemKind.Rating, "Organisation et autonomie",
                    "Mon organisation et mon autonomie", "L'organisation et l'autonomie de {prenom}",
                    "Priorisation, gestion du temps, capacité à avancer sans supervision rapprochée.", "skill",
                    ["Dans quelles situations un appui du manager a-t-il été nécessaire, et était-ce justifié ?"]),
                new("skill.collaboration", ItemKind.Rating, "Collaboration et communication",
                    "Ma collaboration et ma communication", "La collaboration et la communication de {prenom}",
                    "Travail en équipe, partage d'information, gestion des désaccords.", "skill",
                    ["Avec qui la collaboration est-elle la plus facile ? La plus difficile ? Pourquoi ?"]),
                new("skill.customer", ItemKind.Rating, "Orientation client",
                    "Mon orientation client", "L'orientation client de {prenom}",
                    "Écoute des besoins (clients internes ou externes), qualité du suivi.", "skill",
                    ["Quel retour client marquant (positif ou négatif) avez-vous eu cette année ?"]),
                new("skill.initiative", ItemKind.Rating, "Initiative et amélioration continue",
                    "Mon esprit d'initiative", "L'esprit d'initiative de {prenom}",
                    "Propositions d'amélioration, prise de responsabilités, curiosité.", "skill",
                    ["Quelle idée d'amélioration aimeriez-vous porter l'an prochain ?"]),
                new("skill.expertise", ItemKind.Rating, "Expertise métier",
                    "Mon expertise dans mon domaine", "L'expertise de {prenom} dans son domaine",
                    "Maîtrise technique ou métier, mise à jour des connaissances.", "skill",
                    ["Quelle compétence ferait la plus grande différence si elle était renforcée ?"]),
            ]),

        new("wellbeing", "Conditions de travail",
            "Ces questions portent sur votre situation, pas sur votre performance.",
            "Donnez votre perception de la situation de {prenom}.",
            [
                new("wellbeing.workload", ItemKind.Rating, "Charge de travail",
                    "Ma charge de travail est adaptée", "La charge de travail de {prenom} est adaptée",
                    "", "satisfaction",
                    ["Quelles périodes ou quelles tâches ont été les plus chargées ?", "Qu'est-ce qui pourrait être allégé, délégué ou abandonné ?"]),
                new("wellbeing.balance", ItemKind.Rating, "Équilibre vie professionnelle / privée",
                    "Mon équilibre entre vie professionnelle et privée", "L'équilibre vie professionnelle / privée de {prenom}",
                    "", "satisfaction",
                    ["Y a-t-il des contraintes d'horaire ou d'organisation dont nous devrions tenir compte ?"]),
                new("wellbeing.support", ItemKind.Rating, "Soutien et reconnaissance",
                    "Je me sens soutenu·e et reconnu·e", "{prenom} se sent soutenu·e et reconnu·e",
                    "Par le manager et par l'équipe.", "satisfaction",
                    ["À quel moment de l'année vous êtes-vous senti·e le plus soutenu·e ? Le moins ?"]),
            ]),

        new("development", "Bilan et développement",
            "Quelques lignes suffisent : ce sont des points d'entrée pour la discussion.",
            "Quelques lignes suffisent : ce sont des points d'entrée pour la discussion.",
            [
                new("dev.achievements", ItemKind.Text, "Réalisations marquantes",
                    "De quelles réalisations de l'année êtes-vous le plus fier ou la plus fière ?",
                    "Quelles réalisations de {prenom} retenez-vous de l'année ?",
                    Prompts: ["Qu'est-ce qui a rendu ces réussites possibles ?"]),
                new("dev.difficulties", ItemKind.Text, "Difficultés rencontrées",
                    "Quelles difficultés avez-vous rencontrées, et qu'est-ce qui vous aurait aidé ?",
                    "Quelles difficultés avez-vous observées, et quel soutien auriez-vous pu apporter ?",
                    Prompts: ["Ces difficultés sont-elles derrière nous ou encore d'actualité ?"],
                    Required: false),
                new("dev.training", ItemKind.Text, "Formation et accompagnement",
                    "De quelles formations ou de quel accompagnement auriez-vous besoin ?",
                    "Quelles formations ou quel accompagnement recommanderiez-vous pour {prenom} ?",
                    Prompts: ["Quelle est la priorité n° 1 pour l'année à venir ?", "Formation formelle, mentorat ou mise en situation : qu'est-ce qui conviendrait le mieux ?"],
                    Required: false),
                new("dev.aspirations", ItemKind.Text, "Perspectives d'évolution",
                    "Comment voyez-vous votre évolution dans les 2 à 3 prochaines années ?",
                    "Quelles perspectives d'évolution voyez-vous pour {prenom} ?",
                    Prompts: ["Qu'est-ce qui vous donne le plus d'énergie dans votre travail actuel ?", "Quelle première étape concrète pourrait-on prévoir cette année ?"]),
                new("dev.manager", ItemKind.Text, "Relation avec le manager",
                    "Que pourrait faire votre manager pour mieux vous soutenir ?",
                    "Que pourriez-vous faire pour mieux soutenir {prenom} ?",
                    Prompts: ["Le rythme et la forme de nos échanges vous conviennent-ils ?"],
                    Required: false),
            ]),

        new("overall", "Appréciation générale",
            "Votre regard d'ensemble sur l'année.",
            "Votre regard d'ensemble sur l'année de {prenom}.",
            [
                new("overall.rating", ItemKind.Rating, "Appréciation globale",
                    "Globalement, mon année a été…", "Globalement, l'année de {prenom} a été…",
                    "Synthèse de l'atteinte des objectifs et des compétences.", "achievement"),
                new("overall.comment", ItemKind.Text, "Commentaire général",
                    "En quelques mots, comment résumeriez-vous votre année ?",
                    "En quelques mots, comment résumeriez-vous l'année de {prenom} ?"),
            ]),
    ];

    public static TemplateItem? FindItem(string key) =>
        Sections.SelectMany(s => s.Items).FirstOrDefault(i => i.Key == key);

    public static string FirstName(string displayName)
    {
        var name = displayName.Trim();
        var space = name.IndexOf(' ');
        return space > 0 ? name[..space] : name;
    }

    public static string Personalize(string text, string displayName)
    {
        var first = FirstName(displayName);
        // French elision: "de Elodie" → "d'Elodie".
        if (first.Length > 0 && "AEIOUYÉÈÊÂÎÔHaeiouyéèêâîôh".Contains(first[0]))
            text = text.Replace("de {prenom}", "d'{prenom}");
        return text.Replace("{prenom}", first);
    }

    /// <summary>An objective is evaluated like any other rating question.</summary>
    public static TemplateItem ObjectiveItem(int objectiveId, string title, string successMeasure) =>
        new(ObjectivePrefix + objectiveId, ItemKind.Rating, title, title, title,
            string.IsNullOrWhiteSpace(successMeasure) ? "" : "Mesure du succès : " + successMeasure,
            "achievement",
            ["Quels résultats concrets montrent l'atteinte (ou non) de cet objectif ?", "Des éléments extérieurs ont-ils facilité ou freiné sa réalisation ?"]);
}
