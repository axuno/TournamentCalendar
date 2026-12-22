using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalender.Data;
using TournamentCalendar.Data;
using TournamentCalendar.Data.Caching;
using TournamentCalendar.Data.Ef;
using TournamentCalendar.Data.LlbGen;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;
using TournamentCalendar.Models.Newsletter;
using TournamentCalendar.Services;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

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
        Assert.That(_appDb.CalendarRepository, Is.TypeOf<CachingCalendarRepository>());
        Assert.That(_appDb.CalendarRepository, Is.SameAs(_scope.ServiceProvider.GetRequiredService<ICalendarRepository>()));
        Assert.That(_appDb.CountriesRepository, Is.TypeOf<CachingCountriesRepository>());
        Assert.That(_appDb.CountriesRepository, Is.SameAs(_scope.ServiceProvider.GetRequiredService<ICountriesRepository>()));
        var infoServiceProvider = _scope.ServiceProvider.GetRequiredService<IOptions<PersistenceOptions>>().Value.InfoService;
        var expectedInfoServiceType = infoServiceProvider == PersistenceProvider.Ef
            ? typeof(EfInfoServiceRepository)
            : typeof(LlbGenInfoServiceRepository);
        Assert.That(_appDb.InfoServiceRepository, Is.TypeOf(expectedInfoServiceType));
        Assert.That(_appDb.InfoServiceRepository, Is.SameAs(_scope.ServiceProvider.GetRequiredService<IInfoServiceRepository>()));
        var sentNewsletterProvider = _scope.ServiceProvider.GetRequiredService<IOptions<PersistenceOptions>>().Value.SentNewsletter;
        var expectedSentNewsletterType = sentNewsletterProvider == PersistenceProvider.Ef
            ? typeof(EfSentNewsletterRepository)
            : typeof(LlbGenSentNewsletterRepository);
        Assert.That(_appDb.SentNewsletterRepository, Is.TypeOf(expectedSentNewsletterType));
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

    [TestCase(true)]
    [TestCase(false)]
    public async Task Calendar_Save_RoundTripsAllColumns(bool hasOptionalValues)
    {
        var repository = _appDb.CalendarRepository;
        var tournament = CreateTournament(hasOptionalValues);
        var changed = CreateTournament(!hasOptionalValues);

        try
        {
            Assert.That(await repository.Save(tournament, CancellationToken.None), Is.True);
            Assert.That(tournament.Id, Is.GreaterThan(0));
            Assert.That(repository.GetTournamentByGuid(tournament.Guid), Is.EqualTo(tournament).UsingPropertiesComparer());
            Assert.That(NullColumns(tournament.Id), hasOptionalValues ? Is.Empty : Is.EquivalentTo(OptionalTextColumns));

            changed.Id = tournament.Id;
            Assert.That(await repository.Save(changed, CancellationToken.None), Is.True);
            Assert.That(changed.Id, Is.EqualTo(tournament.Id));
            Assert.That(repository.GetTournamentByGuid(tournament.Guid), Is.Null);
            Assert.That(repository.GetTournamentByGuid(changed.Guid), Is.EqualTo(changed).UsingPropertiesComparer());
            Assert.That(NullColumns(changed.Id), hasOptionalValues ? Is.EquivalentTo(OptionalTextColumns) : Is.Empty);
        }
        finally
        {
            await DeleteTournaments(tournament, changed);
        }
    }

    [Test]
    public async Task Calendar_Save_UnknownId_ReturnsFalse()
    {
        var tournament = CreateTournament(true);
        tournament.Id = -1;

        Assert.That(await _appDb.CalendarRepository.Save(tournament, CancellationToken.None), Is.False);
        Assert.That(_appDb.CalendarRepository.GetTournamentByGuid(tournament.Guid), Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Calendar_Save_KeepsStoredEmptyAndNullTexts(bool isNull)
    {
        var tournament = CreateTournament(false);

        try
        {
            Assert.That(await _appDb.CalendarRepository.Save(tournament, CancellationToken.None), Is.True);
            if (!isNull)
            {
                using var da = _appDb.DbContext.GetNewAdapter();
                da.UpdateEntitiesDirectly(new CalendarEntity { Special = string.Empty, Info = string.Empty },
                    new RelationPredicateBucket(CalendarFields.Id == tournament.Id));
            }
            var before = NullColumns(tournament.Id);
            Assert.That(before, Has.Length.EqualTo(OptionalTextColumns.Length - (isNull ? 0 : 2)), "Test setup");

            tournament.TournamentName = "Changed";
            Assert.That(await _appDb.CalendarRepository.Save(tournament, CancellationToken.None), Is.True);

            Assert.That(NullColumns(tournament.Id), Is.EquivalentTo(before));
        }
        finally
        {
            await DeleteTournaments(tournament);
        }
    }

    [Test]
    public async Task Calendar_ChangingAResult_DoesNotAffectLaterCalls()
    {
        var repository = _appDb.CalendarRepository;
        var tournament = CreateTournament(true);
        tournament.DeletedOn = null;

        try
        {
            Assert.That(await repository.Save(tournament, CancellationToken.None), Is.True);

            (await repository.GetActiveTournaments(CancellationToken.None)).Single(t => t.Id == tournament.Id).City = "changed";
            (await repository.GetActiveTournaments(tournament.ModifiedOn, CancellationToken.None)).Single(t => t.Id == tournament.Id).City = "changed";
            (await repository.GetActiveTournament(tournament.Id, CancellationToken.None))!.City = "changed";
            (await repository.GetSurfaces(CancellationToken.None))[0].Description = "changed";
            (await repository.GetPlayingAbilities(CancellationToken.None))[0].Description = "changed";

            Assert.That(await repository.GetActiveTournament(tournament.Id, CancellationToken.None), Is.EqualTo(tournament).UsingPropertiesComparer());
            Assert.That((await repository.GetSurfaces(CancellationToken.None)).Select(s => s.Description), Has.None.EqualTo("changed"));
            Assert.That((await repository.GetPlayingAbilities(CancellationToken.None)).Select(a => a.Description), Has.None.EqualTo("changed"));
        }
        finally
        {
            await DeleteTournaments(tournament);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Calendar_GetPossibleDuplicate_IgnoresDeletedAndItself(bool isDeleted)
    {
        var repository = _appDb.CalendarRepository;
        var stored = CreateTournament(true);
        stored.DeletedOn = isDeleted ? stored.DeletedOn : null;

        try
        {
            Assert.That(await repository.Save(stored, CancellationToken.None), Is.True);

            var expected = isDeleted ? (long?) null : stored.Id;
            var other = CreateTournament(true);
            Assert.That((await repository.GetPossibleDuplicate(other, CancellationToken.None))?.Id, Is.EqualTo(expected), "New tournament");
            other.Id = -1;
            Assert.That((await repository.GetPossibleDuplicate(other, CancellationToken.None))?.Id, Is.EqualTo(expected), "Existing tournament");
            Assert.That(await repository.GetPossibleDuplicate(stored, CancellationToken.None), Is.Null);
        }
        finally
        {
            await DeleteTournaments(stored);
        }
    }

    [Test]
    public void Tournament_HasSameValuesAs_DetectsEveryChangedColumn()
    {
        var original = CreateTournament(true);
        var different = CreateTournament(false);
        different.Id = 1;

        foreach (var property in typeof(Tournament).GetProperties())
        {
            var copy = new Tournament();
            copy.CopyFrom(original);
            Assert.That(copy.HasSameValuesAs(original), Is.True);

            property.SetValue(copy, property.GetValue(different));
            Assert.That(copy.HasSameValuesAs(original), Is.False, property.Name);
        }
    }

    private static readonly string[] OptionalTextColumns =
    [
        nameof(Tournament.Venue), nameof(Tournament.PostalCode), nameof(Tournament.City), nameof(Tournament.Street), nameof(Tournament.Info),
        nameof(Tournament.Organizer), nameof(Tournament.ContactAddress), nameof(Tournament.Email), nameof(Tournament.Website),
        nameof(Tournament.PostedByName), nameof(Tournament.PostedByEmail), nameof(Tournament.PostedByPassword),
        nameof(Tournament.AttachmentFile), nameof(Tournament.Special), nameof(Tournament.CreatedByUser)
    ];

    private static Tournament CreateTournament(bool hasOptionalValues)
    {
        string Optional(string value) => hasOptionalValues ? value : string.Empty;
        var second = hasOptionalValues ? 5 : 6;

        return new Tournament
        {
            Guid = Guid.NewGuid().ToString("N"),
            TournamentName = hasOptionalValues ? "Test-Cup" : "Alt-Cup",
            DateFrom = new DateTime(2099, 3, 1, 10, 0, second),
            DateTo = new DateTime(2099, 3, 2, 18, 0, second),
            ClosingDate = new DateTime(2099, 2, 1, 0, 0, second),
            Venue = Optional("Halle"),
            CountryId = hasOptionalValues ? "DE" : "AT",
            PostalCode = Optional("rit-86150"),
            City = Optional("Augsburg"),
            Street = Optional("Teststr. 1"),
            Longitude = hasOptionalValues ? 11.5 : null,
            Latitude = hasOptionalValues ? 48.1 : null,
            NumOfTeams = hasOptionalValues ? 12 : 13,
            NumPlayersMale = hasOptionalValues ? 2 : 1,
            IsMinPlayersMale = hasOptionalValues,
            NumPlayersFemale = hasOptionalValues ? 4 : 3,
            IsMinPlayersFemale = !hasOptionalValues,
            Surface = hasOptionalValues ? 2 : 3,
            PlayingAbilityFrom = hasOptionalValues ? 3 : 4,
            PlayingAbilityTo = hasOptionalValues ? 5 : 6,
            EntryFee = hasOptionalValues ? 12.5m : 0,
            Bond = hasOptionalValues ? 30.25m : 0,
            Info = Optional("Info"),
            Organizer = Optional("VC Test"),
            ContactAddress = Optional("Erika Muster"),
            Email = Optional("contact@example.org"),
            Website = Optional("https://www.example.org"),
            PostedByName = Optional("Max Muster"),
            PostedByEmail = Optional("max@example.org"),
            PostedByPassword = Optional("password"),
            AttachmentFile = Optional("file.pdf"),
            Special = Optional("special"),
            ApprovedOn = hasOptionalValues ? new DateTime(2022, 1, 2, 3, 4, 5) : null,
            DeletedOn = hasOptionalValues ? new DateTime(2023, 1, 2, 3, 4, 5) : null,
            CreatedByUser = Optional("user"),
            CreatedOn = new DateTime(2020, 1, 2, 3, 4, second),
            ModifiedOn = new DateTime(2021, 1, 2, 3, 4, second)
        };
    }

    private string[] NullColumns(long tournamentId)
    {
        var entity = new CalendarEntity();
        using var da = _appDb.DbContext.GetNewAdapter();
        Assert.That(da.FetchEntityUsingUniqueConstraint(entity, new PredicateExpression(CalendarFields.Id == tournamentId)), Is.True);
        return Enumerable.Range(0, entity.Fields.Count).Select(i => entity.Fields[i])
            .Where(f => f.DataType == typeof(string) && f.CurrentValue is null).Select(f => f.Name).ToArray();
    }

    private async Task DeleteTournaments(params Tournament[] tournaments)
    {
        using var da = _appDb.DbContext.GetNewAdapter();
        foreach (var tournament in tournaments)
        {
            da.DeleteEntitiesDirectly(typeof(CalendarEntity), new RelationPredicateBucket(CalendarFields.Guid == tournament.Guid));
        }
        await CalendarCachePurge.PurgeAsync(_factory.Services);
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

    [Test]
    public async Task NewsletterModel_WithSeveralRecords_UsesNewestAsLastSendDate()
    {
        var existing = await _appDb.SentNewsletterRepository.GetLastNewsletters(CancellationToken.None);
        Assume.That(existing, Is.Empty, "Requires an empty SentNewsletters table");

        try
        {
            foreach (var day in new[] { 1, 2 })
            {
                await _appDb.SentNewsletterRepository.Add(new SentNewsletter
                {
                    StartedOn = new DateTime(2099, 1, day, 10, 0, 0),
                    CompletedOn = new DateTime(2099, 1, day, 10, 5, 0),
                    NumOfTournaments = 0,
                    NumOfRecipients = 0
                }, CancellationToken.None);
            }

            var model = await new NewsletterModel(_appDb, new UserLocation(null, null)).InitializeAndLoad(CancellationToken.None);

            Assert.That(model.LastSendDate, Is.EqualTo(new DateTime(2099, 1, 2, 10, 0, 0)));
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
