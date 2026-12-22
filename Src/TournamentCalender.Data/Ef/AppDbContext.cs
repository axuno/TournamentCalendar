using Microsoft.EntityFrameworkCore;
using TournamentCalendar.Data.Ef.Entities;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Data.Ef;

/// <summary>
/// The EF Core context for the aggregates that have been migrated from LLBLGen Pro.
/// The schema is owned by the existing DDL, so the context never creates or migrates the database.
/// </summary>
public class AppDbContext : Microsoft.EntityFrameworkCore.DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Country> Countries => Set<Country>();

    public DbSet<CalendarEntry> CalendarEntries => Set<CalendarEntry>();

    public DbSet<TournamentSurface> Surfaces => Set<TournamentSurface>();

    public DbSet<PlayingAbility> PlayingAbilities => Set<PlayingAbility>();

    public DbSet<SentNewsletter> SentNewsletters => Set<SentNewsletter>();

    public DbSet<InfoServiceEntry> InfoServiceEntries => Set<InfoServiceEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
