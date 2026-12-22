using TournamentCalendar.Data;

namespace TournamentCalendar.Models.InfoService;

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
    public Exception? Exception { get; private set; }

    public async Task<ApproveModel> Save(CancellationToken cancellationToken)
    {
        try
        {
            var registration = _appDb.InfoServiceRepository.GetRegistrationByGuid(_guid);
            IsEntityFound = registration != null;
            if (registration == null) return this;

            // only save date if not already approved
            if (registration.ConfirmedOn.HasValue)
            {
                SaveSuccessFul = true;
                return this;
            }

            registration.ConfirmedOn = DateTime.Now;
            SaveSuccessFul = await _appDb.InfoServiceRepository.Save(registration, cancellationToken);
        }
        catch (Exception ex)
        {
            Exception = ex;
        }

        return this;
    }
}
