using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="PlayingAbility"/> to the existing dbo.PlayingAbility table, read-only.
/// The key is <see cref="PlayingAbility.Strength"/>, as in the DDL. The identity column Id is not mapped.
/// </summary>
public class PlayingAbilityConfiguration : IEntityTypeConfiguration<PlayingAbility>
{
    public void Configure(EntityTypeBuilder<PlayingAbility> builder)
    {
        builder.ToTable("PlayingAbility", "dbo");

        builder.HasKey(p => p.Strength);
        builder.Property(p => p.Strength).ValueGeneratedNever();

        builder.Property(p => p.Description).HasColumnType("nvarchar(255)").HasMaxLength(255).IsRequired();
    }
}
