using System;

namespace TournamentCalendar.Data.Ef.Entities;

/// <summary>
/// The persistence model of dbo.Calendar.
/// Optional texts are <see langword="null"/> if they are NULL in the table, because the table contains NULL as well as empty texts.
/// </summary>
public class CalendarEntry
{
    public long Id { get; set; }

    public string? Guid { get; set; }

    public string TournamentName { get; set; } = string.Empty;

    public DateTime DateFrom { get; set; }

    public DateTime DateTo { get; set; }

    public DateTime ClosingDate { get; set; }

    public string? Venue { get; set; }

    public string CountryId { get; set; } = string.Empty;

    public string? PostalCode { get; set; }

    public string? City { get; set; }

    public string? Street { get; set; }

    public double? Longitude { get; set; }

    public double? Latitude { get; set; }

    public int NumOfTeams { get; set; }

    public int NumPlayersMale { get; set; }

    public bool IsMinPlayersMale { get; set; }

    public int NumPlayersFemale { get; set; }

    public bool IsMinPlayersFemale { get; set; }

    public long SurfaceId { get; set; }

    public long PlayingAbilityFromId { get; set; }

    public long PlayingAbilityToId { get; set; }

    public decimal EntryFee { get; set; }

    public decimal Bond { get; set; }

    public string? Info { get; set; }

    public string? Organizer { get; set; }

    public string? ContactAddress { get; set; }

    public string? Email { get; set; }

    public string? Website { get; set; }

    public string? PostedByName { get; set; }

    public string? PostedByEmail { get; set; }

    public string? PostedByPassword { get; set; }

    public string? CreatedByUser { get; set; }

    public string? AttachmentFile { get; set; }

    public string? Special { get; set; }

    public DateTime CreatedOn { get; set; }

    public DateTime ModifiedOn { get; set; }

    public DateTime? DeletedOn { get; set; }

    public DateTime? ApprovedOn { get; set; }

    public CountryEntry Country { get; set; } = null!;

    public TournamentSurfaceEntry Surface { get; set; } = null!;

    public PlayingAbilityEntry PlayingAbilityFrom { get; set; } = null!;

    public PlayingAbilityEntry PlayingAbilityTo { get; set; } = null!;
}
