using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using TournamentCalendar.Data.Caching;

namespace TournamentCalendar.Tests;

/// <summary>
/// Purges the calendar cache entries the same way <see cref="CachingCalendarRepository"/> does after a save.
/// </summary>
public static class CalendarCachePurge
{
    public static ValueTask PurgeAsync(IServiceProvider services) =>
        services.GetRequiredService<HybridCache>().RemoveByTagAsync(CachingCalendarRepository.CacheTag);
}
