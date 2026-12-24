using Microsoft.EntityFrameworkCore;
using TournamentCalendar.Data.Ef.Entities;

namespace TournamentCalendar.Data.Ef;

/// <summary>
/// The EF Core context for the persistence layer.
/// The schema is owned by the existing DDL, so the context never creates or migrates the database.
/// </summary>
public class AppDbContext : Microsoft.EntityFrameworkCore.DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<CountryEntry> Countries => Set<CountryEntry>();

    public DbSet<CalendarEntry> CalendarEntries => Set<CalendarEntry>();

    public DbSet<TournamentSurfaceEntry> Surfaces => Set<TournamentSurfaceEntry>();

    public DbSet<PlayingAbilityEntry> PlayingAbilities => Set<PlayingAbilityEntry>();

    public DbSet<SentNewsletterEntry> SentNewsletters => Set<SentNewsletterEntry>();

    public DbSet<InfoServiceEntry> InfoServiceEntries => Set<InfoServiceEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
