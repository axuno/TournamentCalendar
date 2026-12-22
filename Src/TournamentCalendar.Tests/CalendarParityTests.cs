using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using SD.LLBLGen.Pro.DQE.SqlServer;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalendar.Data.Ef;
using TournamentCalendar.Data.Ef.Entities;
using TournamentCalendar.Data.LlbGen;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Tests;

/// <summary>
/// Verifies that <see cref="EfCalendarRepository"/> and <see cref="LlbGenCalendarRepository"/> read and write the same data.
/// Writes are committed to the real catalog with a "pt-" GUID prefix. <see cref="TearDown"/> deletes those rows.
/// The repositories are built directly, so the web host and its connection string are not used.
/// </summary>
[TestFixture]
public class CalendarParityTests
{
    private const string CatalogName = "TournamentCalendar";
    private const string Prefix = "pt-";

    private static readonly DateTime Modified = new(2024, 6, 1, 12, 0, 0);
    private static readonly DateTime ActiveFrom = new(2099, 2, 1, 10, 0, 0);
    private static readonly DateTime PastFrom = new(2000, 2, 1, 10, 0, 0);

    private AppDbContext _dbContext = null!;
    private ICalendarRepository _llbGen = null!;
    private ICalendarRepository _ef = null!;
    private long _surfaceId;
    private long _playingAbility;

    [OneTimeSetUp]
    public async Task GlobalSetup()
    {
        // Same DQE registration as WebAppStartup.ConfigureLlblgenPro, which this fixture does not run.
        RuntimeConfiguration.ConfigureDQE<SQLServerDQEConfiguration>(static c => c
            .SetTraceLevel(TraceLevel.Off)
            .AddDbProviderFactory(typeof(SqlClientFactory)));

        await using var dbContext = CreateDbContext();
        _surfaceId = await dbContext.Surfaces.Select(s => s.Id).FirstAsync();
        _playingAbility = await dbContext.PlayingAbilities.OrderBy(p => p.Strength).Select(p => p.Strength).FirstAsync();
    }

    [SetUp]
    public void SetUp()
    {
        _dbContext = CreateDbContext();
        _llbGen = new LlbGenCalendarRepository(CreateLlbGenContext());
        _ef = new EfCalendarRepository(_dbContext);
    }

    [TearDown]
    public async Task TearDown()
    {
        await _dbContext.DisposeAsync();
        // Runs after failures too, so committed test rows do not stay in the real catalog.
        await TestRowPurge.DeleteRowsWithPrefixAsync(Prefix);
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(TestRowPurge.LocalDbConnectionString).Options;
        return new AppDbContext(options);
    }

    private static TournamentCalendar.Data.DbContext CreateLlbGenContext()
    {
        return new TournamentCalendar.Data.DbContext
        {
            ConnectionString = TestRowPurge.LocalDbConnectionString,
            Catalog = CatalogName,
            Schema = "dbo",
            CommandTimeOut = 15
        };
    }

    [Test]
    public async Task GetActiveTournaments_MatchesLlbGen()
    {
        var active = await SeedAsync(NewEntry(ActiveFrom));
        var inactive = await SeedAsync(NewEntry(PastFrom));
        var unapproved = await SeedAsync(NewEntry(ActiveFrom, approved: false));
        var deleted = await SeedAsync(NewEntry(ActiveFrom, deleted: true));

        var ef = await _ef.GetActiveTournaments(CancellationToken.None);
        var llbGen = await _llbGen.GetActiveTournaments(CancellationToken.None);

        AssertSameTournaments(ef, llbGen);
        Assert.That(ef.Select(t => t.Id), Does.Contain(active.Id).And.Not.Contain(inactive.Id).And.Not.Contain(unapproved.Id).And.Not.Contain(deleted.Id));
        Assert.That(ef.Select(t => t.DateFrom), Is.Ordered.Ascending);
    }

