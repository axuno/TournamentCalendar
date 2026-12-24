using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TournamentCalendar.Data.Ef.Entities;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;

namespace TournamentCalendar.Data.Ef;

/// <summary>
/// EF Core implementation of <see cref="ICalendarRepository"/>.
/// Updates fetch the stored entity first and then apply the values, so only the changed columns are written.
/// </summary>
public class CalendarRepository : ICalendarRepository
{
    private readonly AppDbContext _dbContext;

    public CalendarRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Tournament? GetTournamentByGuid(string guid)
    {
        var entry = _dbContext.CalendarEntries
            .AsNoTracking()
            .FirstOrDefault(c => c.Guid == guid);

        return entry == null ? null : ToModel(entry);
    }

    public async Task<IReadOnlyList<Tournament>> GetActiveTournaments(CancellationToken cancellationToken)
    {
        var entries = await ActiveEntries().ToListAsync(cancellationToken);
        return entries.Select(ToModel).ToList();
    }

    public async Task<IReadOnlyList<Tournament>> GetActiveTournaments(DateTime modifiedSince, CancellationToken cancellationToken)
    {
        var entries = await ActiveEntries()
            .Where(c => c.ModifiedOn >= modifiedSince)
            .ToListAsync(cancellationToken);

        return entries.Select(ToModel).ToList();
    }

    public async Task<Tournament?> GetActiveTournament(long id, CancellationToken cancellationToken)
    {
        var entry = await ActiveEntries()
            .Where(c => c.Id == id)
            .FirstOrDefaultAsync(cancellationToken);

        return entry == null ? null : ToModel(entry);
    }

    public async Task<IReadOnlyList<Tournament>> GetActiveOrDeletedTournaments(DateTime from, CancellationToken cancellationToken)
    {
        var fromDate = from.Date;
        var entries = await _dbContext.CalendarEntries
            .AsNoTracking()
            .Where(c => c.DateFrom >= fromDate && c.ApprovedOn != null)
            .ToListAsync(cancellationToken);

        return entries.Select(ToModel).ToList();
    }

    public async Task<Tournament?> GetPossibleDuplicate(Tournament tournament, CancellationToken cancellationToken)
    {
        var date = tournament.DateFrom.Date;
        var query = _dbContext.CalendarEntries
            .AsNoTracking()
            .Where(c => c.DateFrom.Date == date
                        && c.CountryId == tournament.CountryId
                        && c.PostalCode == tournament.PostalCode
                        && c.SurfaceId == tournament.Surface
                        && c.NumPlayersMale == tournament.NumPlayersMale
                        && c.NumPlayersFemale == tournament.NumPlayersFemale
                        && c.ApprovedOn != null
                        && c.DeletedOn == null);

        if (tournament.Id != 0)
        {
            // Exclude by Id, not Guid: a NULL Guid would make a Guid comparison skip the row
            query = query.Where(c => c.Id != tournament.Id);
        }

        var duplicate = await query.FirstOrDefaultAsync(cancellationToken);
        return duplicate == null ? null : ToModel(duplicate);
    }

    public async Task<IReadOnlyList<TournamentSurface>> GetSurfaces(CancellationToken cancellationToken)
    {
        var entries = await _dbContext.Surfaces.AsNoTracking().ToListAsync(cancellationToken);
        return entries.Select(ToSurface).ToList();
    }

    public async Task<IReadOnlyList<PlayingAbility>> GetPlayingAbilities(CancellationToken cancellationToken)
    {
        var entries = await _dbContext.PlayingAbilities.AsNoTracking().ToListAsync(cancellationToken);
        return entries.Select(ToPlayingAbility).ToList();
    }

