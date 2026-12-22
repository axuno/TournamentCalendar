using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalender.Data;

namespace TournamentCalendar.Data.LlbGen;

/// <summary>
/// Adapts <see cref="SentNewsletterRepository"/> to the persistence-neutral <see cref="ISentNewsletterRepository"/>.
/// </summary>
public class LlbGenSentNewsletterRepository : ISentNewsletterRepository
{
    private readonly SentNewsletterRepository _repository;

    public LlbGenSentNewsletterRepository(IDbContext dbContext)
    {
        _repository = new SentNewsletterRepository(dbContext);
    }

    public async Task<IReadOnlyList<SentNewsletter>> GetLastNewsletters(CancellationToken cancellationToken)
    {
        var entities = await _repository.GetLastNewsletters(cancellationToken);

        return entities.Select(e => new SentNewsletter
        {
            Id = e.Id,
            NumOfTournaments = e.NumOfTournaments,
            NumOfRecipients = e.NumOfRecipients,
            StartedOn = e.StartedOn,
            CompletedOn = e.CompletedOn
        }).ToList();
    }

    public async Task<DateTime> GetLastSendDate(CancellationToken cancellationToken)
    {
        // The legacy method takes no token, so the check happens before the query
        cancellationToken.ThrowIfCancellationRequested();
        return (await _repository.GetLastSendDate()) ?? DateTime.MinValue;
    }

    public Task<bool> Add(SentNewsletter newsletter, CancellationToken cancellationToken)
    {
        var entity = new SentNewsletterEntity
        {
            NumOfTournaments = newsletter.NumOfTournaments,
            NumOfRecipients = newsletter.NumOfRecipients,
            StartedOn = newsletter.StartedOn,
            CompletedOn = newsletter.CompletedOn
        };

        return _repository.Save(entity, false, cancellationToken);
    }
}
