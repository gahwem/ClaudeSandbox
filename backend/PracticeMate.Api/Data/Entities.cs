namespace PracticeMate.Api.Data;

// ---- Read-only mirror of the practice system (source of truth stays in the PMS) ----

public class Patient
{
    public int Id { get; set; }
    public string ExternalId { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public DateOnly DateOfBirth { get; set; }
    public string Sex { get; set; } = "";
    public string Address { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string NationalId { get; set; } = "";
    public string RegisteredGp { get; set; } = "";
    public DateTime LastSyncedAt { get; set; }

    public string FullName => $"{FirstName} {LastName}";
}

public class StaffMember
{
    public int Id { get; set; }
    public string ExternalId { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Role { get; set; } = "";
}

public class Appointment
{
    public int Id { get; set; }
    public string ExternalId { get; set; } = "";
    public int PatientId { get; set; }
    public Patient? Patient { get; set; }
    public DateTime Start { get; set; }
    public int DurationMinutes { get; set; }
    public string Clinician { get; set; } = "";
    public string Type { get; set; } = "";
    public string Status { get; set; } = "Booked";
}

// ---- Data owned by the assistant ----

public class InboxMessage
{
    public int Id { get; set; }
    public DateTime ReceivedAt { get; set; }
    public string Channel { get; set; } = "Email";
    public string SenderName { get; set; } = "";
    public string SenderContact { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public int? PatientId { get; set; }
    public Patient? Patient { get; set; }
    /// <summary>New | Triaged | Done</summary>
    public string Status { get; set; } = "New";

    // Local, rule-based safety net (never depends on the AI)
    public string RedFlags { get; set; } = "";

    // AI triage result (already re-identified locally)
    public string? Category { get; set; }
    public string? Urgency { get; set; }
    public string? Summary { get; set; }
    public string? SuggestedAction { get; set; }
    public bool NeedsClinician { get; set; }
    public string? DraftReply { get; set; }
    public string? SuggestedTasksJson { get; set; }
    public DateTime? TriagedAt { get; set; }
    public int? AuditId { get; set; }
}

public class TaskItem
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateOnly? DueDate { get; set; }
    public string Assignee { get; set; } = "";
    /// <summary>Low | Normal | High</summary>
    public string Priority { get; set; } = "Normal";
    /// <summary>Open | InProgress | Done</summary>
    public string Status { get; set; } = "Open";
    public int? PatientId { get; set; }
    public Patient? Patient { get; set; }
    public int? SourceMessageId { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Letter
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string TemplateKey { get; set; } = "";
    public int? PatientId { get; set; }
    public Patient? Patient { get; set; }
    public string Instructions { get; set; } = "";
    public string Body { get; set; } = "";
    public int? AuditId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// One row per attempted AI call. Stores only what actually left (or would have left) the machine:
/// the anonymised payload. Original identifiers are never written here.
/// </summary>
public class AiAuditEntry
{
    public int Id { get; set; }
    public DateTime Timestamp { get; set; }
    public string Purpose { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Model { get; set; } = "";
    public bool LeftDevice { get; set; }
    public string OutboundText { get; set; } = "";
    public string InboundText { get; set; } = "";
    public string EntityCountsJson { get; set; } = "{}";
    public int ReplacementCount { get; set; }
    public bool Blocked { get; set; }
    public string? BlockReason { get; set; }
    public bool Success { get; set; }
    public string? Error { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public int DurationMs { get; set; }
}

public class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}
