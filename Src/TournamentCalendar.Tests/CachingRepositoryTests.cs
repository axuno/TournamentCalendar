using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using TournamentCalendar.Data;
using TournamentCalendar.Data.Caching;
using TournamentCalendar.Data.Ef;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Tests;

/// <summary>
/// Tests the calendar and countries caches at the decorator level, as resolved from the application's DI container.
/// Test rows have GUIDs prefixed "ct-" and dates in 2099. Each row is deleted in <see cref="TearDown"/>.
/// </summary>
[TestFixture]
public class CachingRepositoryTests
{
    private TournamentAppFactory _factory = null!;
    private IServiceScope _scope = null!;
    private IAppDb _appDb = null!;

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        _scope = _factory.Services.CreateScope();
        _appDb = _scope.ServiceProvider.GetRequiredService<IAppDb>();
    }

    [OneTimeTearDown]
    public void GlobalTeardown()
    {
        _scope.Dispose();
        _factory.Dispose();
    }

    [TearDown]
    public async Task TearDown()
    {
        await TestRowPurge.DeleteRowsWithPrefixAsync(TestRowPurge.CtPrefix);
        await CalendarCachePurge.PurgeAsync(_factory.Services);
        await PurgeCountriesCacheAsync();
    }

    private async Task PurgeCountriesCacheAsync() =>
        await _factory.Services.GetRequiredService<HybridCache>().RemoveByTagAsync(CachingCountriesRepository.CacheTag);

    private static Tournament NewActiveTournament() => new()
    {
        Guid = "ct-" + Guid.NewGuid().ToString("N"),
        TournamentName = "Cache-Test",
        DateFrom = new DateTime(2099, 3, 1, 10, 0, 0),
        DateTo = new DateTime(2099, 3, 2, 18, 0, 0),
        ClosingDate = new DateTime(2099, 2, 1, 0, 0, 0),
        CountryId = "AT",
        PostalCode = "ct-" + Guid.NewGuid().ToString("N")[..7],
        NumOfTeams = 8,
        NumPlayersMale = 1,
        NumPlayersFemale = 1,
        Surface = 3,
        PlayingAbilityFrom = 4,
        PlayingAbilityTo = 4,
        EntryFee = 0,
        Bond = 0,
        CreatedOn = DateTime.Now,
        ModifiedOn = DateTime.Now,
        ApprovedOn = DateTime.Now
    };

    [Test]
    public async Task CalendarCache_DirectWriteStaysHidden_UntilSaveThroughDecorator()
    {
        var decorator = _appDb.CalendarRepository;
        var raw = new CalendarRepository(_scope.ServiceProvider.GetRequiredService<AppDbContext>());
        var tournament = NewActiveTournament();

        // Fill the cache, then write around it: no purge happens on the raw repository
        var before = await decorator.GetActiveTournaments(CancellationToken.None);
        Assert.That(before.Any(t => t.Guid == tournament.Guid), Is.False);

        Assert.That(await raw.Save(tournament, CancellationToken.None), Is.True);

        var stale = await decorator.GetActiveTournaments(CancellationToken.None);
        Assert.That(stale.Any(t => t.Guid == tournament.Guid), Is.False, "Cached result should not see the direct write yet");

        // A save through the decorator purges the calendar tag
        Assert.That(await decorator.Save(tournament, CancellationToken.None), Is.True);

        var fresh = await decorator.GetActiveTournaments(CancellationToken.None);
        Assert.That(fresh.Any(t => t.Guid == tournament.Guid), Is.True, "Save through the decorator should purge the cache");
    }

    [Test]
    public async Task CalendarCache_FailedSave_StillPurgesCache()
    {
        var cache = _factory.Services.GetRequiredService<HybridCache>();
        var inner = new SaveThrowingCalendarRepository();
        var decorator = new CachingCalendarRepository(inner, cache);
        await CalendarCachePurge.PurgeAsync(_factory.Services);

        await decorator.GetActiveTournaments(CancellationToken.None);
        Assert.That(inner.ActiveTournamentReads, Is.EqualTo(1));

        await Assert.ThrowsAsync<InvalidOperationException>(() => decorator.Save(NewActiveTournament(), CancellationToken.None));

        await decorator.GetActiveTournaments(CancellationToken.None);
        Assert.That(inner.ActiveTournamentReads, Is.EqualTo(2), "A failed save should still purge the cache");
    }

    [Test]
    public async Task CountriesCache_ManyDistinctIdSets_LoadsAllCountriesOnce()
    {
        await PurgeCountriesCacheAsync();
        var inner = new CountingCountriesRepository();
        var decorator = new CachingCountriesRepository(inner, _factory.Services.GetRequiredService<HybridCache>());

        for (var i = 0; i < 100; i++)
        {
            await decorator.GetCountriesList(["AD", $"X{i}"], CancellationToken.None);
        }

        Assert.That(inner.AllCountriesReads, Is.EqualTo(1), "Distinct ID sets should share one cached entry");
    }

    [Test]
    public async Task CountriesCache_FiltersRequestedIds_IgnoringUnknownAndDuplicates()
    {
        await PurgeCountriesCacheAsync();
        var decorator = new CachingCountriesRepository(new CountingCountriesRepository(), _factory.Services.GetRequiredService<HybridCache>());

        var countries = await decorator.GetCountriesList(["AE", "AE", "XX", "AD"], CancellationToken.None);

        Assert.That(countries.Select(c => c.Id), Is.EquivalentTo(new[] { "AD", "AE" }));
        Assert.That(await decorator.GetCountriesList(["ad"], CancellationToken.None), Is.Empty, "IDs are matched case-sensitively, as before");
    }

    [Test]
    public async Task CountriesCache_GetAllCountries_ReturnsEveryCountry()
    {
        await PurgeCountriesCacheAsync();
        var decorator = new CachingCountriesRepository(new CountingCountriesRepository(), _factory.Services.GetRequiredService<HybridCache>());

        var countries = await decorator.GetAllCountries(CancellationToken.None);

        Assert.That(countries.Select(c => c.Id), Is.EquivalentTo(new[] { "AD", "AE", "AF" }));
    }

    private sealed class CountingCountriesRepository : ICountriesRepository
    {
        private static readonly string[] Ids = ["AD", "AE", "AF"];

        public int AllCountriesReads { get; private set; }

        public Task<IReadOnlyList<Country>> GetCountriesList(IReadOnlyCollection<string> forIds, CancellationToken cancellationToken) => throw new NotSupportedException("The cache should filter the full list");

        public Task<IReadOnlyList<Country>> GetAllCountries(CancellationToken cancellationToken)
        {
            AllCountriesReads++;
            return Task.FromResult<IReadOnlyList<Country>>(Ids.Select(id => new Country { Id = id, Iso3 = id, Name = id, NameEn = id }).ToList());
        }
    }

    private sealed class SaveThrowingCalendarRepository : ICalendarRepository
    {
        public int ActiveTournamentReads { get; private set; }

        public Task<IReadOnlyList<Tournament>> GetActiveTournaments(CancellationToken cancellationToken)
        {
            ActiveTournamentReads++;
            return Task.FromResult<IReadOnlyList<Tournament>>(new List<Tournament>());
        }

        public Task<bool> Save(Tournament tournament, CancellationToken cancellationToken) => throw new InvalidOperationException("Simulated save failure");

        public Tournament? GetTournamentByGuid(string guid) => throw new NotSupportedException();
        public Task<IReadOnlyList<Tournament>> GetActiveTournaments(DateTime modifiedSince, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Tournament?> GetActiveTournament(long id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<Tournament>> GetActiveOrDeletedTournaments(DateTime from, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Tournament?> GetPossibleDuplicate(Tournament tournament, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<TournamentSurface>> GetSurfaces(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<PlayingAbility>> GetPlayingAbilities(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
