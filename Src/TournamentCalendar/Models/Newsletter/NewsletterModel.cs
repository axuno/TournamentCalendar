using TournamentCalendar.Data;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Models.Calendar;
using MailMergeLib;
using TournamentCalendar.Services;

namespace TournamentCalendar.Models.Newsletter;

public class NewsletterModel
{
    private readonly IAppDb _appDb;
    private readonly UserLocation _userLocation;
    private IReadOnlyList<Tournament> _tournaments = [];
    private IReadOnlyList<TournamentSurface> _surfaces = [];
    private IReadOnlyList<PlayingAbility> _playingAbilities = [];

    public NewsletterModel(IAppDb appDb, UserLocation userLocation)
    {
        _appDb = appDb;
        _userLocation = userLocation;
    }

    public async Task<NewsletterModel> InitializeAndLoad(CancellationToken cancellationToken)
    {
        Newsletters = await _appDb.SentNewsletterRepository.GetLastNewsletters(cancellationToken);

        if (Newsletters.Count == 0)
        {
            await SaveFirstRecord(cancellationToken);
            Newsletters = await _appDb.SentNewsletterRepository.GetLastNewsletters(cancellationToken);
        }
            
        // Newsletters are ordered newest first
        LastSendDate = Newsletters.First().StartedOn;
        await LoadCalendarEntitiesSinceLastSend(cancellationToken);
        return this;
    }

    private async Task SaveFirstRecord(CancellationToken cancellationToken)
    {
        var now = DateTime.Now;
        var nl = new SentNewsletter
        {
            StartedOn = now,
            CompletedOn = now,
            NumOfTournaments = 0,
            NumOfRecipients = 0
        };

        await _appDb.SentNewsletterRepository.Add(nl, cancellationToken);
    }

    private async Task LoadCalendarEntitiesSinceLastSend(CancellationToken cancellationToken)
    {
        _surfaces = await _appDb.CalendarRepository.GetSurfaces(cancellationToken);
        _playingAbilities = await _appDb.CalendarRepository.GetPlayingAbilities(cancellationToken);
        _tournaments = await _appDb.CalendarRepository.GetActiveTournaments(LastSendDate, cancellationToken);
    }

    public IReadOnlyList<SentNewsletter> Newsletters { get; private set; } = [];

    public ICollection<CalendarEntityDisplayModel> GetCalendarDisplayModel() =>
        _tournaments
            .Select(t => new CalendarEntityDisplayModel(t, _userLocation, _surfaces, _playingAbilities)).ToList();

    public DateTime LastSendDate { get; private set; }

    public async Task<ICollection<MailMergeAddress>> GetRecipients()
    {
        var subs = await _appDb.InfoServiceRepository.GetActiveSubscribers(CancellationToken.None);
        return subs.Select(s => new MailMergeAddress(MailAddressType.To, s.Email)).ToArray();
    }
}
