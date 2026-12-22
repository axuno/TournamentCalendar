using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Data;

/// <summary>
/// Provides access to database repositories.
/// </summary>
public class AppDb : IAppDb
{
    /// <summary>
    /// CTOR.
    /// </summary>
    /// <param name="dbContext"></param>
    /// <param name="calendarRepository"></param>
    /// <param name="countriesRepository"></param>
    /// <param name="infoServiceRepository"></param>
    /// <param name="sentNewsletterRepository"></param>
    public AppDb(IDbContext dbContext, ICalendarRepository calendarRepository, ICountriesRepository countriesRepository, IInfoServiceRepository infoServiceRepository, ISentNewsletterRepository sentNewsletterRepository)
    {
        DbContext = dbContext;
        CalendarRepository = calendarRepository;
        CountriesRepository = countriesRepository;
        InfoServiceRepository = infoServiceRepository;
        SentNewsletterRepository = sentNewsletterRepository;
    }

    /// <summary>
    /// Provides database-specific settings.
    /// </summary>
    public virtual IDbContext DbContext { get; }

    public virtual ICalendarRepository CalendarRepository { get; }
    public virtual ICountriesRepository CountriesRepository { get; }
    public virtual IInfoServiceRepository InfoServiceRepository { get; }
    public virtual ISentNewsletterRepository SentNewsletterRepository { get; }
}
