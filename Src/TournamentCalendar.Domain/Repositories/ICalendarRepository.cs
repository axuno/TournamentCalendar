using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Domain.Repositories;

/// <summary>
/// Active tournaments start after today, are approved and not deleted.
/// Results may be cached until the next call to <see cref="Save"/>, but changing a result never affects other results.
/// </summary>
public interface ICalendarRepository
{
    /// <summary>
    /// Gets the tournament with the given GUID, whether active or not, or <see langword="null"/> if it does not exist.
    /// </summary>
    Tournament? GetTournamentByGuid(string guid);

    /// <summary>
    /// Gets all active tournaments, ordered by <see cref="Tournament.DateFrom"/>.
    /// </summary>
    Task<IReadOnlyList<Tournament>> GetActiveTournaments(CancellationToken cancellationToken);

    /// <summary>
    /// Gets the active tournaments created or modified since the given date and time, ordered by <see cref="Tournament.DateFrom"/>.
    /// </summary>
    Task<IReadOnlyList<Tournament>> GetActiveTournaments(DateTime modifiedSince, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the active tournament with the given ID, or <see langword="null"/> if it does not exist or is not active.
    /// </summary>
    Task<Tournament?> GetActiveTournament(long id, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the tournaments starting at the given date or later, which are approved, but may have been deleted
    /// (e.g. because they are fully booked already). The order of the result is not defined.
    /// </summary>
    Task<IReadOnlyList<Tournament>> GetActiveOrDeletedTournaments(DateTime from, CancellationToken cancellationToken);

    /// <summary>
    /// Gets an approved tournament with the same date, country, postal code, surface and number of players.
    /// For a new tournament (<see cref="Tournament.Id"/> is zero), deleted tournaments are ignored.
    /// For an existing tournament, deleted tournaments are included, but not the tournament itself.
    /// </summary>
    Task<Tournament?> GetPossibleDuplicate(Tournament tournament, CancellationToken cancellationToken);

    Task<IReadOnlyList<TournamentSurface>> GetSurfaces(CancellationToken cancellationToken);

    Task<IReadOnlyList<PlayingAbility>> GetPlayingAbilities(CancellationToken cancellationToken);

    /// <summary>
    /// Inserts the tournament if its <see cref="Tournament.Id"/> is zero, and sets the generated ID.
    /// Otherwise, updates the columns which are different from the stored values.
    /// Empty optional texts are stored as NULL.
    /// </summary>
    /// <returns><see langword="false"/> if the tournament to update does not exist.</returns>
    Task<bool> Save(Tournament tournament, CancellationToken cancellationToken);
}
