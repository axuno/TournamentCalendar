using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="Country"/> to the existing dbo.Country table without changing its schema.
/// </summary>
public class CountryConfiguration : IEntityTypeConfiguration<Country>
{
    public void Configure(EntityTypeBuilder<Country> builder)
    {
        builder.ToTable("Country", "dbo");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id).HasColumnType("nvarchar(2)").HasMaxLength(2).IsRequired();
        builder.Property(c => c.Iso3).HasColumnType("nvarchar(3)").HasMaxLength(3).IsRequired();
        builder.HasIndex(c => c.Iso3).IsUnique();

        builder.Property(c => c.Name).HasColumnName("Name").HasColumnType("nvarchar(255)").HasMaxLength(255).IsRequired();
        builder.Property(c => c.NameEn).HasColumnName("NameEN").HasColumnType("nvarchar(255)").HasMaxLength(255).IsRequired();

        builder.Property(c => c.CreatedOn).HasColumnType("datetime").IsRequired();
        builder.Property(c => c.ModifiedOn).HasColumnType("datetime").IsRequired();
    }
}
