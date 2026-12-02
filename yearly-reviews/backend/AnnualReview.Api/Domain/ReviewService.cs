using AnnualReview.Api.Data;
using AnnualReview.Api.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace AnnualReview.Api.Domain;

public sealed record PersonDto(int Id, string DisplayName, string Title, string Department);

public sealed record ReviewHeaderDto(
    int Id,
    int Year,
    string CampaignTitle,
    CampaignStatus CampaignStatus,
    DateOnly SelfDeadline,
    DateOnly ManagerDeadline,
    DateOnly MeetingDeadline,
    PersonDto Employee,
    PersonDto Manager,
    FormStatus SelfStatus,
    DateTime? SelfSubmittedAt,
    FormStatus ManagerStatus,
    DateTime? ManagerSubmittedAt,
    MeetingStatus MeetingStatus,
    DateTime? MeetingStartedAt,
    DateTime? MeetingCompletedAt,
    DateTime? EmployeeSignedAt,
    DateTime? ManagerSignedAt,
    ReviewPermissions Permissions);

public sealed record FormItemDto(string Key, ItemKind Kind, string Label, string Question, string Help, string? Scale, bool Required, int? Rating, string Text);
public sealed record FormSectionDto(string Key, string Title, string Intro, List<FormItemDto> Items);
public sealed record FormDto(ReviewHeaderDto Review, Side Side, bool Editable, List<FormSectionDto> Sections, int Answered, int RequiredCount);

public sealed record AnswerInput(string Key, int? Rating, string? Text);

public sealed record SideAnswerDto(int? Rating, string Text);
public sealed record MeetingAnswerDto(int? Rating, string Text, bool Discussed, int[] CheckedPrompts);

public sealed record MeetingItemDto(
    string Key,
    ItemKind Kind,
    string Label,
    string SelfQuestion,
    string ManagerQuestion,
    string Help,
    string? Scale,
    SideAnswerDto? Self,
    SideAnswerDto? Manager,
    int? Gap,
    Alignment Alignment,
    bool Attention,
    string Headline,
    string[] Prompts,
    MeetingAnswerDto Meeting);

public sealed record MeetingStepDto(string Key, string Title, string Intro, string[] Prompts, string? NoteKey, MeetingAnswerDto? Note, List<MeetingItemDto> Items);

public sealed record ObjectiveDto(int Id, string Title, string SuccessMeasure, int Position);
public sealed record ObjectiveInput(string Title, string? SuccessMeasure);

public sealed record MeetingStatsDto(int Total, int Discussed, int Major, int Slight, int Aligned, int Attention, double? AverageSelf, double? AverageManager);

public sealed record MeetingDto(
    ReviewHeaderDto Review,
    List<MeetingStepDto> Steps,
    int NextYear,
    List<ObjectiveDto> NextObjectives,
    string Summary,
    string EmployeeFinalComment,
    MeetingStatsDto Stats);

public sealed record MeetingItemInput(string Key, int? Rating, string? Text, bool? Discussed, int[]? CheckedPrompts);

/// <summary>Everything that reads or changes one review, with the access rules applied.</summary>
public sealed class ReviewService(AppDb db)
{
    public const int MaxText = 4000;

    public async Task<Review> LoadAsync(int id, bool withAnswers = true)
    {
        IQueryable<Review> q = db.Reviews.Include(r => r.Campaign).Include(r => r.Employee).Include(r => r.Manager);
        if (withAnswers) q = q.Include(r => r.Answers);
        return await q.FirstOrDefaultAsync(r => r.Id == id) ?? throw new NotFoundException("Entretien introuvable.");
    }

    public static PersonDto Person(Employee e) => new(e.Id, e.DisplayName, e.Title, e.Department);

