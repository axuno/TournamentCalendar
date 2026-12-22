using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;
using TournamentCalendar.Data;
using TournamentCalendar.Data.Caching;
using TournamentCalendar.Data.Ef;
using TournamentCalendar.Data.LlbGen;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Services;

/// <summary>
/// Registers the repository interfaces, each routed to the provider configured in <see cref="PersistenceOptions"/>.
/// </summary>
public static class PersistenceRegistration
{
    public static IServiceCollection AddPersistence(this IServiceCollection services)
    {
        services.AddOptions<PersistenceOptions>()
            .BindConfiguration(PersistenceOptions.SectionName)
            .Validate(o => new[] { o.Calendar, o.Countries, o.InfoService, o.SentNewsletter }.All(p => Enum.IsDefined(p)),
                "Every Persistence value must be a defined PersistenceProvider.")
            .ValidateOnStart();

        services.AddScoped<ICalendarRepository>(sp =>
        {
            var dbContext = sp.GetRequiredService<IDbContext>();
            return Select(sp, o => o.Calendar) switch
            {
                PersistenceProvider.LlbGen => new CachingCalendarRepository(
                    new LlbGenCalendarRepository(dbContext), sp.GetRequiredService<HybridCache>()),
                PersistenceProvider.Ef => new CachingCalendarRepository(
                    new EfCalendarRepository(sp.GetRequiredService<AppDbContext>()), sp.GetRequiredService<HybridCache>()),
                var provider => throw Unsupported(nameof(ICalendarRepository), provider)
            };
        });

        services.AddScoped<ICountriesRepository>(sp =>
        {
            var dbContext = sp.GetRequiredService<IDbContext>();
            return Select(sp, o => o.Countries) switch
            {
                PersistenceProvider.LlbGen => new CachingCountriesRepository(
                    new LlbGenCountriesRepository(dbContext), sp.GetRequiredService<HybridCache>()),
                PersistenceProvider.Ef => new CachingCountriesRepository(
                    new EfCountriesRepository(sp.GetRequiredService<AppDbContext>()), sp.GetRequiredService<HybridCache>()),
                var provider => throw Unsupported(nameof(ICountriesRepository), provider)
            };
        });

        services.AddScoped<IInfoServiceRepository>(sp =>
        {
            var dbContext = sp.GetRequiredService<IDbContext>();
            return Select(sp, o => o.InfoService) switch
            {
                PersistenceProvider.LlbGen => new LlbGenInfoServiceRepository(dbContext),
                PersistenceProvider.Ef => new EfInfoServiceRepository(sp.GetRequiredService<AppDbContext>()),
                var provider => throw Unsupported(nameof(IInfoServiceRepository), provider)
            };
        });

        services.AddScoped<ISentNewsletterRepository>(sp =>
        {
            var dbContext = sp.GetRequiredService<IDbContext>();
            return Select(sp, o => o.SentNewsletter) switch
            {
                PersistenceProvider.LlbGen => new LlbGenSentNewsletterRepository(dbContext),
                PersistenceProvider.Ef => new EfSentNewsletterRepository(sp.GetRequiredService<AppDbContext>()),
                var provider => throw Unsupported(nameof(ISentNewsletterRepository), provider)
            };
        });

        return services;
    }

    private static PersistenceProvider Select(IServiceProvider sp, Func<PersistenceOptions, PersistenceProvider> select) =>
        select(sp.GetRequiredService<IOptions<PersistenceOptions>>().Value);

    private static NotSupportedException Unsupported(string aggregate, PersistenceProvider provider) =>
        new($"Persistence provider '{provider}' is not supported for {aggregate}.");
}
