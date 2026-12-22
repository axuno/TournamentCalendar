namespace TournamentCalendar.Services;

/// <summary>
/// The persistence implementation that serves one aggregate.
/// </summary>
public enum PersistenceProvider
{
    /// <summary>
    /// The existing LLBLGen Pro implementation.
    /// </summary>
    LlbGen,

    /// <summary>
    /// The EF Core implementation.
    /// </summary>
    Ef
}
