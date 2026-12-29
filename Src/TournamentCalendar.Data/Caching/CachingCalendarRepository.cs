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
/// Caches the active tournaments, surfaces and playing abilities of an <see cref="ICalendarRepository"/>.
/// Every save purges <see cref="CacheTag"/>. Cached objects are copied on read, so changing a returned object never changes a cached result.
/// </summary>
public sealed class CachingCalendarRepository : ICalendarRepository
{
    /// <summary>
    /// The tag for all calendar caches. Caches can be purged using this tag.
    /// </summary>
    public const string CacheTag = "Calendar";

    private const string ActiveTournamentsKey = "calendar:active";
    private const string SurfacesKey = "calendar:surfaces";
    private const string PlayingAbilitiesKey = "calendar:playing-abilities";

    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(60);
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = CacheDuration, LocalCacheExpiration = CacheDuration };
    private static readonly string[] Tags = [CacheTag];

    private readonly ICalendarRepository _inner;
    private readonly HybridCache _cache;

    public CachingCalendarRepository(ICalendarRepository inner, HybridCache cache)
    {
        _inner = inner;
        _cache = cache;
    }

    public Tournament? GetTournamentByGuid(string guid) => _inner.GetTournamentByGuid(guid);

    public async Task<IReadOnlyList<Tournament>> GetActiveTournaments(CancellationToken cancellationToken)
    {
        var tournaments = await GetCachedActiveTournaments(cancellationToken);
        return tournaments.Select(CloneTournament).ToList();
    }

    public async Task<IReadOnlyList<Tournament>> GetActiveTournaments(DateTime modifiedSince, CancellationToken cancellationToken)
    {
        var tournaments = await GetCachedActiveTournaments(cancellationToken);
        return tournaments.Where(t => t.ModifiedOn >= modifiedSince).Select(CloneTournament).ToList();
    }

    public async Task<Tournament?> GetActiveTournament(long id, CancellationToken cancellationToken)
    {
        var tournaments = await GetCachedActiveTournaments(cancellationToken);
        var tournament = tournaments.FirstOrDefault(t => t.Id == id);
        return tournament is null ? null : CloneTournament(tournament);
    }

    public Task<IReadOnlyList<Tournament>> GetActiveOrDeletedTournaments(DateTime from, CancellationToken cancellationToken) =>
        _inner.GetActiveOrDeletedTournaments(from, cancellationToken);

    public Task<Tournament?> GetPossibleDuplicate(Tournament tournament, CancellationToken cancellationToken) =>
        _inner.GetPossibleDuplicate(tournament, cancellationToken);

    public async Task<IReadOnlyList<TournamentSurface>> GetSurfaces(CancellationToken cancellationToken)
    {
        var surfaces = await _cache.GetOrCreateAsync<List<TournamentSurface>>(
            SurfacesKey,
            async token => (await _inner.GetSurfaces(token)).ToList(),
            CacheOptions,
            Tags,
            cancellationToken);
        return surfaces.Select(CloneSurface).ToList();
    }

    public async Task<IReadOnlyList<PlayingAbility>> GetPlayingAbilities(CancellationToken cancellationToken)
    {
        var playingAbilities = await _cache.GetOrCreateAsync<List<PlayingAbility>>(
            PlayingAbilitiesKey,
            async token => (await _inner.GetPlayingAbilities(token)).ToList(),
            CacheOptions,
            Tags,
            cancellationToken);
        return playingAbilities.Select(ClonePlayingAbility).ToList();
    }

    /// <summary>
    /// Purges the calendar caches even if the save throws, so that a failed save never leaves stale data behind.
    /// </summary>
    public async Task<bool> Save(Tournament tournament, CancellationToken cancellationToken)
    {
        try
        {
            return await _inner.Save(tournament, cancellationToken);
        }
        finally
        {
            await _cache.RemoveByTagAsync(CacheTag, CancellationToken.None);
        }
    }

    private async Task<List<Tournament>> GetCachedActiveTournaments(CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync<List<Tournament>>(
            ActiveTournamentsKey,
            async token => (await _inner.GetActiveTournaments(token)).ToList(),
            CacheOptions,
            Tags,
            cancellationToken);
    }

    private static Tournament CloneTournament(Tournament source)
    {
        var clone = new Tournament();
        clone.CopyFrom(source);
        return clone;
    }

    private static TournamentSurface CloneSurface(TournamentSurface source) =>
        new() { Id = source.Id, Description = source.Description };

    private static PlayingAbility ClonePlayingAbility(PlayingAbility source) =>
        new() { Strength = source.Strength, Description = source.Description };
}
