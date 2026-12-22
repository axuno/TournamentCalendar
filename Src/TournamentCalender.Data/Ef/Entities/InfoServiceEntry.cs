using System;

namespace TournamentCalendar.Data.Ef.Entities;

/// <summary>
/// The persistence model of dbo.InfoService.
/// Guid and CountryId are <see langword="null"/> if they are NULL in the table. The columns Title, UserName, UserPassword and Comments are not mapped, because the application does not use them.
/// </summary>
public class InfoServiceEntry
{
    public int Id { get; set; }

    public string? Guid { get; set; }

    public string Email { get; set; } = string.Empty;

    public string Gender { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    public string LastName { get; set; } = string.Empty;

    public string? CountryId { get; set; }

    public string ZipCode { get; set; } = string.Empty;

    public string City { get; set; } = string.Empty;

    public string Street { get; set; } = string.Empty;

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public int? MaxDistance { get; set; }

    public DateTime SubscribedOn { get; set; }

    public DateTime ModifiedOn { get; set; }

    public DateTime? ConfirmedOn { get; set; }
}
