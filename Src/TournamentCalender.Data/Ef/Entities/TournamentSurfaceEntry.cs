using System.Collections.Generic;

namespace TournamentCalendar.Data.Ef.Entities;

/// <summary>
/// The persistence model of dbo.Surface.
/// </summary>
public class TournamentSurfaceEntry
{
    public long Id { get; set; }

    public string Description { get; set; } = string.Empty;

    public ICollection<CalendarEntry> Calendars { get; set; } = new List<CalendarEntry>();
}
