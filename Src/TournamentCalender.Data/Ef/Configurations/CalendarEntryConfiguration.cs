using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Data.Ef.Entities;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Data.Ef.Configurations;

/// <summary>
/// Maps <see cref="CalendarEntry"/> to the existing dbo.Calendar table without changing its schema.
/// </summary>
public class CalendarEntryConfiguration : IEntityTypeConfiguration<CalendarEntry>
{
    public void Configure(EntityTypeBuilder<CalendarEntry> builder)
    {
        builder.ToTable("Calendar", "dbo");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Guid).HasColumnType("nvarchar(50)").HasMaxLength(Tournament.GuidMaxLength);
        builder.Property(c => c.TournamentName).HasColumnType("nvarchar(255)").HasMaxLength(Tournament.TournamentNameMaxLength).IsRequired();
        builder.Property(c => c.Venue).HasColumnType("nvarchar(100)").HasMaxLength(Tournament.VenueMaxLength);
        builder.Property(c => c.CountryId).HasColumnType("nvarchar(2)").HasMaxLength(Tournament.CountryIdMaxLength).IsRequired();
        builder.Property(c => c.PostalCode).HasColumnType("nvarchar(10)").HasMaxLength(Tournament.PostalCodeMaxLength);
        builder.Property(c => c.City).HasColumnType("nvarchar(100)").HasMaxLength(Tournament.CityMaxLength);
        builder.Property(c => c.Street).HasColumnType("nvarchar(100)").HasMaxLength(Tournament.StreetMaxLength);
        builder.Property(c => c.Info).HasColumnType("nvarchar(2048)").HasMaxLength(Tournament.InfoMaxLength);
        builder.Property(c => c.Organizer).HasColumnType("nvarchar(255)").HasMaxLength(Tournament.OrganizerMaxLength);
        builder.Property(c => c.ContactAddress).HasColumnType("nvarchar(1024)").HasMaxLength(Tournament.ContactAddressMaxLength);
        builder.Property(c => c.Email).HasColumnType("nvarchar(255)").HasMaxLength(Tournament.EmailMaxLength);
        builder.Property(c => c.Website).HasColumnType("nvarchar(255)").HasMaxLength(Tournament.WebsiteMaxLength);
        builder.Property(c => c.PostedByName).HasColumnType("nvarchar(50)").HasMaxLength(Tournament.PostedByNameMaxLength);
        builder.Property(c => c.PostedByEmail).HasColumnType("nvarchar(255)").HasMaxLength(Tournament.PostedByEmailMaxLength);
        builder.Property(c => c.PostedByPassword).HasColumnType("nvarchar(64)").HasMaxLength(Tournament.PostedByPasswordMaxLength);
        builder.Property(c => c.CreatedByUser).HasColumnType("nvarchar(50)").HasMaxLength(Tournament.CreatedByUserMaxLength);
        builder.Property(c => c.AttachmentFile).HasColumnType("nvarchar(512)").HasMaxLength(Tournament.AttachmentFileMaxLength);
        builder.Property(c => c.Special).HasColumnType("nvarchar(512)").HasMaxLength(Tournament.SpecialMaxLength);

        builder.Property(c => c.DateFrom).HasColumnType("datetime").IsRequired();
        builder.Property(c => c.DateTo).HasColumnType("datetime").IsRequired();
        builder.Property(c => c.ClosingDate).HasColumnType("datetime").IsRequired();
        builder.Property(c => c.CreatedOn).HasColumnType("datetime").IsRequired();
        builder.Property(c => c.ModifiedOn).HasColumnType("datetime").IsRequired();
        builder.Property(c => c.DeletedOn).HasColumnType("datetime");
        builder.Property(c => c.ApprovedOn).HasColumnType("datetime");

        builder.Property(c => c.Longitude).HasColumnType("float");
        builder.Property(c => c.Latitude).HasColumnType("float");

        builder.Property(c => c.NumOfTeams).IsRequired();
        builder.Property(c => c.NumPlayersMale).IsRequired();
        builder.Property(c => c.NumPlayersFemale).IsRequired();
        builder.Property(c => c.IsMinPlayersMale).IsRequired();
        builder.Property(c => c.IsMinPlayersFemale).IsRequired();
        builder.Property(c => c.Surface).IsRequired();
        builder.Property(c => c.PlayingAbilityFrom).IsRequired();
        builder.Property(c => c.PlayingAbilityTo).IsRequired();

        builder.Property(c => c.EntryFee).HasColumnType("decimal(5,2)").IsRequired();
        builder.Property(c => c.Bond).HasColumnType("decimal(5,2)").IsRequired();
    }
}
