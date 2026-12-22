using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Data.Ef;

/// <summary>
/// EF Core implementation of <see cref="ICountriesRepository"/>.
/// The database collation ignores case and trailing spaces, so the IDs are matched again in memory with an ordinal comparison.
/// This keeps the results identical to the LLBLGen Pro implementation.
/// </summary>
public class EfCountriesRepository : ICountriesRepository
{
    private readonly AppDbContext _dbContext;

    public EfCountriesRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<Country>> GetCountriesList(IReadOnlyCollection<string> forIds, CancellationToken cancellationToken)
    {
        if (forIds.Count == 0)
        {
            return [];
        }

        var requestedIds = forIds.ToArray();
        var requestedSet = new HashSet<string>(requestedIds, StringComparer.Ordinal);

        var candidates = await _dbContext.Countries
            .AsNoTracking()
            .Where(c => requestedIds.Contains(c.Id))
            .ToListAsync(cancellationToken);

        return candidates.Where(c => requestedSet.Contains(c.Id)).ToList();
    }

    public async Task<IReadOnlyList<Country>> GetAllCountries(CancellationToken cancellationToken)
    {
        return await _dbContext.Countries
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }
}
