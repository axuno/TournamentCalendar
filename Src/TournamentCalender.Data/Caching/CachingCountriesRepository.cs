using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Hybrid;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Data.Caching;

/// <summary>
/// Caches the countries of an <see cref="ICountriesRepository"/> per set of requested IDs.
/// Cached objects are copied on read, so changing a returned object never changes a cached result.
/// </summary>
public sealed class CachingCountriesRepository : ICountriesRepository
{
    /// <summary>
    /// The tag for all countries caches. Caches can be purged using this tag.
    /// </summary>
    public const string CacheTag = "Countries";

    private const string KeyPrefix = "countries:";

    private static readonly TimeSpan CacheDuration = TimeSpan.FromDays(1);
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = CacheDuration, LocalCacheExpiration = CacheDuration };
    private static readonly string[] Tags = [CacheTag];

    private readonly ICountriesRepository _inner;
    private readonly HybridCache _cache;

    public CachingCountriesRepository(ICountriesRepository inner, HybridCache cache)
    {
        _inner = inner;
        _cache = cache;
    }

    public async Task<IReadOnlyList<Country>> GetCountriesList(IReadOnlyCollection<string> forIds, CancellationToken cancellationToken)
    {
        var countries = await _cache.GetOrCreateAsync<List<Country>>(
            CreateKey(forIds),
            async token => (await _inner.GetCountriesList(forIds, token)).ToList(),
            CacheOptions,
            Tags,
            cancellationToken);
        return countries.Select(CloneCountry).ToList();
    }

    // The length prefix keeps different ID sets from producing the same key, even if an ID contains separators.
    private static string CreateKey(IReadOnlyCollection<string> forIds)
    {
        var ids = forIds.Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal);
        return KeyPrefix + string.Concat(ids.Select(id => $"{id.Length}:{id};"));
    }

    private static Country CloneCountry(Country source) => new()
    {
        Id = source.Id,
        Iso3 = source.Iso3,
        Name = source.Name,
        NameEn = source.NameEn,
        CreatedOn = source.CreatedOn,
        ModifiedOn = source.ModifiedOn,
    };
}
