using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalendar.Data;
using TournamentCalendar.Data.LlbGen;
using TournamentCalendar.Domain.Models;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

namespace TournamentCalendar.Tests;

/// <summary>
/// Tests the calendar cache at the decorator level, as resolved from the application's DI container.
/// Test rows have GUIDs prefixed "ct-" and dates in 2099. Each row is deleted in <see cref="TearDown"/>.
/// </summary>
[TestFixture]
public class CachingRepositoryTests
{
    private TournamentAppFactory _factory = null!;
    private IServiceScope _scope = null!;
    private IAppDb _appDb = null!;
    private readonly List<string> _insertedGuids = new();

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
        using (var da = _appDb.DbContext.GetNewAdapter())
        {
            foreach (var guid in _insertedGuids)
            {
                da.DeleteEntitiesDirectly(typeof(CalendarEntity), new RelationPredicateBucket(CalendarFields.Guid == guid));
            }
        }
        _insertedGuids.Clear();
        await CalendarCachePurge.PurgeAsync(_factory.Services);
    }

    private static Tournament NewActiveTournament() => new()
    {
        Guid = "ct-" + Guid.NewGuid().ToString("N"),
        TournamentName = "Cache-Test",
        DateFrom = new DateTime(2099, 3, 1, 10, 0, 0),
        DateTo = new DateTime(2099, 3, 2, 18, 0, 0),
        ClosingDate = new DateTime(2099, 2, 1, 0, 0, 0),
        CountryId = "AT",
        PostalCode = "ct" + Guid.NewGuid().ToString("N")[..8],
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
        var raw = new LlbGenCalendarRepository(_appDb.DbContext);
        var tournament = NewActiveTournament();
        _insertedGuids.Add(tournament.Guid);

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
}