    public static ReviewHeaderDto Header(Review r, ReviewPermissions p) => new(
        r.Id, r.Campaign.Year, r.Campaign.Title, r.Campaign.Status,
        r.Campaign.SelfDeadline, r.Campaign.ManagerDeadline, r.Campaign.MeetingDeadline,
        Person(r.Employee), Person(r.Manager),
        r.SelfStatus, r.SelfSubmittedAt, r.ManagerStatus, r.ManagerSubmittedAt,
        r.MeetingStatus, r.MeetingStartedAt, r.MeetingCompletedAt,
        r.EmployeeSignedAt, r.ManagerSignedAt, p);

    public static ReviewPermissions Access(Review r, Employee me)
    {
        var p = ReviewPermissions.For(r, me);
        if (p.Role == ReviewRole.None) throw new ForbiddenException("Cet entretien ne vous concerne pas.");
        return p;
    }

    // ---------------------------------------------------------------- form (self or manager)

    /// <summary>The template with the objectives section filled with this employee's objectives for the campaign year.</summary>
    public async Task<List<(TemplateSection Section, TemplateItem[] Items)>> ResolveAsync(Review r)
    {
        var objectives = await db.Objectives
            .Where(o => o.EmployeeId == r.EmployeeId && o.Year == r.Campaign.Year)
            .OrderBy(o => o.Position).ThenBy(o => o.Id).ToListAsync();

        var result = new List<(TemplateSection, TemplateItem[])>();
        foreach (var s in ReviewTemplate.Sections)
        {
            var items = s.Key == ReviewTemplate.ObjectivesSection
                ? objectives.Select(o => ReviewTemplate.ObjectiveItem(o.Id, o.Title, o.SuccessMeasure)).ToArray()
                : s.Items;
            if (items.Length > 0) result.Add((s, items));
        }
        return result;
    }

    public async Task<FormDto> GetFormAsync(int id, Side side, Employee me)
    {
        if (side == Side.Meeting) throw new ValidationException("Utilisez le mode réunion.");
        var r = await LoadAsync(id);
        var p = Access(r, me);
        var canSee = side == Side.Self ? p.CanSeeSelf : p.CanSeeManager;
        if (!canSee)
            throw new ForbiddenException(side == Side.Self
                ? "L'autoévaluation sera visible au début de l'entretien."
                : "L'évaluation du manager sera visible au début de l'entretien.");

        var editable = side == Side.Self ? p.CanEditSelf : p.CanEditManager;
        var answers = r.Answers.Where(a => a.Side == side).ToDictionary(a => a.ItemKey);
        var name = r.Employee.DisplayName;

        var sections = new List<FormSectionDto>();
        int answered = 0, required = 0;
        foreach (var (s, items) in await ResolveAsync(r))
        {
            var dtos = new List<FormItemDto>();
            foreach (var i in items)
            {
                answers.TryGetValue(i.Key, out var a);
                var question = ReviewTemplate.Personalize(side == Side.Self ? i.SelfLabel : i.ManagerLabel, name);
                dtos.Add(new FormItemDto(i.Key, i.Kind, i.Label, question, i.Help, i.ScaleKey, i.Required, a?.Rating, a?.Text ?? ""));
                if (i.Required)
                {
                    required++;
                    if (IsAnswered(i, a)) answered++;
                }
            }
            sections.Add(new FormSectionDto(s.Key, s.Title, ReviewTemplate.Personalize(side == Side.Self ? s.SelfIntro : s.ManagerIntro, name), dtos));
        }
        return new FormDto(Header(r, p), side, editable, sections, answered, required);
    }

    static bool IsAnswered(TemplateItem i, Answer? a) =>
        a != null && (i.Kind == ItemKind.Rating ? a.Rating != null : !string.IsNullOrWhiteSpace(a.Text));

