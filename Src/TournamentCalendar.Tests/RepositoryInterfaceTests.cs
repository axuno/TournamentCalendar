using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using TournamentCalender.Data;
using TournamentCalendar.Data;
using TournamentCalendar.Data.LlbGen;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;
using TournamentCalendar.Models.Newsletter;
using TournamentCalendar.Services;
using TournamentCalendarDAL.EntityClasses;

namespace TournamentCalendar.Tests;

/// <summary>
/// Tests the persistence-neutral repository interfaces as resolved from the application's DI container.
/// </summary>
[TestFixture]
public class RepositoryInterfaceTests
{
    // Later than any date used by other fixtures, so the row is always the newest one
    private static readonly DateTime NewsletterMarker = new(2199, 1, 1, 10, 0, 0);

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

    [Test]
    public void AppDb_ExposesRepositoriesRegisteredInDi()
    {
        Assert.That(_appDb.CountriesRepository, Is.TypeOf<LlbGenCountriesRepository>());
        Assert.That(_appDb.CountriesRepository, Is.SameAs(_scope.ServiceProvider.GetRequiredService<ICountriesRepository>()));
        Assert.That(_appDb.InfoServiceRepository, Is.TypeOf<LlbGenInfoServiceRepository>());
        Assert.That(_appDb.InfoServiceRepository, Is.SameAs(_scope.ServiceProvider.GetRequiredService<IInfoServiceRepository>()));
        Assert.That(_appDb.SentNewsletterRepository, Is.TypeOf<LlbGenSentNewsletterRepository>());
        Assert.That(_appDb.SentNewsletterRepository, Is.SameAs(_scope.ServiceProvider.GetRequiredService<ISentNewsletterRepository>()));
    }

    [Test]
    public async Task Countries_GetCountriesList_MapsAllColumns()
    {
        var expected = new CountryEntity("AD");
        using (var da = _appDb.DbContext.GetNewAdapter())
        {
            Assert.That(da.FetchEntity(expected), Is.True);
        }

        var country = (await _appDb.CountriesRepository.GetCountriesList(["AD"], CancellationToken.None)).Single();

        Assert.That(country.Id, Is.EqualTo("AD"));
        Assert.That(country.Iso3, Is.EqualTo(expected.Iso3));
        Assert.That(country.Name, Is.EqualTo(expected.Name));
        Assert.That(country.NameEn, Is.EqualTo(expected.NameEn));
        Assert.That(country.CreatedOn, Is.EqualTo(expected.CreatedOn));
        Assert.That(country.ModifiedOn, Is.EqualTo(expected.ModifiedOn));
    }

    [Test]
    public async Task Countries_GetCountriesList_IgnoresUnknownAndDuplicateIds()
    {
        var countries = await _appDb.CountriesRepository.GetCountriesList(["AD", "AD", "XX", "AE"], CancellationToken.None);

        Assert.That(countries.Select(c => c.Id), Is.EquivalentTo(new[] { "AD", "AE" }));
    }

