namespace TournamentCalendar.Domain.Models;

public class Country
{
    /// <summary>
    /// The two-letter ISO country code.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// The three-letter ISO country code.
    /// </summary>
    public string Iso3 { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    public DateTime CreatedOn { get; set; }

    public DateTime ModifiedOn { get; set; }
}
