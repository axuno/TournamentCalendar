using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using TournamentCalendar.Data;
using TournamentCalendar.Data.Ef;
using TournamentCalendar.Data.LlbGen;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Tests;

/// <summary>
/// Verifies that <see cref="EfCountriesRepository"/> returns the same countries as <see cref="LlbGenCountriesRepository"/>.
/// These tests are read-only and run against the LocalDB reference data.
/// </summary>
[TestFixture]
public class CountriesParityTests
{
    private TournamentAppFactory _factory = null!;
    private IServiceScope _scope = null!;
    private AppDbContext _dbContext = null!;
    private ICountriesRepository _llbGen = null!;
    private ICountriesRepository _ef = null!;

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        _scope = _factory.Services.CreateScope();
        _dbContext = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _llbGen = new LlbGenCountriesRepository(_factory.Services.GetRequiredService<IDbContext>());
        _ef = new EfCountriesRepository(_dbContext);
    }

    [OneTimeTearDown]
    public void GlobalTeardown()
    {
        _scope.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task GetCountriesList_WithExistingIds_MatchesLlbGen()
    {
        var ef = await AssertParityAsync(["AD", "AE", "AF"]);

        Assert.That(ef.Select(c => c.Id), Is.EquivalentTo(new[] { "AD", "AE", "AF" }));
    }

    [Test]
    public async Task GetCountriesList_WithEmptyIds_MatchesLlbGen()
    {
        var ef = await AssertParityAsync([]);

        Assert.That(ef, Is.Empty);
    }

    [Test]
    public async Task GetCountriesList_WithUnknownIds_MatchesLlbGen()
    {
        var ef = await AssertParityAsync(["AD", "XX"]);

        Assert.That(ef.Select(c => c.Id), Is.EquivalentTo(new[] { "AD" }));
    }

    [Test]
    public async Task GetCountriesList_WithDuplicateIds_MatchesLlbGen()
    {
        var ef = await AssertParityAsync(["AD", "AD"]);

        Assert.That(ef.Select(c => c.Id), Is.EquivalentTo(new[] { "AD" }));
    }

    [Test]
    public async Task GetCountriesList_WithLowercaseId_MatchesLlbGen()
    {
        // The database collation is case-insensitive, but the legacy result is case-sensitive.
        var ef = await AssertParityAsync(["ad"]);

        Assert.That(ef, Is.Empty);
    }

    [Test]
    public async Task GetCountriesList_WithTrailingSpaceId_MatchesLlbGen()
    {
        // The database collation ignores trailing spaces, but the legacy result does not.
        var ef = await AssertParityAsync(["AD "]);

        Assert.That(ef, Is.Empty);
    }

    [Test]
    public async Task GetCountriesList_WithAllCountries_MatchesLlbGen()
    {
        var allIds = await _dbContext.Countries.AsNoTracking().Select(c => c.Id).ToListAsync();
        Assert.That(allIds, Is.Not.Empty);

        var ef = await AssertParityAsync(allIds.ToArray());

        Assert.That(ef, Has.Count.EqualTo(allIds.Count));
    }

    [Test]
    public async Task GetAllCountries_MatchesLlbGen()
    {
        var llbGen = await _llbGen.GetAllCountries(CancellationToken.None);
        var ef = await _ef.GetAllCountries(CancellationToken.None);

        Assert.That(ef, Is.Not.Empty);
        Assert.That(ef.Select(ToValues), Is.EquivalentTo(llbGen.Select(ToValues)));
    }

    [Test]
    public void GetCountriesList_WithCancelledToken_BothThrowOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.That(
            async () => await _llbGen.GetCountriesList(["AD"], cts.Token),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(
            async () => await _ef.GetCountriesList(["AD"], cts.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    private async Task<IReadOnlyList<Country>> AssertParityAsync(string[] ids)
    {
        var llbGen = await _llbGen.GetCountriesList(ids, CancellationToken.None);
        var ef = await _ef.GetCountriesList(ids, CancellationToken.None);

        Assert.That(ef.Select(ToValues), Is.EquivalentTo(llbGen.Select(ToValues)));
        return ef;
    }

    private static CountryValues ToValues(Country country) =>
        new(country.Id, country.Iso3, country.Name, country.NameEn, country.CreatedOn, country.ModifiedOn);

    private sealed record CountryValues(string Id, string Iso3, string Name, string NameEn, DateTime CreatedOn, DateTime ModifiedOn);
}
