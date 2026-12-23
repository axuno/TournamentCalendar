using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Data.Ef.Entities;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="InfoServiceEntry"/> to the existing dbo.InfoService table without changing its schema.
/// </summary>
public class InfoServiceEntryConfiguration : IEntityTypeConfiguration<InfoServiceEntry>
{
    public void Configure(EntityTypeBuilder<InfoServiceEntry> builder)
    {
        builder.ToTable("InfoService", "dbo");

        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedOnAdd();

        builder.Property(i => i.Guid).HasColumnType("nvarchar(64)").HasMaxLength(InfoServiceRegistration.GuidMaxLength);
        builder.Property(i => i.Email).HasColumnType("nvarchar(50)").HasMaxLength(InfoServiceRegistration.EmailMaxLength).IsRequired();
        builder.Property(i => i.Gender).HasColumnType("nvarchar(50)").HasMaxLength(InfoServiceRegistration.GenderMaxLength).IsRequired();
        builder.Property(i => i.Title).HasColumnType("nvarchar(30)").HasMaxLength(30).IsRequired();
        builder.Property(i => i.FirstName).HasColumnType("nvarchar(50)").HasMaxLength(InfoServiceRegistration.FirstNameMaxLength).IsRequired();
        builder.Property(i => i.LastName).HasColumnType("nvarchar(50)").HasMaxLength(InfoServiceRegistration.LastNameMaxLength).IsRequired();
        builder.Property(i => i.CountryId).HasColumnType("nvarchar(2)").HasMaxLength(InfoServiceRegistration.CountryIdMaxLength);
        builder.Property(i => i.ZipCode).HasColumnType("nvarchar(6)").HasMaxLength(InfoServiceRegistration.ZipCodeMaxLength).IsRequired();
        builder.Property(i => i.City).HasColumnType("nvarchar(50)").HasMaxLength(InfoServiceRegistration.CityMaxLength).IsRequired();
        builder.Property(i => i.Street).HasColumnType("nvarchar(255)").HasMaxLength(InfoServiceRegistration.StreetMaxLength).IsRequired();

        builder.Property(i => i.Latitude).HasColumnType("float");
        builder.Property(i => i.Longitude).HasColumnType("float");
        builder.Property(i => i.MaxDistance).HasColumnType("int");

        builder.Property(i => i.UserName).HasColumnType("nvarchar(50)").HasMaxLength(50).IsRequired();
        builder.Property(i => i.UserPassword).HasColumnType("nvarchar(50)").HasMaxLength(50).IsRequired();
        builder.Property(i => i.Comments).HasColumnType("nvarchar(255)").HasMaxLength(255).IsRequired();

        builder.Property(i => i.SubscribedOn).HasColumnType("datetime").IsRequired();
        builder.Property(i => i.ModifiedOn).HasColumnType("datetime").IsRequired();
        builder.Property(i => i.ConfirmedOn).HasColumnType("datetime");
    }
}
