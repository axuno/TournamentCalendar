using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using TournamentCalendar.Data.Ef;
using TournamentCalendar.Domain.Models;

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
    private long _surfaceId;
    private long _strength;

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);

        using var db = NewDb();
        _surfaceId = db.Surfaces.Select(s => s.Id).First();
        _strength = db.PlayingAbilities.OrderBy(p => p.Strength).Select(p => p.Strength).First();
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
        using var db = NewDb();
        var countries = await new EfCountriesRepository(db).GetCountriesList(["AD", "AE", "AF"], CancellationToken.None);

        var snapshot = countries
            .OrderBy(c => c.Id)
            .Select(c => new { c.Id, c.Name, c.Iso3 })
            .ToList();

        GoldenFile.AssertMatches(snapshot, "CountriesList");
    }

    [Test]
    public async Task SentNewsletters_LastFour_MatchesGolden()
    {
        using var db = NewDb();
        var repository = new EfSentNewsletterRepository(db);
        try
        {
            for (var day = 1; day <= 4; day++)
            {
                await repository.Add(new SentNewsletter
                {
                    StartedOn = new DateTime(2099, 1, day, 10, 0, 0),
                    CompletedOn = new DateTime(2099, 1, day, 10, 30, 0),
                    NumOfTournaments = day,
                    NumOfRecipients = day * 10
                }, CancellationToken.None);
            }

            var newsletters = await repository.GetLastNewsletters(CancellationToken.None);
            var snapshot = newsletters
                .Select(n => new { n.StartedOn, n.CompletedOn, n.NumOfTournaments, n.NumOfRecipients })
                .ToList();

            GoldenFile.AssertMatches(snapshot, "SentNewsletters");
        }
        finally
        {
            await DeleteNewslettersFromTestYearAsync();
        }
    }

    [Test]
    public async Task InfoServiceSubscriber_ByGuid_MatchesGolden()
    {
        await DeleteInfoServiceIfPresentAsync();
        using var db = NewDb();
        var repository = new EfInfoServiceRepository(db);
        try
        {
            await repository.Save(new InfoServiceRegistration
            {
                Guid = SubscriberGuid,
                Email = SubscriberEmail,
                Gender = "F",
                FirstName = "Golden",
                LastName = "Fixture",
                SubscribedOn = new DateTime(2099, 1, 1, 9, 0, 0),
                ModifiedOn = new DateTime(2099, 1, 1, 9, 0, 0),
                ConfirmedOn = new DateTime(2099, 1, 2, 9, 0, 0)
            }, CancellationToken.None);

            var fetched = repository.GetRegistrationByGuid(SubscriberGuid) ?? throw new InvalidOperationException("Saved registration was not found");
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
        using var db = NewDb();
        var repository = new EfCalendarRepository(db);
        try
        {
            await repository.Save(new Tournament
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
            }, CancellationToken.None);

            var fetched = repository.GetTournamentByGuid(CalendarGuid) ?? throw new InvalidOperationException("Saved tournament was not found");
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

    private AppDbContext NewDb() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlServer(_factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("TournamentsMsSql"))
        .Options);

    private async Task DeleteNewslettersFromTestYearAsync()
    {
        using var db = NewDb();
        await db.SentNewsletters.Where(n => n.StartedOn.Year == 2099).ExecuteDeleteAsync();
    }

    private async Task DeleteInfoServiceIfPresentAsync()
    {
        using var db = NewDb();
        await db.InfoServiceEntries.Where(e => e.Guid == SubscriberGuid).ExecuteDeleteAsync();
    }

    private async Task DeleteCalendarIfPresentAsync()
    {
        using var db = NewDb();
        await db.CalendarEntries.Where(c => c.Guid == CalendarGuid).ExecuteDeleteAsync();
        await CalendarCachePurge.PurgeAsync(_factory.Services);
    }
}
