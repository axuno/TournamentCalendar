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
/// Verifies that <see cref="EfInfoServiceRepository"/> reads and writes the same rows as <see cref="LlbGenInfoServiceRepository"/>.
/// Every row is created with the <see cref="TestRowPurge.CtPrefix"/> in its Guid or Email and is deleted again in <see cref="TearDown"/>.
/// </summary>
[TestFixture]
public class InfoServiceParityTests
{
    private static readonly DateTime MarkerBase = new(2099, 1, 1, 10, 0, 0);

    private TournamentAppFactory _factory = null!;
    private IServiceScope _scope = null!;
    private AppDbContext _dbContext = null!;
    private IInfoServiceRepository _llbGen = null!;
    private IInfoServiceRepository _ef = null!;

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        _scope = _factory.Services.CreateScope();
        _dbContext = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _llbGen = new LlbGenInfoServiceRepository(_factory.Services.GetRequiredService<IDbContext>());
        _ef = new EfInfoServiceRepository(_dbContext);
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
        await TestRowPurge.DeleteRowsWithPrefixAsync(TestRowPurge.CtPrefix);
        _dbContext.ChangeTracker.Clear();
    }

    [Test]
    public async Task GetRegistrationByGuid_FoundRow_MatchesLlbGen()
    {
        var registration = NewRegistration();
        Assert.That(await _ef.Save(registration, CancellationToken.None), Is.True);

        var ef = AssertByGuidParity(registration.Guid);

        Assert.That(ef, Is.EqualTo(ToValues(registration)));
    }

    [Test]
    public void GetRegistrationByGuid_UnknownGuid_ReturnsNullLikeLlbGen()
    {
        var unknown = $"{TestRowPurge.CtPrefix}{Guid.NewGuid():N}";

        Assert.That(AssertByGuidParity(unknown), Is.Null);
    }

    [Test]
    public async Task GetRegistrationByGuid_WithNullGuid_ReadsEmptyGuidLikeLlbGen()
    {
        var email = NewEmail();
        await _dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO dbo.InfoService (Guid, Email, SubscribedOn, ModifiedOn) VALUES (NULL, {email}, {MarkerBase}, {MarkerBase})");

        var ef = AssertByEmailParity(email);

        Assert.That(ef, Is.Not.Null);
        Assert.That(ef!.Guid, Is.Empty);
    }

    [Test]
    public async Task GetRegistrationByEmail_ExactEmail_MatchesLlbGen()
    {
        var registration = NewRegistration();
        Assert.That(await _ef.Save(registration, CancellationToken.None), Is.True);

        var ef = AssertByEmailParity(registration.Email);

        Assert.That(ef, Is.EqualTo(ToValues(registration)));
    }

    [Test]
    public async Task GetRegistrationByEmail_DifferentCase_MatchesLlbGen()
    {
        var registration = NewRegistration();
        Assert.That(await _ef.Save(registration, CancellationToken.None), Is.True);

        var ef = AssertByEmailParity(registration.Email.ToUpperInvariant());

        Assert.That(ef, Is.EqualTo(ToValues(registration)));
    }

    [Test]
    public void GetRegistrationByEmail_UnknownEmail_ReturnsNullLikeLlbGen()
    {
        Assert.That(AssertByEmailParity(NewEmail()), Is.Null);
    }

    [Test]
    public async Task GetActiveSubscribers_MatchesLlbGen()
    {
        var confirmed = NewRegistration(confirmedOn: MarkerBase.AddDays(1));
        var unconfirmed = NewRegistration(confirmedOn: null);
        Assert.That(await _ef.Save(confirmed, CancellationToken.None), Is.True);
        Assert.That(await _ef.Save(unconfirmed, CancellationToken.None), Is.True);

        var llbGen = await _llbGen.GetActiveSubscribers(CancellationToken.None);
        var ef = await _ef.GetActiveSubscribers(CancellationToken.None);

        Assert.That(ef.Select(r => r.Id), Is.EquivalentTo(llbGen.Select(r => r.Id)));
        Assert.That(ef.Where(IsTestRow).Select(ToValues), Is.EquivalentTo(new[] { ToValues(confirmed) }));
        Assert.That(ef.Select(r => r.Id), Does.Not.Contain(unconfirmed.Id));
    }

    [TestCase(true, "DE")]
    [TestCase(true, null)]
    [TestCase(false, "DE")]
    [TestCase(false, null)]
    public async Task Save_Insert_IsReadBackIdenticallyByBothProviders(bool writeWithEf, string? countryId)
    {
        var registration = NewRegistration(countryId: countryId);

        var saved = writeWithEf
            ? await _ef.Save(registration, CancellationToken.None)
            : await _llbGen.Save(registration, CancellationToken.None);

        Assert.That(saved, Is.True);
        Assert.That(registration.Id, Is.Not.Zero);

        var ef = AssertByEmailParity(registration.Email);

        Assert.That(ef, Is.EqualTo(ToValues(registration)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Save_Update_IsReadBackIdenticallyByBothProviders(bool writeWithEf)
    {
        var registration = NewRegistration(countryId: "DE", confirmedOn: null);
        Assert.That(await _ef.Save(registration, CancellationToken.None), Is.True);
        var id = registration.Id;

        registration.FirstName = "Changed";
        registration.CountryId = null;
        registration.Latitude = null;
        registration.Longitude = null;
        registration.MaxDistance = null;
        registration.ModifiedOn = MarkerBase.AddDays(2);
        registration.ConfirmedOn = MarkerBase.AddDays(1);

        var saved = writeWithEf
            ? await _ef.Save(registration, CancellationToken.None)
            : await _llbGen.Save(registration, CancellationToken.None);

        Assert.That(saved, Is.True);
        Assert.That(registration.Id, Is.EqualTo(id));

        var ef = AssertByGuidParity(registration.Guid);

        Assert.That(ef, Is.EqualTo(ToValues(registration)));
    }

    [Test]
    public async Task Save_WithUnknownId_ReturnsFalseLikeLlbGen()
    {
        var registration = NewRegistration();
        registration.Id = -1;

        Assert.That(await _ef.Save(registration, CancellationToken.None), Is.False);
        Assert.That(await _llbGen.Save(registration, CancellationToken.None), Is.False);
        Assert.That(registration.Id, Is.EqualTo(-1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Delete_ExistingRow_RemovesRowForBothProviders(bool deleteWithEf)
    {
        var registration = NewRegistration();
        Assert.That(await _ef.Save(registration, CancellationToken.None), Is.True);

        var deleted = deleteWithEf
            ? await _ef.Delete(registration.Id, CancellationToken.None)
            : await _llbGen.Delete(registration.Id, CancellationToken.None);

        Assert.That(deleted, Is.True);
        Assert.That(AssertByGuidParity(registration.Guid), Is.Null);
    }

    [Test]
    public async Task Delete_UnknownId_ReturnsFalseLikeLlbGen()
    {
        Assert.That(await _ef.Delete(-1, CancellationToken.None), Is.False);
        Assert.That(await _llbGen.Delete(-1, CancellationToken.None), Is.False);
    }

    private InfoServiceValues? AssertByGuidParity(string guid)
    {
        var llbGen = ToValues(_llbGen.GetRegistrationByGuid(guid));
        var ef = ToValues(_ef.GetRegistrationByGuid(guid));

        Assert.That(ef, Is.EqualTo(llbGen));
        return ef;
    }

    private InfoServiceValues? AssertByEmailParity(string email)
    {
        var llbGen = ToValues(_llbGen.GetRegistrationByEmail(email));
        var ef = ToValues(_ef.GetRegistrationByEmail(email));

        Assert.That(ef, Is.EqualTo(llbGen));
        return ef;
    }

    private static InfoServiceRegistration NewRegistration(string? countryId = "DE", DateTime? confirmedOn = null) => new()
    {
        Guid = $"{TestRowPurge.CtPrefix}{Guid.NewGuid():N}",
        Email = NewEmail(),
        Gender = "m",
        FirstName = "Test",
        LastName = "Tester",
        CountryId = countryId,
        ZipCode = "10115",
        City = "Berlin",
        Street = "Teststr. 1",
        Latitude = 52.5,
        Longitude = 13.25,
        MaxDistance = 25,
        SubscribedOn = MarkerBase,
        ModifiedOn = MarkerBase.AddMinutes(5),
        ConfirmedOn = confirmedOn
    };

    // Email is nvarchar(50), so a short random part keeps the value within the column length
    private static string NewEmail() => $"{TestRowPurge.CtPrefix}{Guid.NewGuid():N}"[..19] + "@example.invalid";

    private static bool IsTestRow(InfoServiceRegistration r) => r.Email.StartsWith(TestRowPurge.CtPrefix, StringComparison.Ordinal);

    private static InfoServiceValues? ToValues(InfoServiceRegistration? r) =>
        r is null
            ? null
            : new InfoServiceValues(r.Id, r.Guid, r.Email, r.Gender, r.FirstName, r.LastName, r.CountryId, r.ZipCode, r.City, r.Street,
                r.Latitude, r.Longitude, r.MaxDistance, r.SubscribedOn, r.ModifiedOn, r.ConfirmedOn);

    private sealed record InfoServiceValues(
        int Id, string Guid, string Email, string Gender, string FirstName, string LastName, string? CountryId,
        string ZipCode, string City, string Street, double? Latitude, double? Longitude, int? MaxDistance,
        DateTime SubscribedOn, DateTime ModifiedOn, DateTime? ConfirmedOn);
}
