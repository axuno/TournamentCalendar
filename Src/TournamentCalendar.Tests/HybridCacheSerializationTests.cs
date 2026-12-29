using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Tests;

/// <summary>
/// Values written to the distributed (L2) cache must come back unchanged. Each <see cref="HybridCache"/> has its own memory (L1) cache,
/// so a read from a second instance that shares only L2 has to deserialize the value. Its factory must not run.
/// </summary>
[TestFixture]
public class HybridCacheSerializationTests
{
    private static readonly HybridCacheEntryOptions Options = new() { Expiration = TimeSpan.FromMinutes(5) };

    /// <summary>Reads go through the same wrapper as writes; reading through the raw MemoryDistributedCache missed the entry.</summary>
    private SignallingCache _l2 = null!;

    [SetUp]
    public void SetUp()
    {
        _l2 = new SignallingCache(new ServiceCollection().AddDistributedMemoryCache().BuildServiceProvider().GetRequiredService<IDistributedCache>());
    }

    private static HybridCache CreateHybridCache(IDistributedCache l2)
    {
        var services = new ServiceCollection();
        services.AddSingleton(l2);
        services.AddHybridCache();
        return services.BuildServiceProvider().GetRequiredService<HybridCache>();
    }

    private sealed class SignallingCache(IDistributedCache inner) : IDistributedCache
    {
        private readonly SemaphoreSlim _written = new(0);

        /// <summary>HybridCache writes L2 in the background, so a test waits here before reading from a second instance.</summary>
        public Task<bool> WaitForWriteAsync() => _written.WaitAsync(TimeSpan.FromSeconds(10));

        public byte[]? Get(string key) => inner.Get(key);
        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => inner.GetAsync(key, token);
        public void Refresh(string key) => inner.Refresh(key);
        public Task RefreshAsync(string key, CancellationToken token = default) => inner.RefreshAsync(key, token);
        public void Remove(string key) => inner.Remove(key);
        public Task RemoveAsync(string key, CancellationToken token = default) => inner.RemoveAsync(key, token);

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            inner.Set(key, value, options);
            _written.Release();
        }

        public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            await inner.SetAsync(key, value, options, token);
            _written.Release();
        }
    }

    [Test]
    public async Task Tournaments_RoundTripThroughDistributedCache()
    {
        var key = Guid.NewGuid().ToString();
        var written = new List<Tournament> { FullTournament(), EmptyOptionalsTournament() };
        await CreateHybridCache(_l2).GetOrCreateAsync<List<Tournament>>(key, _ => ValueTask.FromResult(written), Options);
        Assert.That(await _l2.WaitForWriteAsync(), Is.True, "L2 write did not complete");

        var read = await CreateHybridCache(_l2).GetOrCreateAsync<List<Tournament>>(
            key, _ => throw new InvalidOperationException("Value was not read from the distributed cache"), Options);

        Assert.Multiple(() =>
        {
            Assert.That(read, Has.Count.EqualTo(2));
            Assert.That(read[0].HasSameValuesAs(written[0]), Is.True, "Full tournament differs after round trip");
            Assert.That(read[1].HasSameValuesAs(written[1]), Is.True, "Tournament with empty optionals differs after round trip");
        });
    }

    [Test]
    public async Task Countries_RoundTripThroughDistributedCache()
    {
        var key = Guid.NewGuid().ToString();
        var created = new DateTime(2010, 1, 1, 12, 0, 0);
        var written = new List<Country>
        {
            new() { Id = "DE", Iso3 = "DEU", Name = "Deutschland", NameEn = "Germany", CreatedOn = created, ModifiedOn = created.AddDays(3) },
            new() { Id = "CH", Iso3 = "CHE", Name = "Schweiz", NameEn = "Switzerland", CreatedOn = created, ModifiedOn = created },
        };
        await CreateHybridCache(_l2).GetOrCreateAsync<List<Country>>(key, _ => ValueTask.FromResult(written), Options);
        Assert.That(await _l2.WaitForWriteAsync(), Is.True, "L2 write did not complete");

        var read = await CreateHybridCache(_l2).GetOrCreateAsync<List<Country>>(
            key, _ => throw new InvalidOperationException("Value was not read from the distributed cache"), Options);

        Assert.That(
            read.Select(c => (c.Id, c.Iso3, c.Name, c.NameEn, c.CreatedOn, c.ModifiedOn)),
            Is.EqualTo(written.Select(c => (c.Id, c.Iso3, c.Name, c.NameEn, c.CreatedOn, c.ModifiedOn))));
    }

    private static Tournament FullTournament() => new()
    {
        Id = 42,
        Guid = "pt-round-trip-full",
        TournamentName = "Turnier mit Ümlauten & €",
        DateFrom = new DateTime(2027, 5, 1, 9, 30, 0, 123).AddTicks(4567),
        DateTo = new DateTime(2027, 5, 2),
        ClosingDate = new DateTime(2027, 4, 1, 23, 59, 59),
        Venue = "Halle \"Nord\"",
        CountryId = "DE",
        PostalCode = "80331",
        City = "München",
        Street = "Altweg 2",
        Latitude = 48.1,
        Longitude = 11.5,
        NumOfTeams = 8,
        NumPlayersMale = 6,
        IsMinPlayersMale = true,
        NumPlayersFemale = 4,
        IsMinPlayersFemale = false,
        Surface = 2,
        PlayingAbilityFrom = 1,
        PlayingAbilityTo = 99,
        EntryFee = 12.345m,
        Bond = 0.5m,
        Info = "Zeile 1\r\nZeile 2",
        Organizer = "Verein",
        ContactAddress = "Adresse",
        Email = "info@example.org",
        Website = "https://example.org",
        PostedByName = "Max",
        PostedByEmail = "max@example.org",
        PostedByPassword = "secret",
        AttachmentFile = "file.pdf",
        Special = "Sonderregel",
        ApprovedOn = new DateTime(2027, 1, 2, 3, 4, 5, 6),
        DeletedOn = null,
        CreatedByUser = "user",
        CreatedOn = new DateTime(2026, 12, 31, 23, 0, 0),
        ModifiedOn = new DateTime(2027, 1, 1, 0, 0, 0).AddTicks(1),
    };

    private static Tournament EmptyOptionalsTournament() => new()
    {
        Id = 43,
        Guid = "pt-round-trip-empty",
        Latitude = null,
        Longitude = null,
        ApprovedOn = null,
        DeletedOn = null,
    };
}
