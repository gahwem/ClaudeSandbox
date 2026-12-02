using AnnualReview.Api.Domain;
using AnnualReview.Api.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace AnnualReview.Api.Data;

/// <summary>
/// Demo data on top of the demo directory: last year's objectives and an open campaign with reviews at every stage,
/// so each screen can be tried by logging in as different people. Runs only once, on an empty database.
/// </summary>
public static class DemoSeed
{
    public static async Task SeedAsync(AppDb db, int year)
    {
        if (await db.Campaigns.AnyAsync()) return;
        var people = await db.Employees.ToDictionaryAsync(e => e.Login);
        if (!people.ContainsKey("lgerber")) return; // not the demo directory

        var campaign = new Campaign
        {
            Year = year,
            Title = $"Entretiens annuels {year}",
            Status = CampaignStatus.Open,
            SelfDeadline = new DateOnly(year, 12, 12),
            ManagerDeadline = new DateOnly(year, 12, 19),
            MeetingDeadline = new DateOnly(year + 1, 1, 31),
            CreatedAt = DateTime.UtcNow.AddDays(-10),
        };
        db.Campaigns.Add(campaign);

        // Objectives agreed last year, evaluated in this campaign.
        var objectives = new Dictionary<string, (string Title, string Measure)[]>
        {
            ["lgerber"] = [("Migrer l'API de facturation vers .NET 10", "En production avant fin septembre, sans incident majeur"),
                           ("Accompagner l'arrivée de deux nouveaux développeurs", "Autonomes sur le cycle de livraison en 3 mois")],
            ["ajaquet"] = [("Prendre en charge le module de planification", "Référente du module, 80 % des tickets traités sans escalade"),
                           ("Suivre une formation sur l'accessibilité web", "Formation suivie et checklist appliquée aux nouveaux écrans")],
            ["tbonvin"] = [("Augmenter la couverture de tests du back-office", "Couverture > 70 % sur les services critiques")],
            ["ecurchod"] = [("Automatiser les déploiements de recette", "Déploiement en un clic, moins de 10 minutes")],
            ["kperrin"] = [("Réduire le délai de première réponse", "Moins de 4 heures ouvrées pour 90 % des tickets"),
                           ("Rédiger la base de connaissances des incidents fréquents", "20 articles publiés")],
            ["jmeylan"] = [("Former les utilisateurs au nouveau poste de travail", "Toutes les équipes formées avant juin")],
            ["rdubois"] = [("Mettre en place la supervision des serveurs", "Alertes actives sur 100 % des serveurs de production")],
            ["mfavre"] = [("Structurer la feuille de route technique", "Feuille de route validée par la direction au T1")],
            ["srochat"] = [("Mesurer la satisfaction des utilisateurs", "Enquête trimestrielle en place")],
            ["nberset"] = [("Digitaliser les entretiens annuels", "Campagne réalisée dans le nouvel outil")],
        };
        foreach (var (login, list) in objectives)
            for (var i = 0; i < list.Length; i++)
                db.Objectives.Add(new Objective { EmployeeId = people[login].Id, Year = year, Title = list[i].Title, SuccessMeasure = list[i].Measure, Position = i });

        await db.SaveChangesAsync();
        await HrEndpoints.CreateMissingReviewsAsync(db, campaign);

        var reviews = await db.Reviews.Include(r => r.Employee).Include(r => r.Answers).Where(r => r.CampaignId == campaign.Id).ToDictionaryAsync(r => r.Employee.Login);
        var objectiveIds = await db.Objectives.Where(o => o.Year == year).GroupBy(o => o.EmployeeId)
            .ToDictionaryAsync(g => g.Key, g => g.OrderBy(o => o.Position).Select(o => o.Id).ToList());

        // Luca: both evaluations submitted, with real gaps to discuss → best demo of the meeting mode.
        Fill(reviews["lgerber"], Side.Self, objectiveIds, [4, 4], [4, 3, 3, 3, 4, 4], [2, 2, 3], 4, new()
        {
            ["dev.achievements"] = "La migration de l'API de facturation livrée en août, sans interruption de service. J'ai aussi monté l'atelier de revue de code hebdomadaire.",
            ["dev.difficulties"] = "Beaucoup de sollicitations en parallèle de la migration : difficile de dire non.",
            ["dev.training"] = "Une formation en architecture logicielle (DDD) et un peu de gestion de projet.",
            ["dev.aspirations"] = "J'aimerais évoluer vers un rôle de lead technique.",
            ["dev.manager"] = "Plus de visibilité sur les priorités à 3 mois pour pouvoir mieux planifier.",
            ["overall.comment"] = "Une année intense mais très riche, je suis fier de la migration.",
        }, submitted: true);
        Fill(reviews["lgerber"], Side.Manager, objectiveIds, [4, 2], [4, 2, 3, 3, 3, 4], [2, 3, 3], 3, new()
        {
            ["dev.achievements"] = "Migration de l'API de facturation exemplaire. Très bon niveau technique.",
            ["dev.difficulties"] = "L'accompagnement des deux arrivants a été irrégulier : Alice a souvent dû chercher de l'aide ailleurs.",
            ["dev.training"] = "Formation au leadership / mentorat avant toute évolution vers un rôle de lead.",
            ["dev.aspirations"] = "Le rôle de lead technique est réaliste à 18–24 mois, si la dimension accompagnement progresse.",
            ["dev.manager"] = "Prévoir des points mensuels plus réguliers.",
            ["overall.comment"] = "Très bonne année sur le plan technique ; l'enjeu de l'an prochain est la transmission.",
        }, submitted: true);

        // Alice: self submitted, manager still drafting.
        Fill(reviews["ajaquet"], Side.Self, objectiveIds, [3, 3], [3, 3, 4, 3, 2, 3], [3, 3, 2], 3, new()
        {
            ["dev.achievements"] = "Reprise du module de planification.",
            ["dev.aspirations"] = "Approfondir le front-end et l'accessibilité.",
            ["overall.comment"] = "Bonne première année complète.",
        }, submitted: true);
        Fill(reviews["ajaquet"], Side.Manager, objectiveIds, [3, null], [3, 3, null, null, null, null], [null, null, null], null, new(), submitted: false);

        // Thomas: started his self-evaluation.
        Fill(reviews["tbonvin"], Side.Self, objectiveIds, [2], [3, 3, null, null, null, null], [null, null, null], null, new(), submitted: false);

        // Julie: both submitted, mostly aligned.
        Fill(reviews["jmeylan"], Side.Self, objectiveIds, [3], [3, 3, 4, 4, 3, 3], [2, 3, 3], 3, new()
        {
            ["dev.achievements"] = "Toutes les équipes formées au nouveau poste de travail en mai.",
            ["dev.aspirations"] = "Me spécialiser dans la sécurité du poste de travail.",
            ["overall.comment"] = "Année chargée mais positive.",
        }, submitted: true);
        Fill(reviews["jmeylan"], Side.Manager, objectiveIds, [4], [3, 3, 4, 4, 3, 3], [2, 3, 3], 3, new()
        {
            ["dev.achievements"] = "Formation des équipes en avance sur le planning, très bons retours.",
            ["dev.aspirations"] = "La sécurité du poste de travail est une bonne piste ; formation à prévoir.",
            ["overall.comment"] = "Très bonne année, fiable et appréciée des utilisateurs.",
        }, submitted: true);

        // Karim: meeting done, signed by the manager, waiting for Karim's signature.
        var karim = reviews["kperrin"];
        Fill(karim, Side.Self, objectiveIds, [3, 2], [3, 3, 3, 4, 3, 3], [3, 3, 3], 3, new()
        {
            ["dev.achievements"] = "Délai de première réponse tenu presque toute l'année.",
            ["dev.aspirations"] = "Rester au support et devenir référent réseau.",
            ["overall.comment"] = "Bonne année.",
        }, submitted: true);
        Fill(karim, Side.Manager, objectiveIds, [3, 3], [3, 3, 3, 4, 2, 3], [3, 3, 3], 3, new()
        {
            ["dev.achievements"] = "Objectif de délai atteint, base de connaissances bien lancée (17 articles).",
            ["dev.aspirations"] = "Référent réseau : oui, avec une certification.",
            ["overall.comment"] = "Solide et apprécié.",
        }, submitted: true);
        karim.MeetingStatus = MeetingStatus.Completed;
        karim.MeetingStartedAt = DateTime.UtcNow.AddDays(-3);
        karim.MeetingCompletedAt = DateTime.UtcNow.AddDays(-3).AddHours(1);
        karim.MeetingSummary = "Année réussie. Objectif de délai atteint. Base de connaissances à terminer. Karim souhaite devenir référent réseau : certification prévue au premier semestre.";
        karim.ManagerSignedAt = DateTime.UtcNow.AddDays(-2);
        Meeting(karim, "overall.rating", 3, "Appréciation « Atteint » convenue.");
        Meeting(karim, "skill.initiative", 3, "Karim propose beaucoup d'idées en réunion d'équipe, Sophie ne l'avait pas perçu ainsi.");
        db.Objectives.Add(new Objective { EmployeeId = karim.EmployeeId, Year = year + 1, Title = "Obtenir la certification réseau", SuccessMeasure = "Certification obtenue avant fin juin", CreatedInReviewId = karim.Id });

        // Marc (as an employee of Claire): self submitted.
        Fill(reviews["mfavre"], Side.Self, objectiveIds, [3], [3, 3, 3, 3, 3, 3], [2, 2, 3], 3, new()
        {
            ["dev.achievements"] = "Feuille de route validée en février.",
            ["dev.aspirations"] = "Développer l'équipe.",
            ["overall.comment"] = "Année de structuration.",
        }, submitted: true);

        await db.SaveChangesAsync();
    }

