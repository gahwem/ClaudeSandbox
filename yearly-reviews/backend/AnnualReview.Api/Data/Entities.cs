namespace AnnualReview.Api.Data;

/// <summary>A person as known from Active Directory. Refreshed by the directory sync, never edited in the app.</summary>
public class Employee
{
    public int Id { get; set; }
    /// <summary>sAMAccountName in lower case, e.g. "jdupont". This is what the login is matched against.</summary>
    public string Login { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Title { get; set; } = "";
    public string Department { get; set; } = "";
    public string? DistinguishedName { get; set; }
    public int? ManagerId { get; set; }
    public Employee? Manager { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Member of the configured HR group: can run campaigns and see progress for everyone.</summary>
    public bool IsHr { get; set; }
    public DateTime SyncedAt { get; set; }
}

public enum CampaignStatus { Draft, Open, Closed }

/// <summary>One review round, normally one per year.</summary>
public class Campaign
{
    public int Id { get; set; }
    public int Year { get; set; }
    public string Title { get; set; } = "";
    public CampaignStatus Status { get; set; }
    public DateOnly SelfDeadline { get; set; }
    public DateOnly ManagerDeadline { get; set; }
    public DateOnly MeetingDeadline { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>Who wrote an answer: the employee, the manager, or the two of them together during the meeting.</summary>
public enum Side { Self, Manager, Meeting }

public enum FormStatus { NotStarted, Draft, Submitted }

public enum MeetingStatus { NotStarted, InProgress, Completed }

/// <summary>The review of one employee in one campaign.</summary>
public class Review
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public Campaign Campaign { get; set; } = null!;
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    /// <summary>Manager at the time the review was created; kept even if AD changes later in the year.</summary>
    public int ManagerId { get; set; }
    public Employee Manager { get; set; } = null!;

    public FormStatus SelfStatus { get; set; }
    public DateTime? SelfSubmittedAt { get; set; }
    public FormStatus ManagerStatus { get; set; }
    public DateTime? ManagerSubmittedAt { get; set; }

    public MeetingStatus MeetingStatus { get; set; }
    public DateTime? MeetingStartedAt { get; set; }
    public DateTime? MeetingCompletedAt { get; set; }
    public string MeetingSummary { get; set; } = "";

    public DateTime? EmployeeSignedAt { get; set; }
    public string EmployeeFinalComment { get; set; } = "";
    public DateTime? ManagerSignedAt { get; set; }

    public List<Answer> Answers { get; set; } = [];
}

public class Answer
{
    public int Id { get; set; }
    public int ReviewId { get; set; }
    public Side Side { get; set; }
    /// <summary>Template item key ("skill.quality"), "obj:{objectiveId}" for an objective, or "meeting.*" for meeting-only notes.</summary>
    public string ItemKey { get; set; } = "";
    public int? Rating { get; set; }
    public string Text { get; set; } = "";
    /// <summary>Meeting only: the item has been talked through.</summary>
    public bool Discussed { get; set; }
    /// <summary>Meeting only: indexes of the guide questions ticked off, e.g. "0;2".</summary>
    public string CheckedPrompts { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
}

/// <summary>An objective for a given year, agreed during the previous year's meeting.</summary>
public class Objective
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public Employee Employee { get; set; } = null!;
    public int Year { get; set; }
    public string Title { get; set; } = "";
    public string SuccessMeasure { get; set; } = "";
    public int Position { get; set; }
    /// <summary>The meeting in which it was agreed (null when created by HR import).</summary>
    public int? CreatedInReviewId { get; set; }
}
