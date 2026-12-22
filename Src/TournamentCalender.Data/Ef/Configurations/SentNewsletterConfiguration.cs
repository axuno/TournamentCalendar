using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="SentNewsletter"/> to the existing dbo.SentNewsletters table without changing its schema.
/// </summary>
public class SentNewsletterConfiguration : IEntityTypeConfiguration<SentNewsletter>
{
    public void Configure(EntityTypeBuilder<SentNewsletter> builder)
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
