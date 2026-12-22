using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Domain.Repositories;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

namespace TournamentCalendar.Data.LlbGen;

/// <summary>
/// Adapts <see cref="CalendarRepository"/> to the persistence-neutral <see cref="ICalendarRepository"/>.
/// </summary>
public class LlbGenCalendarRepository : ICalendarRepository
{
    private readonly CalendarRepository _repository;

    public LlbGenCalendarRepository(IDbContext dbContext)
    {
        _repository = new CalendarRepository(dbContext);
    }

    public Tournament? GetTournamentByGuid(string guid)
    {
        var entity = new CalendarEntity();
        return _repository.GetTournamentByGuid(entity, guid, CancellationToken.None) ? ToModel(entity) : null;
    }

    public async Task<IReadOnlyList<Tournament>> GetActiveTournaments(CancellationToken cancellationToken)
    {
        var entities = new EntityCollection<CalendarEntity>();
        await _repository.GetAllActiveTournaments(entities, cancellationToken);
        return entities.Select(ToModel).ToList();
    }

    public async Task<IReadOnlyList<Tournament>> GetActiveTournaments(DateTime modifiedSince, CancellationToken cancellationToken)
    {
        return (await _repository.GetActiveTournaments(modifiedSince, cancellationToken)).Select(ToModel).ToList();
    }

    public async Task<Tournament?> GetActiveTournament(long id, CancellationToken cancellationToken)
    {
        var entities = new EntityCollection<CalendarEntity>();
        await _repository.GetActiveTournaments(entities, id, cancellationToken);
        return entities.Select(ToModel).FirstOrDefault();
    }

    public async Task<IReadOnlyList<Tournament>> GetActiveOrDeletedTournaments(DateTime from, CancellationToken cancellationToken)
    {
        return (await _repository.GetActiveOrDeletedTournaments(from, cancellationToken)).Select(ToModel).ToList();
    }

    public async Task<Tournament?> GetPossibleDuplicate(Tournament tournament, CancellationToken cancellationToken)
    {
        // Only the values used for the comparison
        var entry = new CalendarEntity
        {
            IsNew = tournament.Id == 0,
            Id = tournament.Id,
            Guid = tournament.Guid,
            DateFrom = tournament.DateFrom,
            CountryId = tournament.CountryId,
            PostalCode = tournament.PostalCode,
            Surface = tournament.Surface,
            NumPlayersMale = tournament.NumPlayersMale,
            NumPlayersFemale = tournament.NumPlayersFemale
        };

        var duplicate = await _repository.GetPossibleDuplicate(entry, cancellationToken);
        return duplicate == null ? null : ToModel(duplicate);
    }

    public async Task<IReadOnlyList<TournamentSurface>> GetSurfaces(CancellationToken cancellationToken)
    {
        var surfaces = new EntityCollection<SurfaceEntity>();
        await _repository.GetTournamentRelationshipEntities(surfaces, new EntityCollection<PlayingAbilityEntity>(), cancellationToken);
        return surfaces.Select(s => new TournamentSurface { Id = s.Id, Description = s.Description }).ToList();
    }

    public async Task<IReadOnlyList<PlayingAbility>> GetPlayingAbilities(CancellationToken cancellationToken)
    {
        var abilities = new EntityCollection<PlayingAbilityEntity>();
        await _repository.GetTournamentRelationshipEntities(new EntityCollection<SurfaceEntity>(), abilities, cancellationToken);
        return abilities.Select(a => new PlayingAbility { Strength = a.Strength, Description = a.Description }).ToList();
    }

