using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RcpSystem.Models;

namespace RcpSystem.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<RfidCard> RfidCards { get; set; }
    public DbSet<WorkLog> WorkLogs { get; set; }
    public DbSet<Shift> Shifts { get; set; }
    public DbSet<ShiftAssignment> ShiftAssignments { get; set; }
    public DbSet<AuditLog> AuditLogs { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>().ToTable("Users");
        builder.Entity<IdentityRole>().ToTable("Roles");
        builder.Entity<IdentityUserRole<string>>().ToTable("UserRoles");

        builder.Entity<ShiftAssignment>()
            .HasKey(sa => new { sa.UserId, sa.ShiftId });
            
        builder.Entity<WorkLog>()
            .ToTable("WorkLogs", tableBuilder => tableBuilder.HasTrigger("trg_WorkLogs_Audit"));

        builder.Entity<WorkLog>()
            .HasOne(w => w.RfidCard)
            .WithMany()
            .HasForeignKey(w => w.RfidCardId)
            .OnDelete(DeleteBehavior.Restrict);


        builder.Entity<RfidCard>()
            .HasIndex(c => c.CardUid)
            .IsUnique();

        builder.Entity<WorkLog>()
            .HasIndex(w => w.ScanTime);
    }
}
