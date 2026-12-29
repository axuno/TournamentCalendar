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
/// EF Core implementation of <see cref="ICountriesRepository"/>.
/// The database collation ignores case and trailing spaces, so the IDs are matched again in memory with an ordinal comparison.
/// </summary>
public class CountriesRepository : ICountriesRepository
{
    private readonly AppDbContext _dbContext;

    public CountriesRepository(AppDbContext dbContext)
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

        return candidates.Where(c => requestedSet.Contains(c.Id)).Select(ToModel).ToList();
    }

    public async Task<IReadOnlyList<Country>> GetAllCountries(CancellationToken cancellationToken)
    {
        var entries = await _dbContext.Countries
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return entries.Select(ToModel).ToList();
    }

    private static Country ToModel(CountryEntry entry)
    {
        return new Country
        {
            Id = entry.Id,
            Iso3 = entry.Iso3,
            Name = entry.Name,
            NameEn = entry.NameEn,
            CreatedOn = entry.CreatedOn,
            ModifiedOn = entry.ModifiedOn
        };
    }
}
