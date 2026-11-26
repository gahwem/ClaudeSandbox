using Microsoft.EntityFrameworkCore;

namespace PracticeMate.Api.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<StaffMember> Staff => Set<StaffMember>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<Letter> Letters => Set<Letter>();
    public DbSet<AiAuditEntry> Audit => Set<AiAuditEntry>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppSetting>().HasKey(s => s.Key);
        b.Entity<Patient>().HasIndex(p => p.ExternalId).IsUnique();
        b.Entity<Patient>().Ignore(p => p.FullName);
        b.Entity<StaffMember>().HasIndex(p => p.ExternalId).IsUnique();
        b.Entity<Appointment>().HasIndex(p => p.ExternalId).IsUnique();
        b.Entity<InboxMessage>().HasOne(m => m.Patient).WithMany().OnDelete(DeleteBehavior.SetNull);
        b.Entity<TaskItem>().HasOne(m => m.Patient).WithMany().OnDelete(DeleteBehavior.SetNull);
        b.Entity<Letter>().HasOne(m => m.Patient).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
