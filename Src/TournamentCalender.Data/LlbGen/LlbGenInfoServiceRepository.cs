using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

namespace TournamentCalendar.Data.LlbGen;

/// <summary>
/// Adapts <see cref="InfoServiceRepository"/> to the persistence-neutral <see cref="IInfoServiceRepository"/>.
/// </summary>
public class LlbGenInfoServiceRepository : IInfoServiceRepository
{
    private readonly InfoServiceRepository _repository;

    public LlbGenInfoServiceRepository(IDbContext dbContext)
    {
        _repository = new InfoServiceRepository(dbContext);
    }

    public InfoServiceRegistration? GetRegistrationByGuid(string guid)
    {
        var entity = new InfoServiceEntity();
        return _repository.GetRegistrationByGuid(entity, guid) ? ToModel(entity) : null;
    }

    public InfoServiceRegistration? GetRegistrationByEmail(string email)
    {
        var entity = new InfoServiceEntity();
        return _repository.GetRegistrationByEmail(entity, email) ? ToModel(entity) : null;
    }

    public async Task<IReadOnlyList<InfoServiceRegistration>> GetActiveSubscribers(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return (await _repository.GetActiveSubscribers()).Select(ToModel).ToList();
    }

    public async Task<bool> Save(InfoServiceRegistration registration, CancellationToken cancellationToken)
    {
        var entity = new InfoServiceEntity();
        // With the stored values loaded, only changed columns will be updated
        if (registration.Id != 0
            && !_repository.GetRegistration(entity, new PredicateExpression(InfoServiceFields.Id == registration.Id)))
        {
            return false;
        }

        entity.Guid = registration.Guid;
        entity.Email = registration.Email;
        entity.Gender = registration.Gender;
        entity.FirstName = registration.FirstName;
        entity.LastName = registration.LastName;
        entity.CountryId = registration.CountryId;
        entity.ZipCode = registration.ZipCode;
        entity.City = registration.City;
        entity.Street = registration.Street;
        entity.Latitude = registration.Latitude;
        entity.Longitude = registration.Longitude;
        entity.MaxDistance = registration.MaxDistance;
        entity.SubscribedOn = registration.SubscribedOn;
        entity.ModifiedOn = registration.ModifiedOn;
        entity.ConfirmedOn = registration.ConfirmedOn;

        if (!await _repository.Save(entity, true, cancellationToken)) return false;

        registration.Id = entity.Id;
        return true;
    }

    public Task<bool> Delete(int id, CancellationToken cancellationToken)
    {
        return _repository.Delete(new InfoServiceEntity(id) { IsNew = false }, cancellationToken);
    }

    private static InfoServiceRegistration ToModel(InfoServiceEntity entity)
    {
        return new InfoServiceRegistration
        {
            Id = entity.Id,
            Guid = entity.Guid,
            Email = entity.Email,
            Gender = entity.Gender,
            FirstName = entity.FirstName,
            LastName = entity.LastName,
            // The entity property returns an empty string for NULL
            CountryId = string.IsNullOrEmpty(entity.CountryId) ? null : entity.CountryId,
            ZipCode = entity.ZipCode,
            City = entity.City,
            Street = entity.Street,
            Latitude = entity.Latitude,
            Longitude = entity.Longitude,
            MaxDistance = entity.MaxDistance,
            SubscribedOn = entity.SubscribedOn,
            ModifiedOn = entity.ModifiedOn,
            ConfirmedOn = entity.ConfirmedOn
        };
    }
}
