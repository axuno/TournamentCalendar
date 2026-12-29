namespace TournamentCalendar.Domain.Models;

/// <summary>
/// The surface of the playing area, e.g. "Halle" or "Rasen".
/// </summary>
public class TournamentSurface
{
    public long Id { get; set; }

    public string Description { get; set; } = string.Empty;
}
