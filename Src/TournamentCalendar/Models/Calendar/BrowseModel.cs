using TournamentCalendar.Data;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Services;

namespace TournamentCalendar.Models.Calendar;

public class BrowseModel
{
    private readonly IAppDb _appDb;
    private readonly UserLocation _userLocation;
    private IReadOnlyList<Tournament> _tournaments = [];
    private IReadOnlyList<TournamentSurface> _surfaces = [];
    private IReadOnlyList<PlayingAbility> _playingAbilities = [];

    public BrowseModel(IAppDb appDb, UserLocation userLocation)
    {
        _appDb = appDb;
        _userLocation = userLocation;
    }

    public async Task Load(CancellationToken cancellationToken)
    {
        IsFiltered = false;
        _tournaments = await _appDb.CalendarRepository.GetActiveTournaments(cancellationToken);
        await LoadDescriptions(cancellationToken);
    }

    public async Task Load(long id, CancellationToken cancellationToken)
    {
        IsFiltered = true;
        var tournament = await _appDb.CalendarRepository.GetActiveTournament(id, cancellationToken)
                         ?? throw new ArgumentOutOfRangeException(nameof(id), id, "No entry found.");
        _tournaments = [tournament];
        await LoadDescriptions(cancellationToken);
    }

    private async Task LoadDescriptions(CancellationToken cancellationToken)
    {
        _surfaces = await _appDb.CalendarRepository.GetSurfaces(cancellationToken);
        _playingAbilities = await _appDb.CalendarRepository.GetPlayingAbilities(cancellationToken);
    }

    public bool IsFiltered { get; private set; }

    public int Count => _tournaments.Count;

    public IEnumerable<CalendarEntityDisplayModel> DisplayModel =>
        _tournaments.Select(t => new CalendarEntityDisplayModel(t, _userLocation, _surfaces, _playingAbilities));

    public bool IsGeoSpacial()
    {
        return DisplayModel.Any(m => m.IsGeoSpatial());
    }
}
