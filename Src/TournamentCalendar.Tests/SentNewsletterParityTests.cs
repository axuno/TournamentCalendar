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
/// Verifies that <see cref="EfSentNewsletterRepository"/> reads and writes the same rows as <see cref="LlbGenSentNewsletterRepository"/>.
/// Rows are dated in 2099 so they are always the newest rows. Every row inserted by a test is deleted again in <see cref="TearDown"/>.
/// </summary>
[TestFixture]
public class SentNewsletterParityTests
{
    private static readonly DateTime MarkerBase = new(2099, 1, 1, 10, 0, 0);

    private TournamentAppFactory _factory = null!;
    private IServiceScope _scope = null!;
    private AppDbContext _dbContext = null!;
    private ISentNewsletterRepository _llbGen = null!;
    private ISentNewsletterRepository _ef = null!;
    private readonly List<long> _insertedIds = new();

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        _scope = _factory.Services.CreateScope();
        _dbContext = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _llbGen = new LlbGenSentNewsletterRepository(_factory.Services.GetRequiredService<IDbContext>());
        _ef = new EfSentNewsletterRepository(_dbContext);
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
        if (_insertedIds.Count > 0)
        {
            await _dbContext.SentNewsletters
                .Where(n => _insertedIds.Contains(n.Id))
                .ExecuteDeleteAsync();
        }
        _insertedIds.Clear();
        _dbContext.ChangeTracker.Clear();
    }

    [Test]
    public async Task GetLastNewsletters_ReturnsAtMostFourNewestFirst_MatchesLlbGen()
    {
        for (var day = 0; day < 6; day++)
        {
            await InsertAsync(day);
        }

        var ef = await AssertParityAsync();

        Assert.That(ef, Has.Count.EqualTo(4));
        Assert.That(ef.Select(n => n.StartedOn), Is.Ordered.Descending);
        Assert.That(ef.Select(n => n.StartedOn), Is.EquivalentTo(
            new[] { 5, 4, 3, 2 }.Select(d => MarkerBase.AddDays(d))));
    }

    [Test]
    public async Task GetLastNewsletters_ReturnsAllColumnValues_MatchesLlbGen()
    {
        var completed = MarkerBase.AddHours(1);
        await InsertAsync(10, tournaments: 7, recipients: 42, completedOn: completed);

        var ef = await AssertParityAsync();

        var actual = ef.Single(n => n.StartedOn == MarkerBase.AddDays(10));
        Assert.That(actual.CompletedOn, Is.EqualTo(completed));
        Assert.That(actual.NumOfTournaments, Is.EqualTo(7));
        Assert.That(actual.NumOfRecipients, Is.EqualTo(42));
    }

    [Test]
    public async Task GetLastNewsletters_WithNullCompletedOn_MatchesLlbGen()
    {
        var inserted = await InsertAsync(20, completedOn: null);

        var ef = await AssertParityAsync();

        Assert.That(ef.Single(n => n.Id == inserted.Id).CompletedOn, Is.Null);
    }

    [Test]
    public void GetLastNewsletters_WithCancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.That(
            async () => await _ef.GetLastNewsletters(cts.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task GetLastSendDate_ReturnsNewestStartedOn_MatchesLlbGen()
    {
        for (var day = 0; day < 6; day++)
        {
            await InsertAsync(day);
        }

        var llbGen = await _llbGen.GetLastSendDate(CancellationToken.None);
        var ef = await _ef.GetLastSendDate(CancellationToken.None);

        Assert.That(ef, Is.EqualTo(llbGen));
        Assert.That(ef, Is.EqualTo(MarkerBase.AddDays(5)));
    }

    [Test]
    public async Task GetLastSendDate_WithEmptyTable_ReturnsMinValue_MatchesLlbGen()
    {
        Assume.That(await _llbGen.GetLastNewsletters(CancellationToken.None), Is.Empty, "Requires an empty SentNewsletters table");

        var llbGen = await _llbGen.GetLastSendDate(CancellationToken.None);
        var ef = await _ef.GetLastSendDate(CancellationToken.None);

        Assert.That(ef, Is.EqualTo(DateTime.MinValue));
        Assert.That(ef, Is.EqualTo(llbGen));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Add_InsertsRowThatLlbGenReadsBack(bool isCompleted)
    {
        var startedOn = MarkerBase.AddDays(30);
        var newsletter = new SentNewsletter
        {
            StartedOn = startedOn,
            CompletedOn = isCompleted ? startedOn.AddHours(1) : null,
            NumOfTournaments = 7,
            NumOfRecipients = 42
        };

        Assert.That(await _ef.Add(newsletter, CancellationToken.None), Is.True);

        var stored = (await _llbGen.GetLastNewsletters(CancellationToken.None)).Single(n => n.StartedOn == startedOn);
        _insertedIds.Add(stored.Id);

        Assert.That(newsletter.Id, Is.Zero, "Add must not write the generated Id back");
        Assert.That(stored.CompletedOn, Is.EqualTo(newsletter.CompletedOn));
        Assert.That(stored.NumOfTournaments, Is.EqualTo(7));
        Assert.That(stored.NumOfRecipients, Is.EqualTo(42));
    }

    private async Task<SentNewsletter> InsertAsync(int dayOffset, int tournaments = 1, int recipients = 2, DateTime? completedOn = null)
    {
        var entity = new SentNewsletter
        {
            StartedOn = MarkerBase.AddDays(dayOffset),
            CompletedOn = completedOn,
            NumOfTournaments = tournaments,
            NumOfRecipients = recipients
        };

        _dbContext.SentNewsletters.Add(entity);
        await _dbContext.SaveChangesAsync();
        _insertedIds.Add(entity.Id);
        return entity;
    }

    private async Task<IReadOnlyList<SentNewsletter>> AssertParityAsync()
    {
        var llbGen = await _llbGen.GetLastNewsletters(CancellationToken.None);
        var ef = await _ef.GetLastNewsletters(CancellationToken.None);

        Assert.That(ef.Select(ToValues), Is.EqualTo(llbGen.Select(ToValues)));
        return ef;
    }

    private static SentNewsletterValues ToValues(SentNewsletter n) =>
        new(n.Id, n.NumOfTournaments, n.NumOfRecipients, n.StartedOn, n.CompletedOn);

    private sealed record SentNewsletterValues(long Id, int NumOfTournaments, int NumOfRecipients, DateTime StartedOn, DateTime? CompletedOn);
}