    public async Task<bool> Save(Tournament tournament, CancellationToken cancellationToken)
    {
        var entity = new CalendarEntity();
        // With the stored values loaded, only changed columns will be updated
        if (tournament.Id != 0
            && !_repository.FetchEntity(entity, new PredicateExpression(CalendarFields.Id == tournament.Id)))
        {
            return false;
        }

        SetText(entity, CalendarFields.Guid, tournament.Guid);
        SetText(entity, CalendarFields.TournamentName, tournament.TournamentName);
        entity.DateFrom = tournament.DateFrom;
        entity.DateTo = tournament.DateTo;
        entity.ClosingDate = tournament.ClosingDate;
        SetText(entity, CalendarFields.Venue, tournament.Venue);
        SetText(entity, CalendarFields.CountryId, tournament.CountryId);
        SetText(entity, CalendarFields.PostalCode, tournament.PostalCode);
        SetText(entity, CalendarFields.City, tournament.City);
        SetText(entity, CalendarFields.Street, tournament.Street);
        entity.Longitude = tournament.Longitude;
        entity.Latitude = tournament.Latitude;
        entity.NumOfTeams = tournament.NumOfTeams;
        entity.NumPlayersMale = tournament.NumPlayersMale;
        entity.IsMinPlayersMale = tournament.IsMinPlayersMale;
        entity.NumPlayersFemale = tournament.NumPlayersFemale;
        entity.IsMinPlayersFemale = tournament.IsMinPlayersFemale;
        entity.Surface = tournament.Surface;
        entity.PlayingAbilityFrom = tournament.PlayingAbilityFrom;
        entity.PlayingAbilityTo = tournament.PlayingAbilityTo;
        entity.EntryFee = tournament.EntryFee;
        entity.Bond = tournament.Bond;
        SetText(entity, CalendarFields.Info, tournament.Info);
        SetText(entity, CalendarFields.Organizer, tournament.Organizer);
        SetText(entity, CalendarFields.ContactAddress, tournament.ContactAddress);
        SetText(entity, CalendarFields.Email, tournament.Email);
        SetText(entity, CalendarFields.Website, tournament.Website);
        SetText(entity, CalendarFields.PostedByName, tournament.PostedByName);
        SetText(entity, CalendarFields.PostedByEmail, tournament.PostedByEmail);
        SetText(entity, CalendarFields.PostedByPassword, tournament.PostedByPassword);
        SetText(entity, CalendarFields.AttachmentFile, tournament.AttachmentFile);
        SetText(entity, CalendarFields.Special, tournament.Special);
        entity.ApprovedOn = tournament.ApprovedOn;
        entity.DeletedOn = tournament.DeletedOn;
        SetText(entity, CalendarFields.CreatedByUser, tournament.CreatedByUser);
        entity.CreatedOn = tournament.CreatedOn;
        entity.ModifiedOn = tournament.ModifiedOn;

        if (!await _repository.Save(entity, true, cancellationToken)) return false;

        tournament.Id = entity.Id;
        return true;
    }

    /// <summary>
    /// The table contains NULL as well as empty texts, and the model does not distinguish them.
    /// So a stored text is only touched if it is really different.
    /// </summary>
    private static void SetText(CalendarEntity entity, EntityField2 field, string value)
    {
        var storedValue = entity.Fields[field.FieldIndex].CurrentValue as string ?? string.Empty;
        if (!entity.IsNew && value == storedValue) return;

        entity.SetNewFieldValue(field.FieldIndex, value.Length == 0 && field.IsNullable ? null : value);
    }

    private static Tournament ToModel(CalendarEntity entity)
    {
        // The text properties of the entity return an empty string for NULL
        return new Tournament
        {
            Id = entity.Id,
            Guid = entity.Guid,
            TournamentName = entity.TournamentName,
            DateFrom = entity.DateFrom,
            DateTo = entity.DateTo,
            ClosingDate = entity.ClosingDate,
            Venue = entity.Venue,
            CountryId = entity.CountryId,
            PostalCode = entity.PostalCode,
            City = entity.City,
            Street = entity.Street,
            Longitude = entity.Longitude,
            Latitude = entity.Latitude,
            NumOfTeams = entity.NumOfTeams,
            NumPlayersMale = entity.NumPlayersMale,
            IsMinPlayersMale = entity.IsMinPlayersMale,
            NumPlayersFemale = entity.NumPlayersFemale,
            IsMinPlayersFemale = entity.IsMinPlayersFemale,
            Surface = entity.Surface,
            PlayingAbilityFrom = entity.PlayingAbilityFrom,
            PlayingAbilityTo = entity.PlayingAbilityTo,
            EntryFee = entity.EntryFee,
            Bond = entity.Bond,
            Info = entity.Info,
            Organizer = entity.Organizer,
            ContactAddress = entity.ContactAddress,
            Email = entity.Email,
            Website = entity.Website,
            PostedByName = entity.PostedByName,
            PostedByEmail = entity.PostedByEmail,
            PostedByPassword = entity.PostedByPassword,
            AttachmentFile = entity.AttachmentFile,
            Special = entity.Special,
            ApprovedOn = entity.ApprovedOn,
            DeletedOn = entity.DeletedOn,
            CreatedByUser = entity.CreatedByUser,
            CreatedOn = entity.CreatedOn,
            ModifiedOn = entity.ModifiedOn
        };
    }
}