    [Test]
    public async Task GetActiveTournaments_WithModifiedSince_MatchesLlbGen()
    {
        var older = await SeedAsync(NewEntry(ActiveFrom, modifiedOn: new DateTime(2024, 1, 1, 12, 0, 0)));
        var newer = await SeedAsync(NewEntry(ActiveFrom, modifiedOn: new DateTime(2024, 9, 1, 12, 0, 0)));
        var since = new DateTime(2024, 6, 1, 12, 0, 0);

        var ef = await _ef.GetActiveTournaments(since, CancellationToken.None);
        var llbGen = await _llbGen.GetActiveTournaments(since, CancellationToken.None);

        AssertSameTournaments(ef, llbGen);
        Assert.That(ef.Select(t => t.Id), Does.Contain(newer.Id).And.Not.Contain(older.Id));
    }

    [Test]
    public async Task GetActiveTournament_ActiveId_MatchesLlbGen()
    {
        var active = await SeedAsync(NewEntry(ActiveFrom));

        var ef = await _ef.GetActiveTournament(active.Id, CancellationToken.None);
        var llbGen = await _llbGen.GetActiveTournament(active.Id, CancellationToken.None);

        Assert.That(ef, Is.Not.Null);
        AssertSameTournament(llbGen, ef);
    }

    [Test]
    public async Task GetActiveTournament_InactiveIds_ReturnNullInBoth()
    {
        var inactive = await SeedAsync(NewEntry(PastFrom));
        var unapproved = await SeedAsync(NewEntry(ActiveFrom, approved: false));
        var deleted = await SeedAsync(NewEntry(ActiveFrom, deleted: true));

        foreach (var id in new[] { inactive.Id, unapproved.Id, deleted.Id })
        {
            Assert.That(await _ef.GetActiveTournament(id, CancellationToken.None), Is.Null);
            Assert.That(await _llbGen.GetActiveTournament(id, CancellationToken.None), Is.Null);
        }
    }

    [Test]
    public async Task GetTournamentByGuid_InactiveAndUnknownGuid_MatchesLlbGen()
    {
        var inactive = await SeedAsync(NewEntry(PastFrom));

        AssertSameTournament(_llbGen.GetTournamentByGuid(inactive.Guid!), _ef.GetTournamentByGuid(inactive.Guid!));
        Assert.That(_ef.GetTournamentByGuid(inactive.Guid!), Is.Not.Null);

        var unknown = NewTestGuid();
        Assert.That(_ef.GetTournamentByGuid(unknown), Is.Null);
        Assert.That(_llbGen.GetTournamentByGuid(unknown), Is.Null);
    }

    [Test]
    public async Task GetActiveOrDeletedTournaments_MatchesLlbGen()
    {
        var deleted = await SeedAsync(NewEntry(ActiveFrom, deleted: true));
        var unapproved = await SeedAsync(NewEntry(ActiveFrom, approved: false));
        var past = await SeedAsync(NewEntry(PastFrom, deleted: true));
        var from = ActiveFrom.Date;

        var ef = await _ef.GetActiveOrDeletedTournaments(from, CancellationToken.None);
        var llbGen = await _llbGen.GetActiveOrDeletedTournaments(from, CancellationToken.None);

        AssertSameTournaments(ef, llbGen);
        Assert.That(ef.Select(t => t.Id), Does.Contain(deleted.Id).And.Not.Contain(unapproved.Id).And.Not.Contain(past.Id));
    }

    [Test]
    public async Task GetPossibleDuplicate_NewTournamentWithSameValues_MatchesLlbGen()
    {
        var existing = await SeedAsync(NewEntry(ActiveFrom));
        var probe = ToProbe(existing, id: 0, guid: NewTestGuid());

        var ef = await _ef.GetPossibleDuplicate(probe, CancellationToken.None);
        var llbGen = await _llbGen.GetPossibleDuplicate(probe, CancellationToken.None);

        AssertSameTournament(llbGen, ef);
        Assert.That(ef?.Id, Is.EqualTo(existing.Id));
    }

