using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using TournamentCalender.Data;
using TournamentCalendar.Data;
using TournamentCalendarDAL.EntityClasses;

namespace TournamentCalendar.Tests;

/// <summary>
/// Records the current LLBLGen behavior of <see cref="SentNewsletterRepository"/>.
/// Rows are inserted with dates in 2099 so they are always the newest rows in the table.
/// Every inserted row is deleted again in <see cref="TearDown"/>.
/// </summary>
[TestFixture]
public class SentNewsletterRepositoryCharacterizationTests
{
    private static readonly DateTime MarkerBase = new(2099, 1, 1, 10, 0, 0);

    private TournamentAppFactory _factory = null!;
    private IDbContext _dbContext = null!;
    private SentNewsletterRepository _repository = null!;
    private readonly List<SentNewsletterEntity> _inserted = new();

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        _dbContext = _factory.Services.GetRequiredService<IDbContext>();
        _repository = new SentNewsletterRepository(_dbContext);
    }

    [OneTimeTearDown]
    public void GlobalTeardown()
    {
        _factory.Dispose();
    }

    [TearDown]
    public async Task TearDown()
    {
        foreach (var entity in _inserted)
        {
            await _repository.Delete(entity, CancellationToken.None);
        }
        _inserted.Clear();
    }

    private async Task<SentNewsletterEntity> InsertAsync(int dayOffset, int tournaments = 1, int recipients = 2, DateTime? completedOn = null)
    {
        var startedOn = MarkerBase.AddDays(dayOffset);
        var entity = new SentNewsletterEntity
        {
            StartedOn = startedOn,
            CompletedOn = completedOn,
            NumOfTournaments = tournaments,
            NumOfRecipients = recipients
        };
        var saved = await _repository.Save(entity, false, CancellationToken.None);
        Assert.That(saved, Is.True, "Test setup: insert of SentNewsletter failed");
        _inserted.Add(entity);
        return entity;
    }

    [Test]
    public async Task GetLastSendDate_ReturnsLatestStartedOn()
    {
        await InsertAsync(0);
        await InsertAsync(2);
        await InsertAsync(1);

        var lastSendDate = await _repository.GetLastSendDate();

        Assert.That(lastSendDate, Is.EqualTo(MarkerBase.AddDays(2)));
    }

    /// <summary>
    /// Despite the nullable return type, LLBLGen returns <see cref="DateTime.MinValue"/> for an empty table.
    /// Parity implementations must reproduce this, not return null.
    /// </summary>
    [Test]
    public async Task GetLastSendDate_WithNoRows_ReturnsMinValueNotNull()
    {
        var existing = await _repository.GetLastNewsletters(CancellationToken.None);
        Assume.That(existing, Is.Empty, "Requires an empty SentNewsletters table");

        var lastSendDate = await _repository.GetLastSendDate();

        Assert.That(lastSendDate, Is.EqualTo(DateTime.MinValue));
    }

    [Test]
    public async Task GetLastNewsletters_ReturnsAtMostFourNewestFirst()
    {
        for (var day = 0; day < 6; day++)
        {
            await InsertAsync(day);
        }

        var newsletters = await _repository.GetLastNewsletters(CancellationToken.None);

        Assert.That(newsletters, Has.Count.EqualTo(4));
        Assert.That(newsletters.Select(n => n.StartedOn), Is.Ordered.Descending);
        Assert.That(newsletters.Select(n => n.StartedOn), Is.EquivalentTo(
            new[] { 5, 4, 3, 2 }.Select(d => MarkerBase.AddDays(d))));
    }

    [Test]
    public async Task GetLastNewsletters_ReturnsAllColumnValues()
    {
        var completed = MarkerBase.AddHours(1);
        var inserted = await InsertAsync(10, tournaments: 7, recipients: 42, completedOn: completed);

        var newsletters = await _repository.GetLastNewsletters(CancellationToken.None);

        var actual = newsletters.Single(n => n.Id == inserted.Id);
        Assert.That(actual.StartedOn, Is.EqualTo(MarkerBase.AddDays(10)));
        Assert.That(actual.CompletedOn, Is.EqualTo(completed));
        Assert.That(actual.NumOfTournaments, Is.EqualTo(7));
        Assert.That(actual.NumOfRecipients, Is.EqualTo(42));
    }

    [Test]
    public async Task GetLastNewsletters_WithNullCompletedOn_ReturnsNull()
    {
        var inserted = await InsertAsync(20, completedOn: null);

        var newsletters = await _repository.GetLastNewsletters(CancellationToken.None);

        Assert.That(newsletters.Single(n => n.Id == inserted.Id).CompletedOn, Is.Null);
    }

    [Test]
    public void GetLastNewsletters_WithCancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.That(
            async () => await _repository.GetLastNewsletters(cts.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }
}
