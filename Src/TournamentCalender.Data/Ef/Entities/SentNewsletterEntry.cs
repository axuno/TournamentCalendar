using System;

namespace TournamentCalendar.Data.Ef.Entities;

/// <summary>
/// The persistence model of dbo.SentNewsletters.
/// </summary>
public class SentNewsletterEntry
{
    public long Id { get; set; }

    public int NumOfTournaments { get; set; }

    public int NumOfRecipients { get; set; }

    public DateTime StartedOn { get; set; }

    public DateTime? CompletedOn { get; set; }
}