    [Test]
    public async Task GetPossibleDuplicate_SameTournamentOnUpdate_ReturnsNullInBoth()
    {
        var existing = await SeedAsync(NewEntry(ActiveFrom));
        var probe = ToProbe(existing, existing.Id, existing.Guid!);

        Assert.That(await _ef.GetPossibleDuplicate(probe, CancellationToken.None), Is.Null);
        Assert.That(await _llbGen.GetPossibleDuplicate(probe, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task GetPossibleDuplicate_OtherTournamentOnUpdate_ReturnsOtherInBoth()
    {
        var existing = await SeedAsync(NewEntry(ActiveFrom));
        var other = await SeedAsync(NewEntry(ActiveFrom, postalCode: existing.PostalCode));
        var probe = ToProbe(existing, existing.Id, existing.Guid!);

        var ef = await _ef.GetPossibleDuplicate(probe, CancellationToken.None);
        var llbGen = await _llbGen.GetPossibleDuplicate(probe, CancellationToken.None);

        AssertSameTournament(llbGen, ef);
        Assert.That(ef?.Id, Is.EqualTo(other.Id));
    }

    [Test]
    public async Task GetPossibleDuplicate_DeletedOrUnapprovedTournament_ReturnsNullInBoth()
    {
        var deleted = await SeedAsync(NewEntry(ActiveFrom, deleted: true));
        await SeedAsync(NewEntry(ActiveFrom, approved: false, postalCode: deleted.PostalCode));
        var probe = ToProbe(deleted, id: 0, guid: NewTestGuid());

        Assert.That(await _ef.GetPossibleDuplicate(probe, CancellationToken.None), Is.Null);
        Assert.That(await _llbGen.GetPossibleDuplicate(probe, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task GetPossibleDuplicate_NullGuidDuplicateOnUpdate_ReturnsDuplicateInBoth()
    {
        // A row with a NULL Guid is still a duplicate for another tournament being updated
        var existing = NewEntry(ActiveFrom);
        existing.Guid = null;
        await SeedAsync(existing);
        var other = await SeedAsync(NewEntry(PastFrom));
        var probe = ToProbe(existing, other.Id, other.Guid!);

        var ef = await _ef.GetPossibleDuplicate(probe, CancellationToken.None);
        var llbGen = await _llbGen.GetPossibleDuplicate(probe, CancellationToken.None);

        AssertSameTournament(llbGen, ef);
        Assert.That(ef?.Id, Is.EqualTo(existing.Id));
    }

    [Test]
    public async Task GetPossibleDuplicate_NullGuidRowOnSelfUpdate_ReturnsNullInBoth()
    {
        // A row with a NULL Guid must not match itself when it is updated
        var existing = NewEntry(ActiveFrom);
        existing.Guid = null;
        await SeedAsync(existing);
        var probe = ToProbe(existing, existing.Id, guid: string.Empty);

        Assert.That(await _ef.GetPossibleDuplicate(probe, CancellationToken.None), Is.Null);
        Assert.That(await _llbGen.GetPossibleDuplicate(probe, CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task GetSurfaces_MatchesLlbGen()
    {
        var ef = await _ef.GetSurfaces(CancellationToken.None);
        var llbGen = await _llbGen.GetSurfaces(CancellationToken.None);

        Assert.That(ef, Is.Not.Empty);
        Assert.That(ef.Select(s => (s.Id, s.Description)), Is.EquivalentTo(llbGen.Select(s => (s.Id, s.Description))));
    }

    [Test]
    public async Task GetPlayingAbilities_MatchesLlbGen()
    {
        var ef = await _ef.GetPlayingAbilities(CancellationToken.None);
        var llbGen = await _llbGen.GetPlayingAbilities(CancellationToken.None);

        Assert.That(ef, Is.Not.Empty);
        Assert.That(ef.Select(p => (p.Strength, p.Description)), Is.EquivalentTo(llbGen.Select(p => (p.Strength, p.Description))));
    }

    [Test]
    public async Task EfSave_Insert_IsReadBackByLlbGen()
    {
        var tournament = NewTournament(ActiveFrom);

        var saved = await _ef.Save(tournament, CancellationToken.None);

        Assert.That(saved, Is.True);
        Assert.That(tournament.Id, Is.Not.Zero);
        AssertSameTournament(tournament, _llbGen.GetTournamentByGuid(tournament.Guid));
    }

    [Test]
    public async Task LlbGenSave_Insert_IsReadBackByEf()
    {
        var tournament = NewTournament(ActiveFrom);

        var saved = await _llbGen.Save(tournament, CancellationToken.None);

        Assert.That(saved, Is.True);
        Assert.That(tournament.Id, Is.Not.Zero);
        AssertSameTournament(tournament, _ef.GetTournamentByGuid(tournament.Guid));
    }

    [Test]
    public async Task EfSave_Update_IsReadBackByLlbGen()
    {
        var tournament = NewTournament(ActiveFrom);
        await _ef.Save(tournament, CancellationToken.None);
        ChangeValues(tournament);

        var saved = await _ef.Save(tournament, CancellationToken.None);

        Assert.That(saved, Is.True);
        AssertSameTournament(tournament, _llbGen.GetTournamentByGuid(tournament.Guid));
    }

    [Test]
    public async Task LlbGenSave_Update_IsReadBackByEf()
    {
        var tournament = NewTournament(ActiveFrom);
        await _llbGen.Save(tournament, CancellationToken.None);
        ChangeValues(tournament);

        var saved = await _llbGen.Save(tournament, CancellationToken.None);

        Assert.That(saved, Is.True);
        AssertSameTournament(tournament, _ef.GetTournamentByGuid(tournament.Guid));
    }

    [Test]
    public async Task Save_UnknownId_ReturnsFalseInBoth()
    {
        var tournament = NewTournament(ActiveFrom);
        tournament.Id = 999_999_999;

        Assert.That(await _ef.Save(tournament, CancellationToken.None), Is.False);
        Assert.That(await _llbGen.Save(tournament, CancellationToken.None), Is.False);
    }

    [Test]
    public async Task EfSave_EmptyOptionalText_IsStoredAsNull()
    {
        var tournament = NewTournament(ActiveFrom);
        tournament.Venue = string.Empty;
        tournament.Info = string.Empty;
        tournament.Email = string.Empty;

        await _ef.Save(tournament, CancellationToken.None);

        var stored = await ReadStoredAsync(tournament.Id);
        Assert.That(stored.Venue, Is.Null);
        Assert.That(stored.Info, Is.Null);
        Assert.That(stored.Email, Is.Null);
    }

    [Test]
    public async Task LlbGenSave_EmptyOptionalText_IsStoredAsNull()
    {
        var tournament = NewTournament(ActiveFrom);
        tournament.Venue = string.Empty;
        tournament.Info = string.Empty;
        tournament.Email = string.Empty;

        await _llbGen.Save(tournament, CancellationToken.None);

        var stored = await ReadStoredAsync(tournament.Id);
        Assert.That(stored.Venue, Is.Null);
        Assert.That(stored.Info, Is.Null);
        Assert.That(stored.Email, Is.Null);
    }

    [Test]
    public async Task Save_UnchangedEmptyText_KeepsNullInBoth()
    {
        var entry = NewEntry(ActiveFrom);
        entry.Venue = null;
        await SeedAsync(entry);
        var tournament = await _llbGen.GetActiveTournament(entry.Id, CancellationToken.None);
        Assert.That(tournament, Is.Not.Null);
        Assert.That(tournament!.Venue, Is.Empty);

        await _ef.Save(tournament, CancellationToken.None);
        Assert.That((await ReadStoredAsync(entry.Id)).Venue, Is.Null);

        await _llbGen.Save(tournament, CancellationToken.None);
        Assert.That((await ReadStoredAsync(entry.Id)).Venue, Is.Null);
    }

    private async Task<CalendarEntry> SeedAsync(CalendarEntry entry)
    {
        _dbContext.CalendarEntries.Add(entry);
        await _dbContext.SaveChangesAsync();
        // Entities are read again by the repositories, so the seeded instances must not be tracked
        _dbContext.ChangeTracker.Clear();
        return entry;
    }

    private async Task<CalendarEntry> ReadStoredAsync(long id)
    {
        return await _dbContext.CalendarEntries.AsNoTracking().SingleAsync(c => c.Id == id);
    }

    private CalendarEntry NewEntry(DateTime dateFrom, bool approved = true, bool deleted = false, DateTime? modifiedOn = null, string? postalCode = null)
    {
        var modified = modifiedOn ?? Modified;
        return new CalendarEntry
        {
            Guid = NewTestGuid(),
            TournamentName = "Parity",
            DateFrom = dateFrom,
            DateTo = dateFrom.AddDays(1),
            ClosingDate = dateFrom.AddDays(-7),
            Venue = "Halle",
            CountryId = "AD",
            PostalCode = postalCode ?? NewPostalCode(),
            City = "Andorra",
            Street = "Strasse 1",
            Longitude = 1.5,
            Latitude = 42.5,
            NumOfTeams = 8,
            NumPlayersMale = 6,
            IsMinPlayersMale = true,
            NumPlayersFemale = 6,
            IsMinPlayersFemale = false,
            Surface = _surfaceId,
            PlayingAbilityFrom = _playingAbility,
            PlayingAbilityTo = _playingAbility,
            EntryFee = 10m,
            Bond = 5m,
            Info = "Info",
            Organizer = "Organizer",
            ContactAddress = "Contact",
            Email = "parity@example.com",
            Website = "https://example.com",
            PostedByName = "Name",
            PostedByEmail = "poster@example.com",
            PostedByPassword = "secret",
            AttachmentFile = "file.pdf",
            Special = "Special",
            CreatedByUser = "parity",
            CreatedOn = modified,
            ModifiedOn = modified,
            ApprovedOn = approved ? modified : null,
            DeletedOn = deleted ? modified : null
        };
    }

    private Tournament NewTournament(DateTime dateFrom) => new()
    {
        Guid = NewTestGuid(),
        TournamentName = "Parity",
        DateFrom = dateFrom,
        DateTo = dateFrom.AddDays(1),
        ClosingDate = dateFrom.AddDays(-7),
        Venue = "Halle",
        CountryId = "AD",
        PostalCode = NewPostalCode(),
        City = "Andorra",
        Street = "Strasse 1",
        Longitude = 1.5,
        Latitude = 42.5,
        NumOfTeams = 8,
        NumPlayersMale = 6,
        IsMinPlayersMale = true,
        NumPlayersFemale = 6,
        IsMinPlayersFemale = false,
        Surface = _surfaceId,
        PlayingAbilityFrom = _playingAbility,
        PlayingAbilityTo = _playingAbility,
        EntryFee = 10m,
        Bond = 5m,
        Info = "Info",
        Organizer = "Organizer",
        ContactAddress = "Contact",
        Email = "parity@example.com",
        Website = "https://example.com",
        PostedByName = "Name",
        PostedByEmail = "poster@example.com",
        PostedByPassword = "secret",
        AttachmentFile = "file.pdf",
        Special = "Special",
        CreatedByUser = "parity",
        CreatedOn = Modified,
        ModifiedOn = Modified,
        ApprovedOn = Modified
    };

    private static void ChangeValues(Tournament tournament)
    {
        tournament.Venue = "Sand";
        tournament.NumPlayersMale = 8;
        tournament.Info = string.Empty;
        tournament.ModifiedOn = Modified.AddDays(1);
    }

    /// <summary>A tournament with the values which the duplicate check compares.</summary>
    private static Tournament ToProbe(CalendarEntry entry, long id, string guid) => new()
    {
        Id = id,
        Guid = guid,
        DateFrom = entry.DateFrom,
        CountryId = entry.CountryId,
        PostalCode = entry.PostalCode ?? string.Empty,
        Surface = entry.Surface,
        NumPlayersMale = entry.NumPlayersMale,
        NumPlayersFemale = entry.NumPlayersFemale
    };

    private static string NewTestGuid() => Prefix + Guid.NewGuid().ToString("N");

    // Postal codes are limited to 10 characters
    private static string NewPostalCode() => Prefix + Guid.NewGuid().ToString("N")[..7];

    private static void AssertSameTournaments(IReadOnlyList<Tournament> expected, IReadOnlyList<Tournament> actual)
    {
        var expectedById = expected.OrderBy(t => t.Id).ToList();
        var actualById = actual.OrderBy(t => t.Id).ToList();

        Assert.That(actualById.Select(t => t.Id), Is.EqualTo(expectedById.Select(t => t.Id)));
        foreach (var (e, a) in expectedById.Zip(actualById))
        {
            Assert.That(a.HasSameValuesAs(e), Is.True, $"Tournament {e.Id} differs");
        }
    }

    private static void AssertSameTournament(Tournament? expected, Tournament? actual)
    {
        if (expected is null)
        {
            Assert.That(actual, Is.Null);
            return;
        }

        Assert.That(actual, Is.Not.Null);
        Assert.That(actual!.HasSameValuesAs(expected), Is.True, $"Tournament {expected.Id} differs");
    }
}
