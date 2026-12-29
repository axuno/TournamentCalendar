namespace TournamentCalendar.Domain.Models;

/// <summary>
/// A level of playing ability, e.g. "Freizeit" or "Bundesliga".
/// </summary>
public class PlayingAbility
{
    /// <summary>
    /// The unique key, in ascending order of the playing ability.
    /// </summary>
    public long Strength { get; set; }

    public string Description { get; set; } = string.Empty;
}
