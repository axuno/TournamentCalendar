using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalender.Data;
using TournamentCalendar.Data;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;
using TournamentCalendarDAL.Linq;

namespace TournamentCalendar.Tests;

/// <summary>
/// Golden snapshots of repository output that is deterministic.
/// Each test writes only the projected values it captures, and fixed test markers keep the output stable.
/// Time-dependent queries (active tournaments, active subscribers) are deliberately not snapshotted,
/// because they depend on real data and on the current date.
/// Fixtures live in the Golden folder. Regenerate them with UPDATE_GOLDEN=1 and review the diff.
/// </summary>
[TestFixture]
public class GoldenSnapshotTests
{
    private const string SubscriberGuid = "ct-golden-subscriber";
    private const string SubscriberEmail = "ct-golden@example.invalid";
    private const string CalendarGuid = "ct-golden-calendar";
    private const string CalendarPostalCode = "ctgolden";

    private TournamentAppFactory _factory = null!;
    private IDbContext _dbContext = null!;
    private CountriesRepository _countries = null!;
    private SentNewsletterRepository _newsletters = null!;
    private InfoServiceRepository _infoService = null!;
    private CalendarRepository _calendar = null!;
    private GenericRepository _generic = null!;
    private long _surfaceId;
    private long _strength;

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        _dbContext = _factory.Services.GetRequiredService<IDbContext>();
        _countries = new CountriesRepository(_dbContext);
        _newsletters = new SentNewsletterRepository(_dbContext);
        _infoService = new InfoServiceRepository(_dbContext);
        _calendar = new CalendarRepository(_dbContext);
        _generic = new GenericRepository(_dbContext);

