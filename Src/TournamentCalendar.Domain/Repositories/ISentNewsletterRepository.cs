using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Domain.Repositories;

public interface ISentNewsletterRepository
{
    /// <summary>
    /// Gets the four newsletters with the latest <see cref="SentNewsletter.StartedOn"/>, newest first.
    /// </summary>
    Task<IReadOnlyList<SentNewsletter>> GetLastNewsletters(CancellationToken cancellationToken);

    /// <summary>
    /// Gets the latest <see cref="SentNewsletter.StartedOn"/>, or <see cref="DateTime.MinValue"/> if there are no newsletters.
    /// </summary>
    Task<DateTime> GetLastSendDate(CancellationToken cancellationToken);

    /// <summary>
    /// Inserts a new record. The database generates the <see cref="SentNewsletter.Id"/>,
    /// which is not written back to <paramref name="newsletter"/>.
    /// </summary>
    /// <returns><see langword="true"/> if the record was inserted.</returns>
    Task<bool> Add(SentNewsletter newsletter, CancellationToken cancellationToken);
}
