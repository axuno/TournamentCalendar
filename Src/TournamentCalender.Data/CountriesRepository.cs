using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SD.LLBLGen.Pro.LinqSupportClasses;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;
using TournamentCalendarDAL.Linq;

namespace TournamentCalendar.Data;

public class CountriesRepository : GenericRepository
{
    public CountriesRepository(IDbContext dbContext) : base(dbContext) { }

    public virtual async Task GetCountriesList(EntityCollection<CountryEntity> countries, ICollection<string> forIds, CancellationToken cancellationToken)
    {
        using var da = _dbContext.GetNewAdapter();
        var metaData = new LinqMetaData(da);
        var allCountries = await (from ce in metaData.Country select ce)
            .ExecuteAsync<EntityCollection<CountryEntity>>(cancellationToken);

        countries.Clear();
        countries.AddRange(allCountries.Where(ac => forIds.Contains(ac.Id)));
    }

    public virtual async Task GetAllCountries(EntityCollection<CountryEntity> countries, CancellationToken cancellationToken)
    {
        using var da = _dbContext.GetNewAdapter();
        var metaData = new LinqMetaData(da);
        var allCountries = await (from ce in metaData.Country select ce)
            .ExecuteAsync<EntityCollection<CountryEntity>>(cancellationToken);

        countries.Clear();
        countries.AddRange(allCountries);
    }
}
