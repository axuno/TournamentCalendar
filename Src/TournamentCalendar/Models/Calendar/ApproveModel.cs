using TournamentCalendar.Data;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Models.Calendar;

public class ApproveModel
{
    private readonly IAppDb _appDb;
    private readonly string _guid;

    public ApproveModel(IAppDb appDb, string guid)
    {
        _appDb = appDb;
        _guid = guid;
    }

    public bool SaveSuccessFul { get; private set; }
    public bool IsEntityFound { get; private set; }
    public Tournament? Entity { get; private set; }
    public Tournament? PossibleDuplicateFound { get; private set; }
    public Exception? Exception { get; private set; }

    public async Task<ApproveModel> Save(CancellationToken cancellationToken)
    {
        try
        {
            Entity = _appDb.CalendarRepository.GetTournamentByGuid(_guid);
            IsEntityFound = Entity != null;
            if (Entity == null) return this;

            PossibleDuplicateFound = await _appDb.CalendarRepository.GetPossibleDuplicate(Entity, cancellationToken);
            if (PossibleDuplicateFound != null) return this;

            // only save date if not already approved
            if (Entity.ApprovedOn.HasValue)
            {
                SaveSuccessFul = true;
                return this;
            }

            Entity.ApprovedOn = DateTime.Now;
            SaveSuccessFul = await _appDb.CalendarRepository.Save(Entity, cancellationToken);
        }
        catch (Exception ex)
        {
            Exception = ex;
        }

        return this;
    }
}
