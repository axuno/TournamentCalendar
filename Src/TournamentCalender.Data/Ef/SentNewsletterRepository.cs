using System;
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
/// EF Core implementation of <see cref="ISentNewsletterRepository"/>.
/// </summary>
public class SentNewsletterRepository : ISentNewsletterRepository
{
    private readonly AppDbContext _dbContext;

    public SentNewsletterRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<SentNewsletter>> GetLastNewsletters(CancellationToken cancellationToken)
    {
        var entries = await _dbContext.SentNewsletters
            .AsNoTracking()
            .OrderByDescending(n => n.StartedOn)
            .Take(4)
            .ToListAsync(cancellationToken);

        return entries.Select(ToModel).ToList();
    }

    public async Task<DateTime> GetLastSendDate(CancellationToken cancellationToken)
    {
        // Cast to a nullable type so an empty table yields null instead of an exception
        var lastStartedOn = await _dbContext.SentNewsletters
            .AsNoTracking()
            .Select(n => (DateTime?)n.StartedOn)
            .MaxAsync(cancellationToken);

        return lastStartedOn ?? DateTime.MinValue;
    }

    public async Task<bool> Add(SentNewsletter newsletter, CancellationToken cancellationToken)
    {
        // Inserted as a copy, so the caller's object does not receive the generated Id
        var entity = new SentNewsletterEntry
        {
            NumOfTournaments = newsletter.NumOfTournaments,
            NumOfRecipients = newsletter.NumOfRecipients,
            StartedOn = newsletter.StartedOn,
            CompletedOn = newsletter.CompletedOn
        };

        _dbContext.SentNewsletters.Add(entity);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static SentNewsletter ToModel(SentNewsletterEntry entry)
    {
        return new SentNewsletter
        {
            Id = entry.Id,
            NumOfTournaments = entry.NumOfTournaments,
            NumOfRecipients = entry.NumOfRecipients,
            StartedOn = entry.StartedOn,
            CompletedOn = entry.CompletedOn
        };
    }
}
