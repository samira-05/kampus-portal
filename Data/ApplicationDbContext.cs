using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using KampusPortal.Models;
using Microsoft.EntityFrameworkCore;

namespace KampusPortal.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        :base(options)
    {
    }

    public DbSet<Club> Clubs { get; set; }
    public DbSet<Event> Events { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
    }
}