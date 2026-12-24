using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Data.Ef.Entities;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="InfoServiceEntry"/> to the existing dbo.InfoService table without changing its schema.
/// Column lengths are the DDL's and are not taken from the domain limits; <c>EntityLengthTests</c> checks that the domain limits fit.
/// </summary>
public class InfoServiceEntryConfiguration : IEntityTypeConfiguration<InfoServiceEntry>
{
    public void Configure(EntityTypeBuilder<InfoServiceEntry> builder)
    {
        builder.ToTable("InfoService", "dbo");

        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedOnAdd();

        builder.Property(i => i.Guid).HasMaxLength(64);
        builder.Property(i => i.Email).HasMaxLength(50).IsRequired();
        builder.Property(i => i.Gender).HasMaxLength(50).IsRequired();
        builder.Property(i => i.Title).HasMaxLength(30).IsRequired();
        builder.Property(i => i.FirstName).HasMaxLength(50).IsRequired();
        builder.Property(i => i.LastName).HasMaxLength(50).IsRequired();
        builder.Property(i => i.CountryId).HasMaxLength(2);
        builder.Property(i => i.ZipCode).HasMaxLength(6).IsRequired();
        builder.Property(i => i.City).HasMaxLength(50).IsRequired();
        builder.Property(i => i.Street).HasMaxLength(255).IsRequired();

        builder.Property(i => i.Latitude).HasColumnType("float");
        builder.Property(i => i.Longitude).HasColumnType("float");
        builder.Property(i => i.MaxDistance).HasColumnType("int");

        builder.Property(i => i.UserName).HasMaxLength(50).IsRequired();
        builder.Property(i => i.UserPassword).HasMaxLength(50).IsRequired();
        builder.Property(i => i.Comments).HasMaxLength(255).IsRequired();

        builder.Property(i => i.SubscribedOn).HasColumnType("datetime").IsRequired();
        builder.Property(i => i.ModifiedOn).HasColumnType("datetime").IsRequired();
        builder.Property(i => i.ConfirmedOn).HasColumnType("datetime");

        builder.HasOne(i => i.Country).WithMany(c => c.InfoServices)
            .HasForeignKey(i => i.CountryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
