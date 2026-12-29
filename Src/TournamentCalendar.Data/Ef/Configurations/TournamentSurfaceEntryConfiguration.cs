using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Data.Ef.Entities;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="TournamentSurfaceEntry"/> to the existing dbo.Surface table, read-only.
/// </summary>
public class TournamentSurfaceEntryConfiguration : IEntityTypeConfiguration<TournamentSurfaceEntry>
{
    public void Configure(EntityTypeBuilder<TournamentSurfaceEntry> builder)
    {
        builder.ToTable("Surface", "dbo");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Description).HasMaxLength(255).IsRequired();
    }
}