    public async Task<bool> Save(Tournament tournament, CancellationToken cancellationToken)
    {
        if (tournament.Id == 0)
        {
            var entry = new CalendarEntry();
            ApplyTo(tournament, entry);
            _dbContext.CalendarEntries.Add(entry);
            await _dbContext.SaveChangesAsync(cancellationToken);

            tournament.Id = entry.Id;
            return true;
        }

        var stored = await _dbContext.CalendarEntries
            .FirstOrDefaultAsync(c => c.Id == tournament.Id, cancellationToken);

        if (stored == null) return false;

        ApplyTo(tournament, stored);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private IQueryable<CalendarEntry> ActiveEntries()
    {
        // Captured once, so the query does not depend on how DateTime.Today is translated
        var today = DateTime.Today.Date;

        return _dbContext.CalendarEntries
            .AsNoTracking()
            .Where(c => c.DateFrom > today && c.ApprovedOn != null && c.DeletedOn == null)
            .OrderBy(c => c.DateFrom);
    }

    /// <summary>
    /// The table contains NULL as well as empty texts, and the model does not distinguish them.
    /// A stored text is kept if it is equal, and an empty text is stored as NULL in nullable columns.
    /// </summary>
    private static string? NullableText(string? stored, string value)
    {
        if ((stored ?? string.Empty) == value) return stored;
        return value.Length == 0 ? null : value;
    }

    private static void ApplyTo(Tournament tournament, CalendarEntry entry)
    {
        entry.Guid = NullableText(entry.Guid, tournament.Guid);
        entry.TournamentName = tournament.TournamentName;
        entry.DateFrom = tournament.DateFrom;
        entry.DateTo = tournament.DateTo;
        entry.ClosingDate = tournament.ClosingDate;
        entry.Venue = NullableText(entry.Venue, tournament.Venue);
        entry.CountryId = tournament.CountryId;
        entry.PostalCode = NullableText(entry.PostalCode, tournament.PostalCode);
        entry.City = NullableText(entry.City, tournament.City);
        entry.Street = NullableText(entry.Street, tournament.Street);
        entry.Longitude = tournament.Longitude;
        entry.Latitude = tournament.Latitude;
        entry.NumOfTeams = tournament.NumOfTeams;
        entry.NumPlayersMale = tournament.NumPlayersMale;
        entry.IsMinPlayersMale = tournament.IsMinPlayersMale;
        entry.NumPlayersFemale = tournament.NumPlayersFemale;
        entry.IsMinPlayersFemale = tournament.IsMinPlayersFemale;
        entry.SurfaceId = tournament.Surface;
        entry.PlayingAbilityFromId = tournament.PlayingAbilityFrom;
        entry.PlayingAbilityToId = tournament.PlayingAbilityTo;
        entry.EntryFee = tournament.EntryFee;
        entry.Bond = tournament.Bond;
        entry.Info = NullableText(entry.Info, tournament.Info);
        entry.Organizer = NullableText(entry.Organizer, tournament.Organizer);
        entry.ContactAddress = NullableText(entry.ContactAddress, tournament.ContactAddress);
        entry.Email = NullableText(entry.Email, tournament.Email);
        entry.Website = NullableText(entry.Website, tournament.Website);
        entry.PostedByName = NullableText(entry.PostedByName, tournament.PostedByName);
        entry.PostedByEmail = NullableText(entry.PostedByEmail, tournament.PostedByEmail);
        entry.PostedByPassword = NullableText(entry.PostedByPassword, tournament.PostedByPassword);
        entry.AttachmentFile = NullableText(entry.AttachmentFile, tournament.AttachmentFile);
        entry.Special = NullableText(entry.Special, tournament.Special);
        entry.ApprovedOn = tournament.ApprovedOn;
        entry.DeletedOn = tournament.DeletedOn;
        entry.CreatedByUser = NullableText(entry.CreatedByUser, tournament.CreatedByUser);
        entry.CreatedOn = tournament.CreatedOn;
        entry.ModifiedOn = tournament.ModifiedOn;
    }

    private static Tournament ToModel(CalendarEntry entry)
    {
        // Optional texts are empty instead of NULL.
        return new Tournament
        {
            Id = entry.Id,
            Guid = entry.Guid ?? string.Empty,
            TournamentName = entry.TournamentName,
            DateFrom = entry.DateFrom,
            DateTo = entry.DateTo,
            ClosingDate = entry.ClosingDate,
            Venue = entry.Venue ?? string.Empty,
            CountryId = entry.CountryId,
            PostalCode = entry.PostalCode ?? string.Empty,
            City = entry.City ?? string.Empty,
            Street = entry.Street ?? string.Empty,
            Longitude = entry.Longitude,
            Latitude = entry.Latitude,
            NumOfTeams = entry.NumOfTeams,
            NumPlayersMale = entry.NumPlayersMale,
            IsMinPlayersMale = entry.IsMinPlayersMale,
            NumPlayersFemale = entry.NumPlayersFemale,
            IsMinPlayersFemale = entry.IsMinPlayersFemale,
            Surface = entry.SurfaceId,
            PlayingAbilityFrom = entry.PlayingAbilityFromId,
            PlayingAbilityTo = entry.PlayingAbilityToId,
            EntryFee = entry.EntryFee,
            Bond = entry.Bond,
            Info = entry.Info ?? string.Empty,
            Organizer = entry.Organizer ?? string.Empty,
            ContactAddress = entry.ContactAddress ?? string.Empty,
            Email = entry.Email ?? string.Empty,
            Website = entry.Website ?? string.Empty,
            PostedByName = entry.PostedByName ?? string.Empty,
            PostedByEmail = entry.PostedByEmail ?? string.Empty,
            PostedByPassword = entry.PostedByPassword ?? string.Empty,
            AttachmentFile = entry.AttachmentFile ?? string.Empty,
            Special = entry.Special ?? string.Empty,
            ApprovedOn = entry.ApprovedOn,
            DeletedOn = entry.DeletedOn,
            CreatedByUser = entry.CreatedByUser ?? string.Empty,
            CreatedOn = entry.CreatedOn,
            ModifiedOn = entry.ModifiedOn
        };
    }

    private static TournamentSurface ToSurface(TournamentSurfaceEntry entry)
    {
        return new TournamentSurface
        {
            Id = entry.Id,
            Description = entry.Description
        };
    }

    private static PlayingAbility ToPlayingAbility(PlayingAbilityEntry entry)
    {
        return new PlayingAbility
        {
            Strength = entry.Strength,
            Description = entry.Description
        };
    }
}