        using var da = _dbContext.GetNewAdapter();
        var metaData = new LinqMetaData(da);
        _surfaceId = metaData.Surface.Select(s => s.Id).First();
        _strength = metaData.PlayingAbility.OrderBy(p => p.Strength).Select(p => p.Strength).First();
    }

    [OneTimeTearDown]
    public void GlobalTeardown()
    {
        _factory.Dispose();
    }

    [TearDown]
    public async Task TearDown()
    {
        await TestRowPurge.DeleteRowsWithPrefixAsync(TestRowPurge.CtPrefix);
        await CalendarCachePurge.PurgeAsync(_factory.Services);
    }

    [Test]
    public async Task CountriesList_ForThreeIds_MatchesGolden()
    {
        var countries = new EntityCollection<CountryEntity>();
        await _countries.GetCountriesList(countries, ["AD", "AE", "AF"], CancellationToken.None);

        var snapshot = countries
            .OrderBy(c => c.Id)
            .Select(c => new { c.Id, c.Name, c.Iso3 })
            .ToList();

        GoldenFile.AssertMatches(snapshot, "CountriesList");
    }

    [Test]
    public async Task SentNewsletters_LastFour_MatchesGolden()
    {
        var inserted = new List<SentNewsletterEntity>();
        try
        {
            for (var day = 1; day <= 4; day++)
            {
                var entity = new SentNewsletterEntity
                {
                    StartedOn = new DateTime(2099, 1, day, 10, 0, 0),
                    CompletedOn = new DateTime(2099, 1, day, 10, 30, 0),
                    NumOfTournaments = day,
                    NumOfRecipients = day * 10
                };
                inserted.Add(entity);
                await _generic.Save(entity, false, CancellationToken.None);
            }

            var newsletters = await _newsletters.GetLastNewsletters(CancellationToken.None);
            var snapshot = newsletters
                .Select(n => new { n.StartedOn, n.CompletedOn, n.NumOfTournaments, n.NumOfRecipients })
                .ToList();

            GoldenFile.AssertMatches(snapshot, "SentNewsletters");
        }
        finally
        {
            foreach (var entity in inserted)
            {
                await _generic.Delete(entity, CancellationToken.None);
            }
        }
    }

    [Test]
    public async Task InfoServiceSubscriber_ByGuid_MatchesGolden()
    {
        await DeleteInfoServiceIfPresentAsync();
        var entity = new InfoServiceEntity
        {
            Guid = SubscriberGuid,
            Email = SubscriberEmail,
            UserName = string.Empty,
            UserPassword = string.Empty,
            Gender = "F",
            Title = string.Empty,
            FirstName = "Golden",
            LastName = "Fixture",
            ZipCode = string.Empty,
            City = string.Empty,
            Street = string.Empty,
            Comments = string.Empty,
            SubscribedOn = new DateTime(2099, 1, 1, 9, 0, 0),
            ModifiedOn = new DateTime(2099, 1, 1, 9, 0, 0),
            ConfirmedOn = new DateTime(2099, 1, 2, 9, 0, 0)
        };
        try
        {
            await _generic.Save(entity, true, CancellationToken.None);

            var fetched = new InfoServiceEntity();
            Assert.That(_infoService.GetRegistrationByGuid(fetched, SubscriberGuid), Is.True);
            var snapshot = new { fetched.Guid, fetched.Email, fetched.Gender, fetched.FirstName, fetched.LastName, fetched.ConfirmedOn };

            GoldenFile.AssertMatches(snapshot, "InfoServiceSubscriber");
        }
        finally
        {
            await DeleteInfoServiceIfPresentAsync();
        }
    }

    [Test]
    public async Task CalendarTournament_ByGuid_MatchesGolden()
    {
        await DeleteCalendarIfPresentAsync();
        var entity = new CalendarEntity
        {
            Guid = CalendarGuid,
            TournamentName = "Golden Fixture Cup",
            DateFrom = new DateTime(2099, 5, 1),
            DateTo = new DateTime(2099, 5, 2),
            ClosingDate = new DateTime(2099, 4, 20),
            CountryId = "AD",
            PostalCode = CalendarPostalCode,
            NumOfTeams = 8,
            NumPlayersMale = 6,
            NumPlayersFemale = 6,
            IsMinPlayersMale = false,
            IsMinPlayersFemale = false,
            Surface = _surfaceId,
            PlayingAbilityFrom = _strength,
            PlayingAbilityTo = _strength,
            EntryFee = 10m,
            Bond = 5m,
            CreatedOn = DateTime.Now,
            ModifiedOn = DateTime.Now,
            ApprovedOn = new DateTime(2099, 4, 1, 12, 0, 0),
            DeletedOn = null
        };
        try
        {
            await _calendar.Save(entity, true, CancellationToken.None);

            var fetched = new CalendarEntity();
            Assert.That(_calendar.GetTournamentByGuid(fetched, CalendarGuid, CancellationToken.None), Is.True);
            var snapshot = new
            {
                fetched.Guid,
                fetched.TournamentName,
                fetched.DateFrom,
                fetched.DateTo,
                fetched.ClosingDate,
                fetched.CountryId,
                fetched.PostalCode,
                fetched.NumOfTeams,
                fetched.NumPlayersMale,
                fetched.NumPlayersFemale,
                fetched.EntryFee,
                fetched.Bond,
                fetched.ApprovedOn
            };

            GoldenFile.AssertMatches(snapshot, "CalendarTournament");
        }
        finally
        {
            await DeleteCalendarIfPresentAsync();
        }
    }

    private async Task DeleteInfoServiceIfPresentAsync()
    {
        var existing = new InfoServiceEntity();
        if (_infoService.GetRegistrationByGuid(existing, SubscriberGuid))
        {
            await _generic.Delete(existing, CancellationToken.None);
        }
    }

    private async Task DeleteCalendarIfPresentAsync()
    {
        var existing = new CalendarEntity();
        if (_calendar.GetTournamentByGuid(existing, CalendarGuid, CancellationToken.None))
        {
            using (var da = _dbContext.GetNewAdapter())
            {
                await da.DeleteEntityAsync(existing, CancellationToken.None);
            }
        }
        await CalendarCachePurge.PurgeAsync(_factory.Services);
    }
}