    public async Task SaveAnswersAsync(int id, Side side, Employee me, IReadOnlyList<AnswerInput> inputs)
    {
        var r = await LoadAsync(id);
        var p = Access(r, me);
        if (!(side == Side.Self ? p.CanEditSelf : side == Side.Manager && p.CanEditManager))
            throw new ConflictException("Cette évaluation n'est plus modifiable.");

        var items = (await ResolveAsync(r)).SelectMany(s => s.Items).ToDictionary(i => i.Key);
        foreach (var input in inputs)
        {
            if (!items.TryGetValue(input.Key, out var item)) throw new ValidationException($"Question inconnue : {input.Key}");
            Upsert(r, side, item, input.Rating, input.Text);
        }

        if (side == Side.Self && r.SelfStatus == FormStatus.NotStarted) r.SelfStatus = FormStatus.Draft;
        if (side == Side.Manager && r.ManagerStatus == FormStatus.NotStarted) r.ManagerStatus = FormStatus.Draft;
        await db.SaveChangesAsync();
    }

    static Answer Upsert(Review r, Side side, TemplateItem? item, int? rating, string? text, string? key = null)
    {
        key ??= item!.Key;
        if (rating != null && (item == null || item.Kind != ItemKind.Rating || rating < 1 || rating > 4))
            throw new ValidationException("Appréciation invalide : une valeur de 1 à 4 est attendue.");
        if (text?.Length > MaxText) throw new ValidationException($"Texte trop long ({MaxText} caractères au maximum).");

        var a = r.Answers.FirstOrDefault(x => x.Side == side && x.ItemKey == key);
        if (a == null)
        {
            a = new Answer { ReviewId = r.Id, Side = side, ItemKey = key };
            r.Answers.Add(a);
        }
        if (item?.Kind == ItemKind.Rating) a.Rating = rating;
        if (text != null) a.Text = text.Trim();
        a.UpdatedAt = DateTime.UtcNow;
        return a;
    }

