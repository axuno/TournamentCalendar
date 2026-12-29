using TournamentCalendar.Data;
using TournamentCalendar.Models.Newsletter;
using TournamentCalendar.Services;

namespace TournamentCalendar.Controllers;

[Route("nl")]
public class Newsletter : ControllerBase
{
    private readonly IAppDb _appDb; // NOSONAR - used when Show is re-enabled
    private readonly UserLocation _userLocation; // NOSONAR - used when Show is re-enabled

    public Newsletter(IAppDb appDb, UserLocationService locationService)
    {
        _appDb = appDb;
        _userLocation = locationService.GetLocation();
    }

    [HttpGet("show")]
    public async Task<IActionResult> Show(CancellationToken cancellationToken)
    {
        return await Task.FromResult(Content("show"));
    }

    [HttpGet("send")]
    public async Task<IActionResult> Send(CancellationToken cancellationToken)
    {
        return await Task.FromResult(Content("send"));
    }
}
