using Microsoft.EntityFrameworkCore;

namespace AnnualReview.Api.Data;

public class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Campaign> Campaigns => Set<Campaign>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Answer> Answers => Set<Answer>();
    public DbSet<Objective> Objectives => Set<Objective>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Employee>().HasIndex(e => e.Login).IsUnique();
        b.Entity<Employee>().HasOne(e => e.Manager).WithMany().HasForeignKey(e => e.ManagerId).OnDelete(DeleteBehavior.Restrict);

        b.Entity<Campaign>().HasIndex(c => c.Year).IsUnique();

        b.Entity<Review>().HasIndex(r => new { r.CampaignId, r.EmployeeId }).IsUnique();
        b.Entity<Review>().HasOne(r => r.Employee).WithMany().HasForeignKey(r => r.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Review>().HasOne(r => r.Manager).WithMany().HasForeignKey(r => r.ManagerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Review>().HasMany(r => r.Answers).WithOne().HasForeignKey(a => a.ReviewId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Answer>().HasIndex(a => new { a.ReviewId, a.Side, a.ItemKey }).IsUnique();

        b.Entity<Objective>().HasIndex(o => new { o.EmployeeId, o.Year });

        // Enums as readable strings: the database stays understandable without the code.
        b.Entity<Campaign>().Property(c => c.Status).HasConversion<string>();
        b.Entity<Review>().Property(r => r.SelfStatus).HasConversion<string>();
        b.Entity<Review>().Property(r => r.ManagerStatus).HasConversion<string>();
        b.Entity<Review>().Property(r => r.MeetingStatus).HasConversion<string>();
        b.Entity<Answer>().Property(a => a.Side).HasConversion<string>();
    }
}
