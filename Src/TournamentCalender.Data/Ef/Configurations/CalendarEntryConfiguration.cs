using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TournamentCalendar.Data.Ef.Entities;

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

        builder.Property(c => c.Guid).HasMaxLength(50);
        builder.Property(c => c.TournamentName).HasMaxLength(255).IsRequired();
        builder.Property(c => c.Venue).HasMaxLength(100);
        builder.Property(c => c.CountryId).HasMaxLength(2).IsRequired();
        builder.Property(c => c.PostalCode).HasMaxLength(10);
        builder.Property(c => c.City).HasMaxLength(100);
        builder.Property(c => c.Street).HasMaxLength(100);
        builder.Property(c => c.Info).HasMaxLength(2048);
        builder.Property(c => c.Organizer).HasMaxLength(255);
        builder.Property(c => c.ContactAddress).HasMaxLength(1024);
        builder.Property(c => c.Email).HasMaxLength(255);
        builder.Property(c => c.Website).HasMaxLength(255);
        builder.Property(c => c.PostedByName).HasMaxLength(50);
        builder.Property(c => c.PostedByEmail).HasMaxLength(255);
        builder.Property(c => c.PostedByPassword).HasMaxLength(64);
        builder.Property(c => c.CreatedByUser).HasMaxLength(50);
        builder.Property(c => c.AttachmentFile).HasMaxLength(512);
        builder.Property(c => c.Special).HasMaxLength(512);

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
        builder.Property(c => c.SurfaceId).HasColumnName("Surface").IsRequired();
        builder.Property(c => c.PlayingAbilityFromId).HasColumnName("PlayingAbilityFrom").IsRequired();
        builder.Property(c => c.PlayingAbilityToId).HasColumnName("PlayingAbilityTo").IsRequired();

        builder.Property(c => c.EntryFee).HasColumnType("decimal(5,2)").IsRequired();
        builder.Property(c => c.Bond).HasColumnType("decimal(5,2)").IsRequired();

        // The DDL uses NO_ACTION for these keys, which is DeleteBehavior.Restrict.
        builder.HasOne(c => c.Country).WithMany(c => c.Calendars)
            .HasForeignKey(c => c.CountryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.Surface).WithMany(s => s.Calendars)
            .HasForeignKey(c => c.SurfaceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.PlayingAbilityFrom).WithMany(p => p.CalendarsWithFromAbility)
            .HasForeignKey(c => c.PlayingAbilityFromId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.PlayingAbilityTo).WithMany(p => p.CalendarsWithToAbility)
            .HasForeignKey(c => c.PlayingAbilityToId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
