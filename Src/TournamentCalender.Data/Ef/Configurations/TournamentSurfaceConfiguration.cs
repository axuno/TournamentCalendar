using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="TournamentSurface"/> to the existing dbo.Surface table, read-only.
/// </summary>
public class TournamentSurfaceConfiguration : IEntityTypeConfiguration<TournamentSurface>
{
    public void Configure(EntityTypeBuilder<TournamentSurface> builder)
    {
        builder.ToTable("Surface", "dbo");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.Description).HasColumnType("nvarchar(255)").HasMaxLength(255).IsRequired();
    }
}
