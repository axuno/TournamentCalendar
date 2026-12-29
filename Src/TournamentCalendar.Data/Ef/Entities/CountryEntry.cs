using System;
using System.Collections.Generic;

namespace TournamentCalendar.Data.Ef.Entities;

/// <summary>
/// The persistence model of dbo.Country.
/// </summary>
public class CountryEntry
{
    public string Id { get; set; } = string.Empty;

    public string Iso3 { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    public DateTime CreatedOn { get; set; }

    public DateTime ModifiedOn { get; set; }

    public ICollection<CalendarEntry> Calendars { get; set; } = new List<CalendarEntry>();

    public ICollection<InfoServiceEntry> InfoServices { get; set; } = new List<InfoServiceEntry>();
}
