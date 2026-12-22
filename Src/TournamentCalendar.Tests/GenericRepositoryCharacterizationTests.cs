using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalendar.Data;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

namespace TournamentCalendar.Tests;

/// <summary>
/// Records the current LLBLGen behavior of the shared <see cref="GenericRepository"/> methods.
/// <see cref="InfoServiceEntity"/> is used as the test table, because it has a unique Guid and a nullable ConfirmedOn date.
/// Test rows use GUIDs and e-mail addresses with the prefix "ct-" and the domain "example.invalid".
/// Every inserted row is deleted again in <see cref="TearDown"/>.
/// </summary>
[TestFixture]
public class GenericRepositoryCharacterizationTests
{
    private TournamentAppFactory _factory = null!;
    private IDbContext _dbContext = null!;
    private GenericRepository _genericRepository = null!;
    private InfoServiceRepository _infoServiceRepository = null!;
    private readonly List<InfoServiceEntity> _inserted = new();

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _factory = new TournamentAppFactory(Environments.Development);
        _dbContext = _factory.Services.GetRequiredService<IDbContext>();
        _genericRepository = new GenericRepository(_dbContext);
        _infoServiceRepository = new InfoServiceRepository(_dbContext);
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
            await _genericRepository.Delete(entity, CancellationToken.None);
        }
        _inserted.Clear();
    }

    private static InfoServiceEntity NewEntity(DateTime? confirmedOn = null)
    {
        var now = DateTime.Now;
        return new InfoServiceEntity
        {
            Guid = "ct-" + Guid.NewGuid().ToString("N"),
            Email = $"ct-{Guid.NewGuid():N}"[..19] + "@example.invalid",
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
    }

    private async Task<InfoServiceEntity> InsertAsync(InfoServiceEntity entity, bool refetchAfterSave = true)
    {
        _inserted.Add(entity);
        var saved = await _genericRepository.Save(entity, refetchAfterSave, CancellationToken.None);
        Assert.That(saved, Is.True, "Test setup: insert of InfoService failed");
        return entity;
    }

    [Test]
    public async Task Save_NewEntity_WithRefetch_SetsIdAndReturnsTrue()
    {
        var entity = await InsertAsync(NewEntity(), refetchAfterSave: true);

        Assert.That(entity.Id, Is.GreaterThan(0));
        Assert.That(_infoServiceRepository.GetIdForGuid(entity.Guid), Is.EqualTo(entity.Id));
    }

    [Test]
    public async Task Save_NewEntity_WithoutRefetch_SetsIdAndReturnsTrue()
    {
        var entity = NewEntity();
        var guid = entity.Guid;
        await InsertAsync(entity, refetchAfterSave: false);

        Assert.That(entity.Id, Is.GreaterThan(0));
        Assert.That(_infoServiceRepository.GetIdForGuid(guid), Is.EqualTo(entity.Id));
    }

    [Test]
    public async Task Save_NewEntity_WithoutRefetch_LeavesEntityOutOfSync()
    {
        var entity = NewEntity();
        await InsertAsync(entity, refetchAfterSave: false);

        Assert.That(() => _ = entity.Guid, Throws.InstanceOf<ORMEntityOutOfSyncException>());
    }

    [Test]
    public async Task Save_ExistingEntity_UpdatesRow()
    {
        var entity = NewEntity();
        var guid = entity.Guid;
        await InsertAsync(entity);
        entity.FirstName = "Changed";

        var saved = await _genericRepository.Save(entity, false, CancellationToken.None);

        Assert.That(saved, Is.True);
        var fetched = new InfoServiceEntity();
        Assert.That(_infoServiceRepository.GetRegistrationByGuid(fetched, guid), Is.True);
        Assert.That(fetched.FirstName, Is.EqualTo("Changed"));
    }

    [Test]
    public async Task Save_WithCancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.That(
            async () => await _genericRepository.Save(NewEntity(), true, cts.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    [Test]
    public async Task Delete_ExistingEntity_ReturnsTrueAndRemovesRow()
    {
        var entity = NewEntity();
        var guid = entity.Guid;
        await InsertAsync(entity);

        var deleted = await _genericRepository.Delete(entity, CancellationToken.None);
        _inserted.Remove(entity);

        Assert.That(deleted, Is.True);
        Assert.That(_infoServiceRepository.GetIdForGuid(guid), Is.Zero);
    }

    [Test]
    public async Task Delete_NeverSavedEntity_ReturnsFalse()
    {
        var deleted = await _genericRepository.Delete(NewEntity(), CancellationToken.None);

        Assert.That(deleted, Is.False);
    }

    [Test]
    public async Task UpdateDateIfNotSet_FoundWithoutDate_SetsDateAndReturnsTrue()
    {
        var inserted = await InsertAsync(NewEntity(confirmedOn: null));
        var date = new DateTime(2099, 3, 4, 5, 6, 7);
        var entity = new InfoServiceEntity { Guid = inserted.Guid };

        var result = _genericRepository.UpdateDateIfNotSet(entity, InfoServiceFields.Guid == inserted.Guid, InfoServiceFields.ConfirmedOn, date, out var found);

        Assert.That(found, Is.True);
        Assert.That(result, Is.True);
        var fetched = new InfoServiceEntity();
        _infoServiceRepository.GetRegistrationByGuid(fetched, inserted.Guid);
        Assert.That(fetched.ConfirmedOn, Is.EqualTo(date));
    }

    [Test]
    public async Task UpdateDateIfNotSet_FoundWithDate_KeepsExistingDateAndReturnsTrue()
    {
        var existingDate = new DateTime(2099, 1, 1, 10, 0, 0);
        var inserted = await InsertAsync(NewEntity(confirmedOn: existingDate));
        var entity = new InfoServiceEntity { Guid = inserted.Guid };

        var result = _genericRepository.UpdateDateIfNotSet(entity, InfoServiceFields.Guid == inserted.Guid, InfoServiceFields.ConfirmedOn, new DateTime(2099, 6, 1), out var found);

        Assert.That(found, Is.True);
        Assert.That(result, Is.True);
        var fetched = new InfoServiceEntity();
        _infoServiceRepository.GetRegistrationByGuid(fetched, inserted.Guid);
        Assert.That(fetched.ConfirmedOn, Is.EqualTo(existingDate));
    }

    [Test]
    public void UpdateDateIfNotSet_UnknownRow_ReturnsFalseAndFoundFalse()
    {
        var entity = new InfoServiceEntity { Guid = "ct-unknown-" + Guid.NewGuid().ToString("N") };

        var result = _genericRepository.UpdateDateIfNotSet(entity, InfoServiceFields.Guid == entity.Guid, InfoServiceFields.ConfirmedOn, new DateTime(2099, 6, 1), out var found);

        Assert.That(found, Is.False);
        Assert.That(result, Is.False);
    }
}
