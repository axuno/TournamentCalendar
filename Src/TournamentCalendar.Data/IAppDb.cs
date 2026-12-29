using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Data;

/// <summary>
/// Interface for accessing the repositories.
/// </summary>
public interface IAppDb
{
    ICalendarRepository CalendarRepository { get; }
    ICountriesRepository CountriesRepository { get; }
    IInfoServiceRepository InfoServiceRepository { get; }
    ISentNewsletterRepository SentNewsletterRepository { get; }
}
