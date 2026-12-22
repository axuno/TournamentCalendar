using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using TournamentCalendar.Data;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

namespace TournamentCalendar.Tests;

/// <summary>
/// Records the current LLBLGen behavior of <see cref="CountriesRepository"/>.
/// These tests are read-only and run against the LocalDB reference data.
/// </summary>
[TestFixture]
public class CountriesRepositoryCharacterizationTests
{
    private TournamentAppFactory _factory = null!;
    private CountriesRepository _repository = null!;

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        var dbContext = _factory.Services.GetRequiredService<IDbContext>();
        _repository = new CountriesRepository(dbContext);
    }

    [OneTimeTearDown]
    public void GlobalTeardown()
    {
        _factory.Dispose();
    }

    [Test]
    public async Task GetCountriesList_WithExistingIds_ReturnsOnlyRequestedCountries()
    {
        var countries = new EntityCollection<CountryEntity>();

        await _repository.GetCountriesList(countries, ["AD", "AE", "AF"], CancellationToken.None);

        Assert.That(countries.Select(c => c.Id), Is.EquivalentTo(new[] { "AD", "AE", "AF" }));
    }

    [Test]
    public async Task GetCountriesList_WithEmptyIds_ClearsCollectionAndReturnsNothing()
    {
        var countries = new EntityCollection<CountryEntity>();
        await _repository.GetCountriesList(countries, ["AD"], CancellationToken.None);
        Assert.That(countries, Has.Count.EqualTo(1));

        await _repository.GetCountriesList(countries, [], CancellationToken.None);

        Assert.That(countries, Is.Empty);
    }

    [Test]
    public async Task GetCountriesList_WithUnknownIds_IgnoresThemWithoutError()
    {
        var countries = new EntityCollection<CountryEntity>();

        await _repository.GetCountriesList(countries, ["AD", "XX"], CancellationToken.None);

        Assert.That(countries.Select(c => c.Id), Is.EquivalentTo(new[] { "AD" }));
    }

    [Test]
    public async Task GetCountriesList_WithDuplicateIds_ReturnsEachCountryOnce()
    {
        var countries = new EntityCollection<CountryEntity>();

        await _repository.GetCountriesList(countries, ["AD", "AD"], CancellationToken.None);

        Assert.That(countries.Select(c => c.Id), Is.EquivalentTo(new[] { "AD" }));
    }

    [Test]
    public async Task GetCountriesList_CalledAgain_ReplacesPreviousContent()
    {
        var countries = new EntityCollection<CountryEntity>();
        await _repository.GetCountriesList(countries, ["AD"], CancellationToken.None);

        await _repository.GetCountriesList(countries, ["AE", "AF"], CancellationToken.None);

        Assert.That(countries.Select(c => c.Id), Is.EquivalentTo(new[] { "AE", "AF" }));
    }

    [Test]
    public async Task GetCountriesList_ReturnsDatabaseValues()
    {
        var countries = new EntityCollection<CountryEntity>();

        await _repository.GetCountriesList(countries, ["AD"], CancellationToken.None);

        var andorra = countries.Single();
        Assert.That(andorra.Name, Is.EqualTo("Andorra"));
        Assert.That(andorra.Iso3, Is.EqualTo("AND"));
    }

    [Test]
    public void GetCountriesList_WithCancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var countries = new EntityCollection<CountryEntity>();

        Assert.That(
            async () => await _repository.GetCountriesList(countries, ["AD"], cts.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }
}
