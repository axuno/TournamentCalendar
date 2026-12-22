using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Data;

/// <summary>
/// Interface for accessing the repositories.
/// </summary>
public interface IAppDb
{
    /// <summary>
    /// The <see cref="IDbContext"/> instance to be used to access the repositories.
    /// </summary>
    IDbContext DbContext { get; }

    ICalendarRepository CalendarRepository { get; }
    ICountriesRepository CountriesRepository { get; }
    IInfoServiceRepository InfoServiceRepository { get; }
    ISentNewsletterRepository SentNewsletterRepository { get; }
}
