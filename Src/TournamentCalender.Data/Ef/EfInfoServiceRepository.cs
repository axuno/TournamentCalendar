using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TournamentCalendar.Data.Ef.Entities;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Data.Ef;

/// <summary>
/// EF Core implementation of <see cref="IInfoServiceRepository"/>.
/// Updates fetch the stored entry first and then apply the values, so only the changed columns are written.
/// </summary>
public class EfInfoServiceRepository : IInfoServiceRepository
{
    private readonly AppDbContext _dbContext;

    public EfInfoServiceRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public InfoServiceRegistration? GetRegistrationByGuid(string guid)
    {
        var entry = _dbContext.InfoServiceEntries
            .AsNoTracking()
            .FirstOrDefault(i => i.Guid == guid);

        return entry == null ? null : ToModel(entry);
    }

    public InfoServiceRegistration? GetRegistrationByEmail(string email)
    {
        // The column collation decides the comparison, which is case-insensitive in the reference database
        var entry = _dbContext.InfoServiceEntries
            .AsNoTracking()
            .FirstOrDefault(i => i.Email == email);

        return entry == null ? null : ToModel(entry);
    }

    public async Task<IReadOnlyList<InfoServiceRegistration>> GetActiveSubscribers(CancellationToken cancellationToken)
    {
        var entries = await _dbContext.InfoServiceEntries
            .AsNoTracking()
            .Where(i => i.ConfirmedOn != null)
            .ToListAsync(cancellationToken);

        return entries.Select(ToModel).ToList();
    }

    public async Task<bool> Save(InfoServiceRegistration registration, CancellationToken cancellationToken)
    {
        if (registration.Id == 0)
        {
            var entry = new InfoServiceEntry();
            ApplyTo(registration, entry);
            _dbContext.InfoServiceEntries.Add(entry);
            await _dbContext.SaveChangesAsync(cancellationToken);

            registration.Id = entry.Id;
            return true;
        }

        var stored = await _dbContext.InfoServiceEntries
            .FirstOrDefaultAsync(i => i.Id == registration.Id, cancellationToken);

        if (stored == null) return false;

        ApplyTo(registration, stored);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> Delete(int id, CancellationToken cancellationToken)
    {
        var deleted = await _dbContext.InfoServiceEntries
            .Where(i => i.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

        return deleted > 0;
    }

    private static void ApplyTo(InfoServiceRegistration registration, InfoServiceEntry entry)
    {
        entry.Guid = registration.Guid;
        entry.Email = registration.Email;
        entry.Gender = registration.Gender;
        entry.FirstName = registration.FirstName;
        entry.LastName = registration.LastName;
        entry.CountryId = registration.CountryId;
        entry.ZipCode = registration.ZipCode;
        entry.City = registration.City;
        entry.Street = registration.Street;
        entry.Title = registration.Title;
        entry.UserName = registration.UserName;
        entry.UserPassword = registration.UserPassword;
        entry.Comments = registration.Comments;
        entry.Latitude = registration.Latitude;
        entry.Longitude = registration.Longitude;
        entry.MaxDistance = registration.MaxDistance;
        entry.SubscribedOn = registration.SubscribedOn;
        entry.ModifiedOn = registration.ModifiedOn;
        entry.ConfirmedOn = registration.ConfirmedOn;
    }

    private static InfoServiceRegistration ToModel(InfoServiceEntry entry)
    {
        return new InfoServiceRegistration
        {
            Id = entry.Id,
            Guid = entry.Guid ?? string.Empty,
            Email = entry.Email,
            Gender = entry.Gender,
            FirstName = entry.FirstName,
            LastName = entry.LastName,
            // An empty country is read as no address.
            CountryId = string.IsNullOrEmpty(entry.CountryId) ? null : entry.CountryId,
            ZipCode = entry.ZipCode,
            City = entry.City,
            Street = entry.Street,
            Title = entry.Title,
            UserName = entry.UserName,
            UserPassword = entry.UserPassword,
            Comments = entry.Comments,
            Latitude = entry.Latitude,
            Longitude = entry.Longitude,
            MaxDistance = entry.MaxDistance,
            SubscribedOn = entry.SubscribedOn,
            ModifiedOn = entry.ModifiedOn,
            ConfirmedOn = entry.ConfirmedOn
        };
    }
}
