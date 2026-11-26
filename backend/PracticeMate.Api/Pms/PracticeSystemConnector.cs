using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PracticeMate.Api.Data;

namespace PracticeMate.Api.Pms;

public sealed record PmsPatient(string Id, string FirstName, string LastName, DateOnly DateOfBirth, string Sex, string Address,
    string Phone, string Email, string NationalId, string RegisteredGp);
public sealed record PmsStaff(string Id, string FirstName, string LastName, string Role);
public sealed record PmsAppointment(string Id, string PatientId, DateTime Start, int DurationMinutes, string Clinician, string Type, string Status);
public sealed record PmsSnapshot(string SystemName, IReadOnlyList<PmsStaff> Staff, IReadOnlyList<PmsPatient> Patients, IReadOnlyList<PmsAppointment> Appointments);

/// <summary>
/// The integration point with the practice's own system. It is read-only by design: PracticeMate pulls a
/// snapshot and never writes back. To connect a real system, implement this interface (for example against a
/// FHIR API, an HL7 feed or a nightly CSV export) and register it in Program.cs instead of the demo connector.
/// </summary>
public interface IPracticeSystemConnector
{
    string Name { get; }
    Task<PmsSnapshot> ReadSnapshotAsync(CancellationToken ct);
}

/// <summary>Reads a JSON export file with synthetic data, standing in for a real practice system.</summary>
public sealed class DemoFileConnector(IWebHostEnvironment env) : IPracticeSystemConnector
{
    public string Name => "Demo practice system (JSON export file)";

    private sealed record RawAppointment(string Id, string PatientId, int DayOffset, string Time, int DurationMinutes, string Clinician, string Type, string Status);
    private sealed record RawExport(string System, List<PmsStaff> Staff, List<PmsPatient> Patients, List<RawAppointment> Appointments);

    public async Task<PmsSnapshot> ReadSnapshotAsync(CancellationToken ct)
    {
        var path = Path.Combine(env.ContentRootPath, "DemoPracticeSystem", "export.json");
        if (!File.Exists(path)) path = Path.Combine(AppContext.BaseDirectory, "DemoPracticeSystem", "export.json");
        await using var stream = File.OpenRead(path);
        var raw = await JsonSerializer.DeserializeAsync<RawExport>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct)
                  ?? throw new InvalidOperationException("The practice system export is empty.");
        var today = DateTime.Today;
        var appointments = raw.Appointments
            .Select(a => new PmsAppointment(a.Id, a.PatientId, WorkingDay(today, a.DayOffset).Add(TimeSpan.Parse(a.Time)), a.DurationMinutes, a.Clinician, a.Type, a.Status))
            .ToList();
        return new PmsSnapshot(raw.System, raw.Staff, raw.Patients, appointments);
    }

    /// <summary>Offsets count working days, so demo appointments never land on a weekend (offset 0 is always today).</summary>
    private static DateTime WorkingDay(DateTime from, int offset)
    {
        var day = from;
        for (var i = 0; i < Math.Abs(offset);)
        {
            day = day.AddDays(Math.Sign(offset));
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) i++;
        }
        return day;
    }
}

public sealed record SyncResult(string Source, int Patients, int Staff, int Appointments, DateTime SyncedAt);

/// <summary>Copies the snapshot into the local read-only mirror (upsert by the practice system's own ids).</summary>
public sealed class PmsSyncService(AppDb db, IPracticeSystemConnector connector, SettingsService settings)
{
    public async Task<SyncResult> SyncAsync(CancellationToken ct)
    {
        var snap = await connector.ReadSnapshotAsync(ct);
        var now = DateTime.Now;

        var patients = await db.Patients.ToDictionaryAsync(p => p.ExternalId, ct);
        foreach (var p in snap.Patients)
        {
            if (!patients.TryGetValue(p.Id, out var e)) { e = new Patient { ExternalId = p.Id }; db.Patients.Add(e); patients[p.Id] = e; }
            (e.FirstName, e.LastName, e.DateOfBirth, e.Sex, e.Address, e.Phone, e.Email, e.NationalId, e.RegisteredGp, e.LastSyncedAt) =
                (p.FirstName, p.LastName, p.DateOfBirth, p.Sex, p.Address, p.Phone, p.Email, p.NationalId, p.RegisteredGp, now);
        }

        var staff = await db.Staff.ToDictionaryAsync(s => s.ExternalId, ct);
        foreach (var s in snap.Staff)
        {
            if (!staff.TryGetValue(s.Id, out var e)) { e = new StaffMember { ExternalId = s.Id }; db.Staff.Add(e); }
            (e.FirstName, e.LastName, e.Role) = (s.FirstName, s.LastName, s.Role);
        }
        await db.SaveChangesAsync(ct);

        var appointments = await db.Appointments.ToDictionaryAsync(a => a.ExternalId, ct);
        var seen = new HashSet<string>();
        foreach (var a in snap.Appointments)
        {
            if (!patients.TryGetValue(a.PatientId, out var patient)) continue;
            seen.Add(a.Id);
            if (!appointments.TryGetValue(a.Id, out var e)) { e = new Appointment { ExternalId = a.Id }; db.Appointments.Add(e); }
            (e.PatientId, e.Start, e.DurationMinutes, e.Clinician, e.Type, e.Status) = (patient.Id, a.Start, a.DurationMinutes, a.Clinician, a.Type, a.Status);
        }
        db.Appointments.RemoveRange(appointments.Values.Where(a => !seen.Contains(a.ExternalId)));
        await db.SaveChangesAsync(ct);

        await settings.SetAsync(SettingKeys.LastPmsSync, now.ToString("O"));
        return new SyncResult(connector.Name, snap.Patients.Count, snap.Staff.Count, snap.Appointments.Count, now);
    }
}
