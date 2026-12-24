using System.Collections.Generic;

namespace TournamentCalendar.Data.Ef.Entities;

/// <summary>
/// The persistence model of dbo.PlayingAbility. Strength is the key, the identity column Id is not mapped.
/// </summary>
public class PlayingAbilityEntry
{
    public long Strength { get; set; }

    public string Description { get; set; } = string.Empty;

    public ICollection<CalendarEntry> CalendarsWithFromAbility { get; set; } = new List<CalendarEntry>();

    public ICollection<CalendarEntry> CalendarsWithToAbility { get; set; } = new List<CalendarEntry>();
}
