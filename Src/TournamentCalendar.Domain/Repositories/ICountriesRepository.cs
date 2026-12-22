using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Domain.Repositories;

public interface ICountriesRepository
{
    /// <summary>
    /// Gets the countries with the given IDs. Unknown IDs are ignored, and duplicate IDs return the country once.
    /// The order of the result is not defined.
    /// </summary>
    Task<IReadOnlyList<Country>> GetCountriesList(IReadOnlyCollection<string> forIds, CancellationToken cancellationToken);

    /// <summary>
    /// Gets all countries. Caching uses this to hold one entry instead of one per set of requested IDs.
    /// </summary>
    Task<IReadOnlyList<Country>> GetAllCountries(CancellationToken cancellationToken);
}
