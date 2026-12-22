namespace TournamentCalendar.Services;

/// <summary>
/// Selects the persistence implementation per aggregate. Bound from the "Persistence" configuration section.
/// </summary>
public sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    public PersistenceProvider Calendar { get; set; } = PersistenceProvider.LlbGen;

    public PersistenceProvider Countries { get; set; } = PersistenceProvider.LlbGen;

    public PersistenceProvider InfoService { get; set; } = PersistenceProvider.LlbGen;

    public PersistenceProvider SentNewsletter { get; set; } = PersistenceProvider.LlbGen;
}
