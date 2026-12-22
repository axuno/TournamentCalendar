using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalendar.Data;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;
using TournamentCalendarDAL.Linq;

namespace TournamentCalendar.Tests;

/// <summary>
/// Records the current LLBLGen behavior of <see cref="CalendarRepository"/>.
/// Test rows have GUIDs prefixed "ct-", postal codes prefixed "ct", and dates in 2099 (active) or 2000/2098 (inactive).
/// Each test row is deleted in <see cref="TearDown"/>, and the calendar result cache is purged afterwards.
/// </summary>
[TestFixture]
public class CalendarRepositoryCharacterizationTests
{
    private static readonly DateTime ActiveFrom = new(2099, 2, 1, 10, 0, 0);

    private TournamentAppFactory _factory = null!;
    private IDbContext _dbContext = null!;
    private CalendarRepository _repository = null!;
    private long _surfaceId;
    private long _strength;
    private readonly List<CalendarEntity> _inserted = new();

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        _dbContext = _factory.Services.GetRequiredService<IDbContext>();
        _repository = new CalendarRepository(_dbContext);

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
        using (var da = _dbContext.GetNewAdapter())
        {
            foreach (var entity in _inserted)
            {
                await da.DeleteEntityAsync(entity, CancellationToken.None);
            }
        }
        _inserted.Clear();
        CacheController.PurgeResultsets(CalendarRepository.CacheTag, _dbContext.ConnectionString);
    }

    private CalendarEntity NewEntry(DateTime dateFrom, bool approved, bool deleted, string? postalCode = null, DateTime? modifiedOn = null)
    {
        var now = DateTime.Now;
        return new CalendarEntity
        {
            Guid = "ct-" + Guid.NewGuid().ToString("N"),
            TournamentName = "Characterization",
            DateFrom = dateFrom,
            DateTo = dateFrom.AddDays(1),
            ClosingDate = dateFrom.AddDays(-7),
            CountryId = "AD",
            PostalCode = postalCode ?? $"ct{Guid.NewGuid():N}"[..10],
            NumOfTeams = 8,
            NumPlayersMale = 6,
            NumPlayersFemale = 6,
            IsMinPlayersMale = false,
            IsMinPlayersFemale = false,
            Surface = _surfaceId,
            PlayingAbilityFrom = _strength,
            PlayingAbilityTo = _strength,
            EntryFee = 0m,
            Bond = 0m,
            CreatedOn = now,
            ModifiedOn = modifiedOn ?? now,
            ApprovedOn = approved ? now : null,
            DeletedOn = deleted ? now : null
        };
    }

    private async Task<CalendarEntity> SaveAsync(CalendarEntity entity)
    {
        _inserted.Add(entity);
        var saved = await _repository.Save(entity, true, CancellationToken.None);
        Assert.That(saved, Is.True, "Test setup: Save of Calendar entry failed");
        return entity;
    }

    /// <summary>
    /// Inserts through the adapter directly, which skips <see cref="CalendarRepository.Save"/> and its cache purge.
    /// </summary>
    private async Task<CalendarEntity> InsertWithoutCachePurgeAsync(CalendarEntity entity)
    {
        _inserted.Add(entity);
        using var da = _dbContext.GetNewAdapter();
        var saved = await da.SaveEntityAsync(entity, true, CancellationToken.None);
        Assert.That(saved, Is.True, "Test setup: direct insert of Calendar entry failed");
        return entity;
    }

    private async Task<EntityCollection<CalendarEntity>> GetAllActiveAsync()
    {
        var tournaments = new EntityCollection<CalendarEntity>();
        await _repository.GetAllActiveTournaments(tournaments, CancellationToken.None);
        return tournaments;
    }

    [Test]
    public async Task GetTournamentByGuid_ExistingGuid_FillsEntityAndReturnsTrue()
    {
        var saved = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var entity = new CalendarEntity();

        var found = _repository.GetTournamentByGuid(entity, saved.Guid, CancellationToken.None);

        Assert.That(found, Is.True);
        Assert.That(entity.Id, Is.EqualTo(saved.Id));
    }

    [Test]
    public void GetTournamentByGuid_UnknownGuid_ReturnsFalse()
    {
        var entity = new CalendarEntity();

        var found = _repository.GetTournamentByGuid(entity, "ct-" + Guid.NewGuid().ToString("N"), CancellationToken.None);

        Assert.That(found, Is.False);
    }

    [Test]
    public async Task GetIdForGuid_ExistingGuid_ReturnsId()
    {
        var saved = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));

        var id = await _repository.GetIdForGuid(saved.Guid, CancellationToken.None);

        Assert.That(id, Is.EqualTo(saved.Id));
    }

    /// <summary>
    /// Records the zero-Id contract ("If Guid does not exist, Id will be zero"). FirstOrDefault() returns 0 for a long.
    /// </summary>
    [Test]
    public async Task GetIdForGuid_UnknownGuid_ReturnsZero()
    {
        var id = await _repository.GetIdForGuid("ct-" + Guid.NewGuid().ToString("N"), CancellationToken.None);

        Assert.That(id, Is.Zero);
    }

    [Test]
    public async Task GetAllActiveTournaments_IncludesOnlyApprovedFutureNotDeletedRows()
    {
        var active = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var unapproved = await SaveAsync(NewEntry(ActiveFrom, approved: false, deleted: false));
        var deleted = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: true));
        var past = await SaveAsync(NewEntry(new DateTime(2000, 1, 1), approved: true, deleted: false));

        var ids = (await GetAllActiveAsync()).Select(t => t.Id).ToList();

        Assert.That(ids, Does.Contain(active.Id));
        Assert.That(ids, Does.Not.Contain(unapproved.Id));
        Assert.That(ids, Does.Not.Contain(deleted.Id));
        Assert.That(ids, Does.Not.Contain(past.Id));
    }

    [Test]
    public async Task GetAllActiveTournaments_OrdersByDateFromAscending()
    {
        var later = await SaveAsync(NewEntry(new DateTime(2099, 6, 1), approved: true, deleted: false));
        var earlier = await SaveAsync(NewEntry(new DateTime(2099, 5, 1), approved: true, deleted: false));

        var ours = (await GetAllActiveAsync()).Select(t => t.Id).Where(id => id == later.Id || id == earlier.Id).ToList();

        Assert.That(ours, Is.EqualTo(new[] { earlier.Id, later.Id }));
    }

    [Test]
    public async Task GetAllActiveTournaments_ReplacesExistingCollectionContent()
    {
        var tournaments = new EntityCollection<CalendarEntity> { new CalendarEntity { TournamentName = "stale" } };

        await _repository.GetAllActiveTournaments(tournaments, CancellationToken.None);

        Assert.That(tournaments.Select(t => t.TournamentName), Does.Not.Contain("stale"));
    }

    [Test]
    public async Task GetActiveOrDeletedTournaments_IncludesApprovedDeletedFromDate_ExcludesUnapprovedAndEarlier()
    {
        var fromDate = new DateTime(2099, 1, 1);
        var approvedDeleted = await SaveAsync(NewEntry(new DateTime(2099, 2, 1), approved: true, deleted: true));
        var unapproved = await SaveAsync(NewEntry(new DateTime(2099, 2, 1), approved: false, deleted: false));
        var earlier = await SaveAsync(NewEntry(new DateTime(2098, 12, 31), approved: true, deleted: false));

        var ids = (await _repository.GetActiveOrDeletedTournaments(fromDate, CancellationToken.None)).Select(t => t.Id).ToList();

        Assert.That(ids, Does.Contain(approvedDeleted.Id));
        Assert.That(ids, Does.Not.Contain(unapproved.Id));
        Assert.That(ids, Does.Not.Contain(earlier.Id));
    }

    [Test]
    public async Task GetActiveTournaments_SinceDate_FiltersOnModifiedOn()
    {
        var modifiedOn = new DateTime(2099, 5, 5, 12, 0, 0);
        var saved = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false, modifiedOn: modifiedOn));

        var atBoundary = await _repository.GetActiveTournaments(modifiedOn.Date, CancellationToken.None);
        var afterModification = await _repository.GetActiveTournaments(modifiedOn.Date.AddDays(1), CancellationToken.None);

        Assert.That(atBoundary.Select(t => t.Id), Does.Contain(saved.Id));
        Assert.That(afterModification.Select(t => t.Id), Does.Not.Contain(saved.Id));
    }

    [Test]
    public async Task GetActiveTournaments_ByGuid_ReturnsOnlyMatchingRow()
    {
        var saved = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var other = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var tournaments = new EntityCollection<CalendarEntity>();

        await _repository.GetActiveTournaments(tournaments, saved.Guid, CancellationToken.None);

        Assert.That(tournaments.Select(t => t.Id).ToList(), Is.EqualTo(new[] { saved.Id }));
        Assert.That(tournaments.Select(t => t.Id), Does.Not.Contain(other.Id));
    }

    [Test]
    public async Task GetActiveTournaments_ById_ReturnsOnlyMatchingRow()
    {
        var saved = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var other = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var tournaments = new EntityCollection<CalendarEntity>();

        await _repository.GetActiveTournaments(tournaments, saved.Id, CancellationToken.None);

        Assert.That(tournaments.Select(t => t.Id).ToList(), Is.EqualTo(new[] { saved.Id }));
        Assert.That(tournaments.Select(t => t.Id), Does.Not.Contain(other.Id));
    }

    /// <summary>
    /// The active list is cached for 60 minutes under the "Calendar" tag. Save purges that tag,
    /// so a row saved through the repository shows up on the very next call.
    /// </summary>
    [Test]
    public async Task Save_MakesNewActiveRowVisibleOnNextCall()
    {
        _ = await GetAllActiveAsync();
        var saved = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));

        var ids = (await GetAllActiveAsync()).Select(t => t.Id).ToList();

        Assert.That(ids, Does.Contain(saved.Id));
    }

    /// <summary>
    /// Records the cache window. A row written around the repository (no purge) stays invisible to
    /// <see cref="CalendarRepository.GetAllActiveTournaments"/> until the "Calendar" tag is purged.
    /// </summary>
    [Test]
    public async Task DirectDatabaseInsert_IsNotVisibleUntilCachePurged()
    {
        _ = await GetAllActiveAsync();
        var direct = await InsertWithoutCachePurgeAsync(NewEntry(ActiveFrom, approved: true, deleted: false));

        var staleIds = (await GetAllActiveAsync()).Select(t => t.Id).ToList();
        CacheController.PurgeResultsets(CalendarRepository.CacheTag, _dbContext.ConnectionString);
        var freshIds = (await GetAllActiveAsync()).Select(t => t.Id).ToList();

        Assert.That(staleIds, Does.Not.Contain(direct.Id));
        Assert.That(freshIds, Does.Contain(direct.Id));
    }

    [Test]
    public async Task GetPossibleDuplicate_NewEntry_MatchingApprovedRow_ReturnsIt()
    {
        var existing = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var candidate = NewEntry(ActiveFrom, approved: false, deleted: false, postalCode: existing.PostalCode);

        var duplicate = await _repository.GetPossibleDuplicate(candidate, CancellationToken.None);

        Assert.That(duplicate?.Id, Is.EqualTo(existing.Id));
    }

    [Test]
    public async Task GetPossibleDuplicate_NewEntry_SameDateDifferentTime_Matches()
    {
        var existing = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var candidate = NewEntry(ActiveFrom.AddHours(9), approved: false, deleted: false, postalCode: existing.PostalCode);

        var duplicate = await _repository.GetPossibleDuplicate(candidate, CancellationToken.None);

        Assert.That(duplicate?.Id, Is.EqualTo(existing.Id));
    }

    [Test]
    public async Task GetPossibleDuplicate_NewEntry_OnlyUnapprovedMatch_ReturnsNull()
    {
        var unapproved = await SaveAsync(NewEntry(ActiveFrom, approved: false, deleted: false));
        var candidate = NewEntry(ActiveFrom, approved: false, deleted: false, postalCode: unapproved.PostalCode);

        var duplicate = await _repository.GetPossibleDuplicate(candidate, CancellationToken.None);

        Assert.That(duplicate, Is.Null);
    }

    [Test]
    public async Task GetPossibleDuplicate_NewEntry_OnlyDeletedMatch_ReturnsNull()
    {
        var deleted = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: true));
        var candidate = NewEntry(ActiveFrom, approved: false, deleted: false, postalCode: deleted.PostalCode);

        var duplicate = await _repository.GetPossibleDuplicate(candidate, CancellationToken.None);

        Assert.That(duplicate, Is.Null);
    }

    [Test]
    public async Task GetPossibleDuplicate_NewEntry_DifferentPostalCode_ReturnsNull()
    {
        var existing = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var candidate = NewEntry(ActiveFrom, approved: false, deleted: false, postalCode: "zz" + existing.PostalCode[2..]);

        var duplicate = await _repository.GetPossibleDuplicate(candidate, CancellationToken.None);

        Assert.That(duplicate, Is.Null);
    }

    /// <summary>
    /// For a saved entry the duplicate check excludes its own Guid but does not filter on DeletedOn,
    /// so an approved, deleted twin is returned. New entries filter deleted rows out. Parity must keep both branches.
    /// </summary>
    [Test]
    public async Task GetPossibleDuplicate_ExistingEntry_ReturnsDeletedTwinButNotItself()
    {
        var existing = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));
        var deletedTwin = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: true, postalCode: existing.PostalCode));

        var duplicate = await _repository.GetPossibleDuplicate(existing, CancellationToken.None);

        Assert.That(duplicate?.Id, Is.EqualTo(deletedTwin.Id));
    }

    [Test]
    public async Task GetPossibleDuplicate_ExistingEntry_WithoutTwin_ReturnsNull()
    {
        var existing = await SaveAsync(NewEntry(ActiveFrom, approved: true, deleted: false));

        var duplicate = await _repository.GetPossibleDuplicate(existing, CancellationToken.None);

        Assert.That(duplicate, Is.Null);
    }

    [Test]
    public async Task GetTournamentRelationshipEntities_FillsSurfacesAndPlayingAbilities()
    {
        var surfaces = new EntityCollection<SurfaceEntity>();
        var abilities = new EntityCollection<PlayingAbilityEntity>();

        await _repository.GetTournamentRelationshipEntities(surfaces, abilities, CancellationToken.None);

        using var da = _dbContext.GetNewAdapter();
        var metaData = new LinqMetaData(da);
        Assert.That(surfaces.Count, Is.EqualTo(metaData.Surface.Count()));
        Assert.That(abilities.Count, Is.EqualTo(metaData.PlayingAbility.Count()));
    }
}
