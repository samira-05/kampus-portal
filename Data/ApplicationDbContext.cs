using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using KampusPortal.Models;
using Microsoft.EntityFrameworkCore;

namespace KampusPortal.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Club> Clubs { get; set; }
    public DbSet<Event> Events { get; set; }
    public DbSet<EventRegistration> EventRegistrations { get; set; }

    // YENİ (Audit Log): Veritabanında AuditLogs tablosunu oluşturmak için eklendi
    public DbSet<AuditLog> AuditLogs { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<EventRegistration>()
            .HasIndex(r => new { r.EventId, r.UserId })
            .IsUnique();
    }
}