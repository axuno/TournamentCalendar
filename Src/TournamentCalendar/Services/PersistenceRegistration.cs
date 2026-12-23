using Microsoft.Extensions.Caching.Hybrid;
using TournamentCalendar.Data.Caching;
using TournamentCalendar.Data.Ef;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Services;

/// <summary>
/// Registers the repository interfaces with their EF Core implementations. Calendar and countries are cached.
/// </summary>
public static class PersistenceRegistration
{
    public static IServiceCollection AddPersistence(this IServiceCollection services)
    {
        services.AddScoped<ICalendarRepository>(sp =>
            new CachingCalendarRepository(
                new EfCalendarRepository(sp.GetRequiredService<AppDbContext>()), sp.GetRequiredService<HybridCache>()));

        services.AddScoped<ICountriesRepository>(sp =>
            new CachingCountriesRepository(
                new EfCountriesRepository(sp.GetRequiredService<AppDbContext>()), sp.GetRequiredService<HybridCache>()));

        services.AddScoped<IInfoServiceRepository>(sp =>
            new EfInfoServiceRepository(sp.GetRequiredService<AppDbContext>()));

        services.AddScoped<ISentNewsletterRepository>(sp =>
            new EfSentNewsletterRepository(sp.GetRequiredService<AppDbContext>()));

        return services;
    }
}
