using TournamentCalendar.Data;

namespace TournamentCalendar.Models.InfoService;

public class UnsubscribeModel
{
    private readonly IAppDb _appDb;

    public UnsubscribeModel(IAppDb appDb, string guid)
    {
        _appDb = appDb;
        Guid = guid;
        SaveSuccessFul = IsEntityFound = false;
    }

    public string Guid { get; private set; }
    public bool SaveSuccessFul { get; set; }
    public bool IsEntityFound { get; set; }
    public Exception? Exception { get; set; }

    public static bool IsGuid(string guid)
    {
        return System.Guid.TryParse(guid, out _);
    }

    public async Task<UnsubscribeModel> Delete(CancellationToken cancellationToken)
    {
        SaveSuccessFul = false;

        try
        {
            var registration = _appDb.InfoServiceRepository.GetRegistrationByGuid(Guid);
            IsEntityFound = registration != null;
            if (registration == null) return this;

            SaveSuccessFul = await _appDb.InfoServiceRepository.Delete(registration.Id, cancellationToken);
        }
        catch (Exception ex)
        {
            Exception = ex;
        }

        return this;
    }
}
