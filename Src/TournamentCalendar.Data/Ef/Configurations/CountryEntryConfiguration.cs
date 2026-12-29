using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Data.Ef.Entities;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="CountryEntry"/> to the existing dbo.Country table without changing its schema.
/// </summary>
public class CountryEntryConfiguration : IEntityTypeConfiguration<CountryEntry>
{
    public void Configure(EntityTypeBuilder<CountryEntry> builder)
    {
        builder.ToTable("Country", "dbo");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id).HasMaxLength(2).IsRequired();
        builder.Property(c => c.Iso3).HasMaxLength(3).IsRequired();
        builder.HasIndex(c => c.Iso3).IsUnique();

        builder.Property(c => c.Name).HasColumnName("Name").HasMaxLength(255).IsRequired();
        builder.Property(c => c.NameEn).HasColumnName("NameEN").HasMaxLength(255).IsRequired();

        builder.Property(c => c.CreatedOn).HasColumnType("datetime").IsRequired();
        builder.Property(c => c.ModifiedOn).HasColumnType("datetime").IsRequired();
    }
}
