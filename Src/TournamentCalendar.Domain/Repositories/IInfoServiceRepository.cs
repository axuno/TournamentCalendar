using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Domain.Repositories;

public interface IInfoServiceRepository
{
    /// <summary>
    /// Gets the registration with the given GUID, or <see langword="null"/> if it does not exist.
    /// </summary>
    InfoServiceRegistration? GetRegistrationByGuid(string guid);

    /// <summary>
    /// Gets the registration with the given email address, or <see langword="null"/> if it does not exist.
    /// The comparison is not case-sensitive.
    /// </summary>
    InfoServiceRegistration? GetRegistrationByEmail(string email);

    /// <summary>
    /// Gets all confirmed registrations. The order of the result is not defined.
    /// </summary>
    Task<IReadOnlyList<InfoServiceRegistration>> GetActiveSubscribers(CancellationToken cancellationToken);

    /// <summary>
    /// Inserts the registration if its <see cref="InfoServiceRegistration.Id"/> is zero, and sets the generated ID.
    /// Otherwise, updates the columns which are different from the stored values.
    /// </summary>
    /// <returns><see langword="false"/> if the registration to update does not exist.</returns>
    Task<bool> Save(InfoServiceRegistration registration, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the registration with the given ID.
    /// </summary>
    /// <returns><see langword="false"/> if the registration does not exist.</returns>
    Task<bool> Delete(int id, CancellationToken cancellationToken);
}
