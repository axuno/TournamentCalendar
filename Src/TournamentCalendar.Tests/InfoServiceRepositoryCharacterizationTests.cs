using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using TournamentCalendar.Data;
using TournamentCalendarDAL.EntityClasses;

namespace TournamentCalendar.Tests;

/// <summary>
/// Records the current LLBLGen behavior of <see cref="InfoServiceRepository"/>.
/// Test rows use GUIDs and e-mail addresses with the prefix "ct-" and the domain "example.invalid".
/// Existing subscriber rows are never read into test output and never modified.
/// Every inserted row is deleted again in <see cref="TearDown"/>.
/// </summary>
[TestFixture]
public class InfoServiceRepositoryCharacterizationTests
{
    private TournamentAppFactory _factory = null!;
    private InfoServiceRepository _repository = null!;
    private readonly List<InfoServiceEntity> _inserted = new();

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        var dbContext = _factory.Services.GetRequiredService<IDbContext>();
        _repository = new InfoServiceRepository(dbContext);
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

    private async Task<InfoServiceEntity> InsertAsync(string email, DateTime? confirmedOn = null)
    {
        var guid = Guid.NewGuid().ToString("N");
        var now = DateTime.Now;
        var entity = new InfoServiceEntity
        {
            Guid = guid,
            Email = email,
            UserName = string.Empty,
            UserPassword = string.Empty,
            Gender = string.Empty,
            Title = string.Empty,
            FirstName = "Characterization",
            LastName = "Test",
            ZipCode = string.Empty,
            City = string.Empty,
            Street = string.Empty,
            Comments = string.Empty,
            SubscribedOn = now,
            ModifiedOn = now,
            ConfirmedOn = confirmedOn
        };
        var saved = await _repository.Save(entity, true, CancellationToken.None);
        Assert.That(saved, Is.True, "Test setup: insert of InfoService failed");
        _inserted.Add(entity);
        return entity;
    }

    private static string NewTestEmail() => $"ct-{Guid.NewGuid():N}"[..11] + "@example.invalid";

    [Test]
    public async Task GetRegistrationByGuid_ExistingGuid_FillsEntityAndReturnsTrue()
    {
        var inserted = await InsertAsync(NewTestEmail());
        var entity = new InfoServiceEntity();

        var found = _repository.GetRegistrationByGuid(entity, inserted.Guid);

        Assert.That(found, Is.True);
        Assert.That(entity.Id, Is.EqualTo(inserted.Id));
        Assert.That(entity.Email, Is.EqualTo(inserted.Email));
    }

    [Test]
    public void GetRegistrationByGuid_UnknownGuid_ReturnsFalse()
    {
        var entity = new InfoServiceEntity();

        var found = _repository.GetRegistrationByGuid(entity, Guid.NewGuid().ToString("N"));

        Assert.That(found, Is.False);
    }

    [Test]
    public async Task GetRegistrationByEmail_ExactEmail_FillsEntityAndReturnsTrue()
    {
        var email = NewTestEmail();
        var inserted = await InsertAsync(email);
        var entity = new InfoServiceEntity();

        var found = _repository.GetRegistrationByEmail(entity, email);

        Assert.That(found, Is.True);
        Assert.That(entity.Id, Is.EqualTo(inserted.Id));
    }

    /// <summary>
    /// Records a behavior that depends on the column collation: the test columns use Latin1_General_CI_AS
    /// (case-insensitive) in the reference database. The flag CaseSensitiveCollation applies UPPER() to both
    /// sides, so the match is case-insensitive here as well. A parity implementation must match this on
    /// the same database. If production uses a case-sensitive collation, this test has to be adapted.
    /// </summary>
    [Test]
    public async Task GetRegistrationByEmail_DifferentCase_MatchesWithCaseInsensitiveCollation()
    {
        var email = NewTestEmail();
        var inserted = await InsertAsync(email);
        var entity = new InfoServiceEntity();

        var found = _repository.GetRegistrationByEmail(entity, email.ToUpperInvariant());

        Assert.That(found, Is.True);
        Assert.That(entity.Id, Is.EqualTo(inserted.Id));
    }

    [Test]
    public void GetRegistrationByEmail_UnknownEmail_ReturnsFalse()
    {
        var entity = new InfoServiceEntity();

        var found = _repository.GetRegistrationByEmail(entity, NewTestEmail());

        Assert.That(found, Is.False);
    }

    [Test]
    public async Task GetIdForGuid_ExistingGuid_ReturnsId()
    {
        var inserted = await InsertAsync(NewTestEmail());

        var id = _repository.GetIdForGuid(inserted.Guid);

        Assert.That(id, Is.EqualTo(inserted.Id));
    }

    /// <summary>
    /// Records the zero-Id contract stated in the source comment ("If Guid does not exist, Id will be zero").
    /// The LLBLGen LINQ provider returns the default value for First() on an empty result.
    /// </summary>
    [Test]
    public void GetIdForGuid_UnknownGuid_ReturnsZero()
    {
        var unknownGuid = Guid.NewGuid().ToString("N");

        var id = _repository.GetIdForGuid(unknownGuid);

        Assert.That(id, Is.Zero);
    }

    [Test]
    public async Task GetActiveSubscribers_ReturnsOnlyConfirmedRows()
    {
        var confirmed = await InsertAsync(NewTestEmail(), confirmedOn: DateTime.Now);
        var unconfirmed = await InsertAsync(NewTestEmail(), confirmedOn: null);

        var subscribers = await _repository.GetActiveSubscribers();

        Assert.That(subscribers.Select(s => s.Id), Does.Contain(confirmed.Id));
        Assert.That(subscribers.Select(s => s.Id), Does.Not.Contain(unconfirmed.Id));
        Assert.That(subscribers.All(s => s.ConfirmedOn.HasValue), Is.True);
    }
}