    [Test]
    public async Task Countries_ChangingAResult_DoesNotAffectLaterCalls()
    {
        var first = (await _appDb.CountriesRepository.GetCountriesList(["AD"], CancellationToken.None)).Single();
        first.Name = "changed";

        var second = (await _appDb.CountriesRepository.GetCountriesList(["AD"], CancellationToken.None)).Single();

        Assert.That(second.Name, Is.EqualTo("Andorra"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SentNewsletter_Add_RoundTripsAllColumns(bool isCompleted)
    {
        var newsletter = new SentNewsletter
        {
            StartedOn = NewsletterMarker,
            CompletedOn = isCompleted ? NewsletterMarker.AddHours(1) : null,
            NumOfTournaments = 7,
            NumOfRecipients = 42
        };

        try
        {
            Assert.That(await _appDb.SentNewsletterRepository.Add(newsletter, CancellationToken.None), Is.True);

            var actual = (await _appDb.SentNewsletterRepository.GetLastNewsletters(CancellationToken.None))[0];

            Assert.That(actual.Id, Is.GreaterThan(0));
            Assert.That(actual.StartedOn, Is.EqualTo(newsletter.StartedOn));
            Assert.That(actual.CompletedOn, Is.EqualTo(newsletter.CompletedOn));
            Assert.That(actual.NumOfTournaments, Is.EqualTo(7));
            Assert.That(actual.NumOfRecipients, Is.EqualTo(42));
        }
        finally
        {
            await DeleteNewsletters(n => n.StartedOn == NewsletterMarker);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task InfoService_SaveAndDelete_RoundTripsAllColumns(bool hasOptionalValues)
    {
        var repository = _appDb.InfoServiceRepository;
        var registration = CreateRegistration(hasOptionalValues);

        try
        {
            Assert.That(await repository.Save(registration, CancellationToken.None), Is.True);
            Assert.That(registration.Id, Is.GreaterThan(0));
            Assert.That(repository.GetRegistrationByGuid(registration.Guid), Is.EqualTo(registration).UsingPropertiesComparer());
            Assert.That(repository.GetRegistrationByEmail(registration.Email.ToUpperInvariant()), Is.EqualTo(registration).UsingPropertiesComparer());

            var changed = CreateRegistration(!hasOptionalValues);
            changed.Id = registration.Id;
            Assert.That(await repository.Save(changed, CancellationToken.None), Is.True);
            Assert.That(changed.Id, Is.EqualTo(registration.Id));
            Assert.That(repository.GetRegistrationByGuid(registration.Guid), Is.Null);
            Assert.That(repository.GetRegistrationByGuid(changed.Guid), Is.EqualTo(changed).UsingPropertiesComparer());

            Assert.That(await repository.Delete(registration.Id, CancellationToken.None), Is.True);
            Assert.That(repository.GetRegistrationByGuid(changed.Guid), Is.Null);
        }
        finally
        {
            await repository.Delete(registration.Id, CancellationToken.None);
        }
    }

    [Test]
    public async Task InfoService_SaveAndDelete_UnknownId_ReturnsFalse()
    {
        var registration = CreateRegistration(true);
        registration.Id = -1;

        Assert.That(await _appDb.InfoServiceRepository.Save(registration, CancellationToken.None), Is.False);
        Assert.That(await _appDb.InfoServiceRepository.Delete(-1, CancellationToken.None), Is.False);
        Assert.That(_appDb.InfoServiceRepository.GetRegistrationByEmail(registration.Email), Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task InfoService_GetActiveSubscribers_ReturnsOnlyConfirmed(bool isConfirmed)
    {
        var registration = CreateRegistration(isConfirmed);

        try
        {
            Assert.That(await _appDb.InfoServiceRepository.Save(registration, CancellationToken.None), Is.True);

            var subscribers = await _appDb.InfoServiceRepository.GetActiveSubscribers(CancellationToken.None);
            var recipients = await new NewsletterModel(_appDb, new UserLocation(null, null)).GetRecipients();

            Assert.That(subscribers.Any(s => s.Id == registration.Id), Is.EqualTo(isConfirmed));
            Assert.That(subscribers.All(s => s.ConfirmedOn.HasValue), Is.True);
            Assert.That(recipients.Any(r => r.Address == registration.Email), Is.EqualTo(isConfirmed));
        }
        finally
        {
            await _appDb.InfoServiceRepository.Delete(registration.Id, CancellationToken.None);
        }
    }

    private static InfoServiceRegistration CreateRegistration(bool hasOptionalValues)
    {
        var guid = Guid.NewGuid().ToString("N");
        return new InfoServiceRegistration
        {
            Guid = guid,
            Email = $"{guid}@example.org",
            Gender = hasOptionalValues ? "f" : "m",
            FirstName = hasOptionalValues ? "Erika" : "Max",
            LastName = hasOptionalValues ? "Muster" : "Alt",
            CountryId = hasOptionalValues ? "DE" : null,
            ZipCode = hasOptionalValues ? "86150" : string.Empty,
            City = hasOptionalValues ? "Augsburg" : string.Empty,
            Street = hasOptionalValues ? "Teststr. 1" : string.Empty,
            Latitude = hasOptionalValues ? 48.1 : null,
            Longitude = hasOptionalValues ? 11.5 : null,
            MaxDistance = hasOptionalValues ? 100 : null,
            SubscribedOn = new DateTime(2020, 1, 2, 3, 4, hasOptionalValues ? 5 : 6),
            ModifiedOn = new DateTime(2021, 1, 2, 3, 4, hasOptionalValues ? 5 : 6),
            ConfirmedOn = hasOptionalValues ? new DateTime(2022, 1, 2, 3, 4, 5) : null
        };
    }

    [Test]
    public async Task GeoLocationEditModel_GetCountriesList_KeepsConfiguredOrder()
    {
        var model = new Models.GeoLocation.EditModel().SetAppDb(_appDb);

        var countries = (await model.GetCountriesList()).ToList();

        Assert.That(countries.Select(c => c.Value), Is.EqualTo(new[] { "DE", "AT", "CH", "LI", "IT", "NL", "BE", "LU", "FR", "PL", "DK", "CZ", "SK" }));
        Assert.That(countries.Select(c => c.Text), Has.All.Not.Empty);
    }

    [Test]
    public async Task NewsletterModel_WithEmptyTable_CreatesFirstRecord()
    {
        var existing = await _appDb.SentNewsletterRepository.GetLastNewsletters(CancellationToken.None);
        Assume.That(existing, Is.Empty, "Requires an empty SentNewsletters table");

        try
        {
            var model = await new NewsletterModel(_appDb, new UserLocation(null, null)).InitializeAndLoad(CancellationToken.None);

            Assert.That(model.Newsletters, Has.Count.EqualTo(1));
            Assert.That(model.LastSendDate, Is.EqualTo(DateTime.Now).Within(TimeSpan.FromMinutes(1)));
            Assert.That(model.Newsletters[0].CompletedOn, Is.EqualTo(model.LastSendDate));
        }
        finally
        {
            // The table was empty before, so every row was created by this test
            await DeleteNewsletters(_ => true);
        }
    }

    private async Task DeleteNewsletters(Func<SentNewsletterEntity, bool> filter)
    {
        var repository = new SentNewsletterRepository(_appDb.DbContext);
        foreach (var entity in (await repository.GetLastNewsletters(CancellationToken.None)).Where(filter))
        {
            await repository.Delete(entity, CancellationToken.None);
        }
    }
}
