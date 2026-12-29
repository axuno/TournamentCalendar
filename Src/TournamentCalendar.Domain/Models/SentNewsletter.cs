namespace TournamentCalendar.Domain.Models;

public class SentNewsletter
{
    public long Id { get; set; }

    public int NumOfTournaments { get; set; }

    public int NumOfRecipients { get; set; }

    public DateTime StartedOn { get; set; }

    public DateTime? CompletedOn { get; set; }
}
