using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Data.Ef.Entities;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="PlayingAbilityEntry"/> to the existing dbo.PlayingAbility table, read-only.
/// The key is <see cref="PlayingAbilityEntry.Strength"/>, as in the DDL. The identity column Id is not mapped.
/// </summary>
public class PlayingAbilityEntryConfiguration : IEntityTypeConfiguration<PlayingAbilityEntry>
{
    public void Configure(EntityTypeBuilder<PlayingAbilityEntry> builder)
    {
        builder.ToTable("PlayingAbility", "dbo");

        builder.HasKey(p => p.Strength);
        builder.Property(p => p.Strength).ValueGeneratedNever();

        builder.Property(p => p.Description).HasMaxLength(255).IsRequired();
    }
}
