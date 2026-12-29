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
/// Caches all countries of an <see cref="ICountriesRepository"/> under one key. Requested IDs are filtered in memory,
/// so the number of cache entries does not depend on the IDs that callers request.
/// Cached objects are copied on read, so changing a returned object never changes a cached result.
/// </summary>
public sealed class CachingCountriesRepository : ICountriesRepository
{
    /// <summary>
    /// The tag for all countries caches. Caches can be purged using this tag.
    /// </summary>
    public const string CacheTag = "Countries";

    private const string AllCountriesKey = "countries:all";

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
        var requestedIds = new HashSet<string>(forIds, StringComparer.Ordinal);
        var allCountries = await LoadAllCountries(cancellationToken);
        return allCountries.Where(c => requestedIds.Contains(c.Id)).Select(CloneCountry).ToList();
    }

    public async Task<IReadOnlyList<Country>> GetAllCountries(CancellationToken cancellationToken)
    {
        var allCountries = await LoadAllCountries(cancellationToken);
        return allCountries.Select(CloneCountry).ToList();
    }

    private ValueTask<List<Country>> LoadAllCountries(CancellationToken cancellationToken) =>
        _cache.GetOrCreateAsync<List<Country>>(
            AllCountriesKey,
            async token => (await _inner.GetAllCountries(token)).ToList(),
            CacheOptions,
            Tags,
            cancellationToken);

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

