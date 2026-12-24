using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Data.Ef.Entities;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="SentNewsletterEntry"/> to the existing dbo.SentNewsletters table without changing its schema.
/// </summary>
public class SentNewsletterEntryConfiguration : IEntityTypeConfiguration<SentNewsletterEntry>
{
    public void Configure(EntityTypeBuilder<SentNewsletterEntry> builder)
    {
        builder.ToTable("SentNewsletters", "dbo");

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedOnAdd();

        builder.Property(s => s.NumOfTournaments).IsRequired();
        builder.Property(s => s.NumOfRecipients).IsRequired();
        builder.Property(s => s.StartedOn).HasColumnType("datetime").IsRequired();
        builder.Property(s => s.CompletedOn).HasColumnType("datetime");
    }
}