    static readonly string[] Skills = ["skill.quality", "skill.autonomy", "skill.collaboration", "skill.customer", "skill.initiative", "skill.expertise"];
    static readonly string[] Wellbeing = ["wellbeing.workload", "wellbeing.balance", "wellbeing.support"];

    static void Fill(Review r, Side side, Dictionary<int, List<int>> objectiveIds, int?[] objectives, int?[] skills, int?[] wellbeing, int? overall,
        Dictionary<string, string> texts, bool submitted)
    {
        var ids = objectiveIds.GetValueOrDefault(r.EmployeeId) ?? [];
        for (var i = 0; i < objectives.Length && i < ids.Count; i++) Set(r, side, ReviewTemplate.ObjectivePrefix + ids[i], objectives[i], "");
        for (var i = 0; i < skills.Length; i++) Set(r, side, Skills[i], skills[i], "");
        for (var i = 0; i < wellbeing.Length; i++) Set(r, side, Wellbeing[i], wellbeing[i], "");
        Set(r, side, "overall.rating", overall, "");
        foreach (var (key, text) in texts) Set(r, side, key, null, text);

        var status = submitted ? FormStatus.Submitted : FormStatus.Draft;
        var at = submitted ? DateTime.UtcNow.AddDays(-5) : (DateTime?)null;
        if (side == Side.Self) { r.SelfStatus = status; r.SelfSubmittedAt = at; }
        else { r.ManagerStatus = status; r.ManagerSubmittedAt = at; }
    }

    static void Set(Review r, Side side, string key, int? rating, string text)
    {
        if (rating == null && text.Length == 0) return;
        r.Answers.Add(new Answer { Side = side, ItemKey = key, Rating = rating, Text = text, UpdatedAt = DateTime.UtcNow });
    }

    static void Meeting(Review r, string key, int? rating, string notes) =>
        r.Answers.Add(new Answer { Side = Side.Meeting, ItemKey = key, Rating = rating, Text = notes, Discussed = true, UpdatedAt = DateTime.UtcNow });
}
