using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

namespace TournamentCalendar.Data.LlbGen;

/// <summary>
/// Adapts <see cref="CountriesRepository"/> to the persistence-neutral <see cref="ICountriesRepository"/>.
/// </summary>
public class LlbGenCountriesRepository : ICountriesRepository
{
    private readonly CountriesRepository _repository;

    public LlbGenCountriesRepository(IDbContext dbContext)
    {
        _repository = new CountriesRepository(dbContext);
    }

    public async Task<IReadOnlyList<Country>> GetCountriesList(IReadOnlyCollection<string> forIds, CancellationToken cancellationToken)
    {
        var entities = new EntityCollection<CountryEntity>();
        await _repository.GetCountriesList(entities, forIds.ToArray(), cancellationToken);

        return ToDomain(entities);
    }

    public async Task<IReadOnlyList<Country>> GetAllCountries(CancellationToken cancellationToken)
    {
        var entities = new EntityCollection<CountryEntity>();
        await _repository.GetAllCountries(entities, cancellationToken);

        return ToDomain(entities);
    }

    private static List<Country> ToDomain(EntityCollection<CountryEntity> entities) => entities.Select(e => new Country
    {
        Id = e.Id,
        Iso3 = e.Iso3,
        Name = e.Name,
        NameEn = e.NameEn,
        CreatedOn = e.CreatedOn,
        ModifiedOn = e.ModifiedOn
    }).ToList();
}