    public async Task SubmitAsync(int id, Side side, Employee me)
    {
        var r = await LoadAsync(id);
        var p = Access(r, me);
        if (!(side == Side.Self ? p.CanEditSelf : side == Side.Manager && p.CanEditManager))
            throw new ConflictException("Cette évaluation n'est plus modifiable.");

        var answers = r.Answers.Where(a => a.Side == side).ToDictionary(a => a.ItemKey);
        var missing = (await ResolveAsync(r)).SelectMany(s => s.Items)
            .Where(i => i.Required && !IsAnswered(i, answers.GetValueOrDefault(i.Key)))
            .Select(i => i.Label).ToList();
        if (missing.Count > 0)
            throw new ValidationException("Certaines questions obligatoires n'ont pas de réponse.", new { missing });

        if (side == Side.Self) { r.SelfStatus = FormStatus.Submitted; r.SelfSubmittedAt = DateTime.UtcNow; }
        else { r.ManagerStatus = FormStatus.Submitted; r.ManagerSubmittedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync();
    }

    // ---------------------------------------------------------------- meeting

    public async Task StartMeetingAsync(int id, Employee me)
    {
        var r = await LoadAsync(id, withAnswers: false);
        var p = Access(r, me);
        if (!p.CanStartMeeting)
            throw new ConflictException(r.MeetingStatus != MeetingStatus.NotStarted
                ? "L'entretien a déjà commencé."
                : "L'entretien peut commencer lorsque les deux évaluations sont soumises.");
        r.MeetingStatus = MeetingStatus.InProgress;
        r.MeetingStartedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task<MeetingDto> GetMeetingAsync(int id, Employee me)
    {
        var r = await LoadAsync(id);
        var p = Access(r, me);
        if (!p.CanViewMeeting) throw new ForbiddenException("L'entretien n'a pas encore commencé.");

        var name = r.Employee.DisplayName;
        var bySide = r.Answers.ToLookup(a => a.Side);
        var self = bySide[Side.Self].ToDictionary(a => a.ItemKey);
        var manager = bySide[Side.Manager].ToDictionary(a => a.ItemKey);
        var meeting = bySide[Side.Meeting].ToDictionary(a => a.ItemKey);

        MeetingAnswerDto MeetingAnswer(string key) => meeting.TryGetValue(key, out var a)
            ? new MeetingAnswerDto(a.Rating, a.Text, a.Discussed, ParseChecked(a.CheckedPrompts))
            : new MeetingAnswerDto(null, "", false, []);

        MeetingItemDto Item(TemplateSection s, TemplateItem i)
        {
            self.TryGetValue(i.Key, out var sa);
            manager.TryGetValue(i.Key, out var ma);
            var guide = MeetingGuide.Analyse(i, s.Key, sa?.Rating, ma?.Rating);
            return new MeetingItemDto(
                i.Key, i.Kind, i.Label,
                ReviewTemplate.Personalize(i.SelfLabel, name), ReviewTemplate.Personalize(i.ManagerLabel, name),
                i.Help, i.ScaleKey,
                sa == null ? null : new SideAnswerDto(sa.Rating, sa.Text),
                ma == null ? null : new SideAnswerDto(ma.Rating, ma.Text),
                guide.Gap, guide.Alignment, guide.Attention, guide.Headline, guide.Prompts,
                MeetingAnswer(i.Key));
        }

        var resolved = await ResolveAsync(r);
        var steps = new List<MeetingStepDto>
        {
            new("opening", "Ouverture", "Installer un cadre de confiance et laisser la personne s'exprimer en premier.",
                MeetingGuide.OpeningPrompts, "meeting.opening", MeetingAnswer("meeting.opening"), []),
        };

        foreach (var (s, items) in resolved.Where(x => x.Section.Key != "overall"))
        {
            var dtos = items.Select(i => Item(s, i)).ToList();
            // Within a step, discuss the biggest differences first; ties keep the form order.
            var ordered = dtos.Select((d, index) => (d, index))
                .OrderBy(x => MeetingGuide.Priority(new GuideResult(x.d.Alignment, x.d.Gap, x.d.Attention, "", [])))
                .ThenBy(x => x.index).Select(x => x.d).ToList();
            var intro = s.Key switch
            {
                "objectives" => "Faire le bilan des objectifs fixés l'an dernier.",
                "skills" => "Les écarts les plus importants sont présentés en premier.",
                "wellbeing" => "Écouter avant de chercher des solutions.",
                "development" => "Mettre en regard les deux réponses libres.",
                _ => "",
            };
            steps.Add(new MeetingStepDto(s.Key, s.Title, intro, [], null, null, ordered));
        }

        steps.Add(new MeetingStepDto("next", $"Objectifs {r.Campaign.Year + 1}",
            "Convenir ensemble de 2 à 4 objectifs pour l'année prochaine.",
            MeetingGuide.NextObjectivesPrompts, "meeting.next", MeetingAnswer("meeting.next"), []));

        var overall = resolved.FirstOrDefault(x => x.Section.Key == "overall");
        steps.Add(new MeetingStepDto("conclusion", "Conclusion",
            "Convenir d'une appréciation globale et résumer l'entretien.",
            MeetingGuide.ConclusionPrompts, "meeting.conclusion", MeetingAnswer("meeting.conclusion"),
            overall.Items?.Select(i => Item(overall.Section, i)).ToList() ?? []));

        var compared = steps.SelectMany(s => s.Items).ToList();
        var ratingItems = compared.Where(i => i.Kind == ItemKind.Rating).ToList();
        var stats = new MeetingStatsDto(
            compared.Count,
            compared.Count(i => i.Meeting.Discussed),
            ratingItems.Count(i => i.Alignment == Alignment.Major),
            ratingItems.Count(i => i.Alignment == Alignment.Slight),
            ratingItems.Count(i => i.Alignment == Alignment.Aligned),
            ratingItems.Count(i => i.Attention),
            Average(ratingItems.Select(i => i.Self?.Rating)),
            Average(ratingItems.Select(i => i.Manager?.Rating)));

        var next = await NextObjectivesAsync(r);
        return new MeetingDto(Header(r, p), steps, r.Campaign.Year + 1, next, r.MeetingSummary, r.EmployeeFinalComment, stats);
    }

    static double? Average(IEnumerable<int?> values)
    {
        var list = values.Where(v => v != null).Select(v => (double)v!.Value).ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 2);
    }

    static int[] ParseChecked(string s) =>
        s.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var n) ? n : -1).Where(n => n >= 0).ToArray();

    static readonly HashSet<string> StepNoteKeys = ["meeting.opening", "meeting.next", "meeting.conclusion"];

    public async Task UpdateMeetingItemAsync(int id, Employee me, MeetingItemInput input)
    {
        var r = await LoadAsync(id);
        var p = Access(r, me);
        if (!p.CanEditMeeting) throw new ConflictException("L'entretien n'est pas en cours, ou seul le manager peut le modifier.");

        TemplateItem? item = null;
        if (!StepNoteKeys.Contains(input.Key))
        {
            item = (await ResolveAsync(r)).SelectMany(s => s.Items).FirstOrDefault(i => i.Key == input.Key)
                ?? throw new ValidationException($"Question inconnue : {input.Key}");
        }
        else if (input.Rating != null) throw new ValidationException("Pas d'appréciation pour une note d'étape.");

        var a = Upsert(r, Side.Meeting, item, input.Rating, input.Text, input.Key);
        if (item?.Kind == ItemKind.Rating && input.Rating == null) a.Rating = null; // allow clearing the agreed value
        if (input.Discussed != null) a.Discussed = input.Discussed.Value;
        if (input.CheckedPrompts != null) a.CheckedPrompts = string.Join(';', input.CheckedPrompts.Where(n => n >= 0 && n < 50).Distinct().Order());
        await db.SaveChangesAsync();
    }

    public async Task UpdateSummaryAsync(int id, Employee me, string summary)
    {
        var r = await LoadAsync(id, withAnswers: false);
        if (!Access(r, me).CanEditMeeting) throw new ConflictException("L'entretien n'est pas en cours, ou seul le manager peut le modifier.");
        if (summary.Length > MaxText) throw new ValidationException($"Texte trop long ({MaxText} caractères au maximum).");
        r.MeetingSummary = summary.Trim();
        await db.SaveChangesAsync();
    }

    async Task<List<ObjectiveDto>> NextObjectivesAsync(Review r) =>
        await db.Objectives.Where(o => o.EmployeeId == r.EmployeeId && o.Year == r.Campaign.Year + 1)
            .OrderBy(o => o.Position).ThenBy(o => o.Id)
            .Select(o => new ObjectiveDto(o.Id, o.Title, o.SuccessMeasure, o.Position)).ToListAsync();

    public async Task<ObjectiveDto> AddObjectiveAsync(int id, Employee me, ObjectiveInput input)
    {
        var r = await LoadAsync(id, withAnswers: false);
        if (!Access(r, me).CanEditMeeting) throw new ConflictException("Les objectifs se fixent pendant l'entretien, par le manager.");
        var (title, measure) = CleanObjective(input);
        var position = await db.Objectives.Where(o => o.EmployeeId == r.EmployeeId && o.Year == r.Campaign.Year + 1).CountAsync();
        var o = new Objective { EmployeeId = r.EmployeeId, Year = r.Campaign.Year + 1, Title = title, SuccessMeasure = measure, Position = position, CreatedInReviewId = r.Id };
        db.Objectives.Add(o);
        await db.SaveChangesAsync();
        return new ObjectiveDto(o.Id, o.Title, o.SuccessMeasure, o.Position);
    }

    public async Task UpdateObjectiveAsync(int id, int objectiveId, Employee me, ObjectiveInput? input)
    {
        var r = await LoadAsync(id, withAnswers: false);
        if (!Access(r, me).CanEditMeeting) throw new ConflictException("Les objectifs se fixent pendant l'entretien, par le manager.");
        var o = await db.Objectives.FirstOrDefaultAsync(x => x.Id == objectiveId && x.EmployeeId == r.EmployeeId && x.Year == r.Campaign.Year + 1)
            ?? throw new NotFoundException("Objectif introuvable.");
        if (input == null) db.Objectives.Remove(o);
        else (o.Title, o.SuccessMeasure) = CleanObjective(input);
        await db.SaveChangesAsync();
    }

    static (string, string) CleanObjective(ObjectiveInput input)
    {
        var title = input.Title?.Trim() ?? "";
        var measure = input.SuccessMeasure?.Trim() ?? "";
        if (title.Length == 0) throw new ValidationException("L'objectif doit avoir un intitulé.");
        if (title.Length > 300 || measure.Length > 1000) throw new ValidationException("Texte trop long.");
        return (title, measure);
    }

    public async Task CompleteMeetingAsync(int id, Employee me)
    {
        var r = await LoadAsync(id);
        if (!Access(r, me).CanEditMeeting) throw new ConflictException("L'entretien n'est pas en cours, ou seul le manager peut le clore.");
        var missing = new List<string>();
        if (r.Answers.FirstOrDefault(a => a.Side == Side.Meeting && a.ItemKey == "overall.rating")?.Rating == null)
            missing.Add("Appréciation globale convenue");
        if (string.IsNullOrWhiteSpace(r.MeetingSummary))
            missing.Add("Synthèse de l'entretien");
        if (missing.Count > 0) throw new ValidationException("Il manque des éléments pour clore l'entretien.", new { missing });

        r.MeetingStatus = MeetingStatus.Completed;
        r.MeetingCompletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task ReopenMeetingAsync(int id, Employee me)
    {
        var r = await LoadAsync(id, withAnswers: false);
        if (!Access(r, me).CanReopenMeeting) throw new ConflictException("L'entretien ne peut plus être rouvert (déjà signé).");
        r.MeetingStatus = MeetingStatus.InProgress;
        r.MeetingCompletedAt = null;
        await db.SaveChangesAsync();
    }

    public async Task SignAsync(int id, Employee me, string? comment)
    {
        var r = await LoadAsync(id, withAnswers: false);
        var p = Access(r, me);
        if (!p.CanSign) throw new ConflictException("Rien à signer pour le moment.");
        if (p.Role == ReviewRole.Employee)
        {
            if (comment?.Length > MaxText) throw new ValidationException("Commentaire trop long.");
            r.EmployeeFinalComment = comment?.Trim() ?? "";
            r.EmployeeSignedAt = DateTime.UtcNow;
        }
        else r.ManagerSignedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    // ---------------------------------------------------------------- HR

    public async Task ReopenAsHrAsync(int id, Employee me, string target)
    {
        var r = await LoadAsync(id, withAnswers: false);
        if (!ReviewPermissions.For(r, me).CanReopenAsHr) throw new ForbiddenException();
        switch (target)
        {
            case "self" or "manager" when r.MeetingStatus != MeetingStatus.NotStarted:
                throw new ConflictException("L'entretien a commencé : rouvrez d'abord l'entretien.");
            case "self":
                r.SelfStatus = FormStatus.Draft; r.SelfSubmittedAt = null; break;
            case "manager":
                r.ManagerStatus = FormStatus.Draft; r.ManagerSubmittedAt = null; break;
            case "meeting" when r.MeetingStatus == MeetingStatus.Completed:
                r.MeetingStatus = MeetingStatus.InProgress; r.MeetingCompletedAt = null;
                r.EmployeeSignedAt = null; r.ManagerSignedAt = null; break;
            case "meeting":
                throw new ConflictException("L'entretien n'est pas clos.");
            default:
                throw new ValidationException("Cible inconnue : self, manager ou meeting.");
        }
        await db.SaveChangesAsync();
    }
}
