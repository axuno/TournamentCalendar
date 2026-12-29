using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Primitives;
using TournamentCalendar.Resources;
using TournamentCalendar.Data;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Library;

namespace TournamentCalendar.Models.Calendar;

public enum EditMode
{
    New, Change
}

[ModelMetadataType(typeof (TournamentCalendarMetadata))]
public class EditModel : Tournament, IValidatableObject
{
    private static readonly PropertyInfo[] TextProperties = Array.FindAll(typeof(Tournament).GetProperties(), p => p.PropertyType == typeof(string));

    private const long UnlimitedPlayingAbility = 99;

    // Posted dates and times which could not be read, by property name. The properties return them, so that validation rejects them.
    private readonly Dictionary<string, string> _unreadableTexts = [];
    private IAppDb? _appDb;
    // The tournament as stored in the database, or null if the model is not loaded from there
    private Tournament? _storedTournament;
    private IReadOnlyList<TournamentSurface> _surfaces = [];
    private IReadOnlyList<PlayingAbility> _playingAbilities = [];

    public EditModel()
    {
        base.DateFrom = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, 9, 0, 0).AddDays(2);
        base.DateTo = base.DateFrom.AddHours(9);
        base.ClosingDate = base.DateFrom.Date.AddDays(-1);
        base.NumPlayersFemale = base.NumPlayersMale = 3;
        base.EntryFee = base.Bond = 0;
        base.NumOfTeams = 0;
        base.PlayingAbilityFrom = base.PlayingAbilityTo = 1;
        base.Surface = 1;
        base.ApprovedOn = null;
        base.DeletedOn = null;
        base.Special = string.Empty;
    }

    public bool IsNew => Id == 0;

    public async Task<EditModel> Initialize(IAppDb appDb, CancellationToken cancellationToken)
    {
        _appDb = appDb;
        _surfaces = await _appDb.CalendarRepository.GetSurfaces(cancellationToken);
        _playingAbilities = await _appDb.CalendarRepository.GetPlayingAbilities(cancellationToken);
        return this;
    }

    public bool LoadTournament(string guid)
    {
        var tournament = _appDb!.CalendarRepository.GetTournamentByGuid(guid);
        if (tournament == null) return false;

        _storedTournament = tournament;
        CopyFrom(tournament);
        return true;
    }

    public bool TryRefetchEntity()
    {
        return string.IsNullOrWhiteSpace(Guid) || LoadTournament(Guid);
    }

    /// <summary>
    /// Loads the stored values which the form displays, but which are not posted.
    /// </summary>
    public void LoadStoredStatus()
    {
        var tournament = _appDb!.CalendarRepository.GetTournamentByGuid(Guid);
        if (tournament == null) return;

        ModifiedOn = tournament.ModifiedOn;
        ApprovedOn = tournament.ApprovedOn;
        DeletedOn = tournament.DeletedOn;
    }

    public async Task<bool> TryGetLongitudeLatitude(GoogleConfiguration googleConfig)
    {
        if (_storedTournament != null)
        {
            var isSameAddress = CountryId == _storedTournament.CountryId && PostalCode == _storedTournament.PostalCode &&
                                City == _storedTournament.City && Street == _storedTournament.Street;

            if (isSameAddress && _storedTournament is { Latitude: not null, Longitude: not null }) return true;

            // The coordinates of the old address are wrong for the new one. If the request fails, it is repeated with the next save.
            if (!isSameAddress) Latitude = Longitude = null;
        }

        try
        {
            // try to get longitude and latitude by Google Maps API
            var completeAddress = string.Join(", ", PostalCode, City, Street);
            var location = await Axuno.Tools.GeoSpatial.GoogleGeo.GetLocation(CountryId, completeAddress, googleConfig.ServiceApiKey, TimeSpan.FromSeconds(15));
            if (location.GeoLocation.Latitude != null && location.GeoLocation.Latitude.Degrees > 1 && location.GeoLocation.Longitude?.Degrees > 1)
            {
                Longitude = location.GeoLocation.Longitude.TotalDegrees;
                Latitude = location.GeoLocation.Latitude.TotalDegrees;
            }
        }
        catch (Exception)
        {
            return false;
        }

        return true;
    }

    public EditMode? EditMode
    { get; set; }


    /// <summary>
    /// DateFrom (date part). The date and time parts are taken from 2 different text boxes
    /// </summary>
    public string DateFromText
    {
        get
        {
            return _unreadableTexts.GetValueOrDefault(nameof(DateFromText)) ?? DateFrom.ToShortDateString();
        }
        set
        {
            if (TryReadDate(value, nameof(DateFromText), out var date))
                DateFrom = date + DateFrom.TimeOfDay;
        }
    }

    /// <summary>
    /// DateTo (date part). The date and time parts are taken from 2 different text boxes
    /// </summary>
    public string DateToText
    {
        get
        {
            return _unreadableTexts.GetValueOrDefault(nameof(DateToText)) ?? DateTo.ToShortDateString();
        }
        set
        {
            if (TryReadDate(value, nameof(DateToText), out var date))
                DateTo = date + DateTo.TimeOfDay;
        }
    }

    /// <summary>
    /// TimeFrom (time part). The date and time parts are taken from 2 different text boxes
    /// </summary>
    public string TimeFrom
    {
        get
        {
            return _unreadableTexts.GetValueOrDefault(nameof(TimeFrom)) ?? DateFrom.ToShortTimeString();
        }
        set
        {
            if (TryReadTime(value, nameof(TimeFrom), out var time))
                DateFrom = DateFrom.Date + time;
        }
    }

    /// <summary>
    /// TimeTo (time part). The date and time parts are taken from 2 different text boxes
    /// </summary>
    public string TimeTo
    {
        get
        {
            return _unreadableTexts.GetValueOrDefault(nameof(TimeTo)) ?? DateTo.ToShortTimeString();
        }
        set
        {
            if (TryReadTime(value, nameof(TimeTo), out var time))
                DateTo = DateTo.Date + time;
        }
    }

    public string ClosingDateText
    {
        get
        {
            return _unreadableTexts.GetValueOrDefault(nameof(ClosingDateText)) ?? ClosingDate.ToShortDateString();
        }
        set
        {
            if (TryReadDate(value, nameof(ClosingDateText), out var date))
                ClosingDate = date;
        }
    }

    private bool TryReadDate(string? value, string propertyName, out DateTime date)
    {
        var isReadable = DateTime.TryParse(value, CultureInfo.CurrentCulture, out date);
        date = date.Date;
        RememberUnreadableText(value, propertyName, isReadable);
        return isReadable;
    }

    private bool TryReadTime(string? value, string propertyName, out TimeSpan time)
    {
        // A number without colon would be read as days
        var isReadable = TimeSpan.TryParse(value, CultureInfo.InvariantCulture, out time) && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);
        RememberUnreadableText(value, propertyName, isReadable);
        return isReadable;
    }

    private void RememberUnreadableText(string? value, string propertyName, bool isReadable)
    {
        if (isReadable)
            _unreadableTexts.Remove(propertyName);
        else
            _unreadableTexts[propertyName] = value ?? string.Empty;
    }

    public int? MinMaxFemale
    {
        get
        {
            return IsMinPlayersFemale ? 1 : IsMinPlayersMale ? 2 : 0;
        }
        set
        {
            switch (value)
            {
                case 0:
                    IsMinPlayersFemale = false;
                    IsMinPlayersMale = false;
                    break;
                case 1:
                    IsMinPlayersFemale = true;
                    IsMinPlayersMale = false;
                    break;
                case 2:
                    IsMinPlayersFemale = false;
                    IsMinPlayersMale = true;
                    break;
            }
        }
    }

    public int? MinMaxMale
    {
        get
        {
            return IsMinPlayersMale ? 1 : IsMinPlayersFemale ? 2 : 0;
        }
        set
        {
            switch (value)
            {
                case 0:
                    IsMinPlayersFemale = false;
                    IsMinPlayersMale = false;
                    break;
                case 1:
                    IsMinPlayersFemale = false;
                    IsMinPlayersMale = true;
                    break;
                case 2:
                    IsMinPlayersFemale = true;
                    IsMinPlayersMale = false;
                    break;
            }
        }
    }

    /// <summary>
    /// The question to the user is asked in a way, that clicking the checkbox
    /// means to toggle the approval status:
    /// if (ShowTournament) { "Click to hide the tournament" } else { "Click to show the tournament" }
    /// </summary>
#pragma warning disable S6964
    public bool ShowTournament
    {
        get
        {
            // Must be approved and not deleted
            return base.ApprovedOn.HasValue && !base.DeletedOn.HasValue;
        }
        set
        {
            if (IsNew)
            {
                // Without approval, the link in the email must be used
                base.ApprovedOn = value ? DateTime.Now : null;
                base.DeletedOn = null;
            }
            else
            {
                // The form can only be opened with the link in the email, so it's always approved
                base.ApprovedOn ??= DateTime.Now;
                // Set deletion date, if tournament shall not be displayed
                base.DeletedOn = value ? null : DateTime.Now;
            }
        }
    }
#pragma warning restore S6964

    public string Captcha { get; set; } = string.Empty;

    public IEnumerable<SelectListItem> GetMinMaxPlayerList()
    {
        return new List<SelectListItem>(3)
        {
            new() {Value = "0", Text = "genau"},
            new() {Value = "1", Text = "mindestens"},
            new() {Value = "2", Text = "maximal"}
        };
    }

    public async Task<IEnumerable<SelectListItem>> GetCountriesList(CancellationToken cancellationToken)
    {
        var countryIds = new[] { "DE", "AT", "CH", "LI", "IT", "NL", "BE", "LU", "FR", "PL", "DK", "CZ", "SK" };

        var countries = await _appDb!.CountriesRepository.GetCountriesList(countryIds, cancellationToken);

        // add to countries list in the sequence of countryIds array
        return countryIds.Select(id => countries.First(c => c.Id == id)).Select(
            item => new SelectListItem {Value = item.Id, Text = item.Name}).ToList();
    }

    public IEnumerable<SelectListItem> GetPlayingAbilityList()
    {
        return _playingAbilities.Select(pa => new SelectListItem() {Value = pa.Strength.ToString(), Text = pa.Description}).ToList();
    }

    public IEnumerable<SelectListItem> GetSurfaceList()
    {
        return _surfaces.Select(pa => new SelectListItem() { Value = pa.Id.ToString(), Text = pa.Description }).ToList();
    }

    public string GetSurfaceDescription(long surfaceId)
    {
        return _surfaces.First(s => s.Id == surfaceId).Description;
    }

    public void Normalize(ModelStateDictionary modelState)
    {
        /*
         * ASP.NET MVC assumes that if you’re rendering a View in response to an HTTP POST, 
         * and you’re using the Html Helpers, then you are most likely to be redisplaying a 
         * form that has failed validation. Therefore, the Html Helpers actually check in ModelState 
         * for the value to display in a field BEFORE they look in the Model. This enables them to 
         * redisplay erroneous data that was entered by the user, and a matching error message if needed.
         * BUT this way normalized values could not be shown to the user.
        */

        Normalize();
        foreach (var property in TextProperties)
        {
            var fieldName = property.Name;

            // if the field names exists and there was no error, 
            // for this field, then set the value from the Model to ModelState
            if (modelState[fieldName]?.Errors.Count == 0 && modelState[fieldName]?.RawValue != null)
                modelState.SetModelValue(fieldName, new ValueProviderResult(new StringValues((string?) property.GetValue(this)), CultureInfo.InvariantCulture));
        }
    }


    public void Normalize()
    {
        // if we don't know when to start, we also don't know when to end
        var timeUnknown = new TimeSpan(0, 0, 0);
        if (DateFrom.TimeOfDay == timeUnknown)
            DateTo = DateTo.Date + timeUnknown;

        // swap from/to date if necessary
        if (DateTo.TimeOfDay != timeUnknown && DateFrom > DateTo)
        {
            (DateFrom, DateTo) = (DateTo, DateFrom);
        }

        // swap from/to playing ability if necessary, but "unlimited to X" is not the same as "X to unlimited"
        if (PlayingAbilityFrom != UnlimitedPlayingAbility && PlayingAbilityFrom > PlayingAbilityTo)
        {
            (PlayingAbilityFrom, PlayingAbilityTo) = (PlayingAbilityTo, PlayingAbilityFrom);
        }

        // if male or female numbers are minimum, the other one is no minimum
        if (IsMinPlayersFemale)
            IsMinPlayersMale = false;

        if (IsMinPlayersMale)
            IsMinPlayersFemale = false;

        if (!string.IsNullOrEmpty(Website) && !Website.StartsWith("http://") && !Website.StartsWith("https://"))
            Website = "https://" + Website;

			
        // Trim and strip html tags for all string fields
        foreach (var property in TextProperties)
        {
            var text = (string?) property.GetValue(this) ?? string.Empty;
            property.SetValue(this, Axuno.Tools.String.StringHelper.StripTags(text).Trim());
        }
    }

    public async Task<Tournament?> GetPossibleDuplicate(CancellationToken cancellationToken)
    {
        // It is expected that the model is normalized before calling this method.
        return await _appDb!.CalendarRepository.GetPossibleDuplicate(this, cancellationToken);
    }


    public async Task<Shared.ConfirmModel<Tournament>> Save(CancellationToken cancellationToken)
    {
        if (IsNew)
        {
            Guid = System.Guid.NewGuid().ToString("N");
            CreatedOn = ModifiedOn = DateTime.Now;
        }
        else if (_storedTournament == null || !HasSameValuesAs(_storedTournament))
        {
            ModifiedOn = DateTime.Now;
        }

        var confirmModel = new Models.Shared.ConfirmModel<Tournament> { SaveSuccessful = false, Entity = this};

        try
        {
            confirmModel.SaveSuccessful = await _appDb!.CalendarRepository.Save(this, cancellationToken);
        }
        catch (Exception ex)
        {
            confirmModel.Exception = ex;
        }

        return confirmModel;
    }

    [Bind("Guid, Special, TournamentName, DateFromText, DateToText, TimeFrom, TimeTo, ClosingDateText, Venue, CountryId, PostalCode, City, Street, " +
          "Longitude, Latitude, NumOfTeams, NumPlayersMale, MinMaxFemale, NumPlayersFemale, MinMaxMale, " +
          "Surface, PlayingAbilityFrom, PlayingAbilityTo, EntryFee, Bond, Info, Organizer, ContactAddress, " +
          "Email, Website, PostedByName, PostedByEmail, PostedByPassword, ShowTournament, Captcha"
    )]
    public class TournamentCalendarMetadata
    {
        private const string TooLongMessage = "'{0}' darf höchstens {1} Zeichen lang sein";

        [HiddenInput]
        [MaxLength(Tournament.GuidMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Guid { get; set; }

        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Display(Name="Turniername")]
        [MaxLength(Tournament.TournamentNameMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? TournamentName { get; set; }

        [Display(Name="Spezialangaben")]
        [MaxLength(Tournament.SpecialMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Special { get; set; }

        [ValidateDateFormat]
        [ValidateDate]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:d}")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Display(Name="Datum von")]
        public string? DateFromText { get; set; }

        [ValidateDateFormat]
        [ValidateDate]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:d}")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Display(Name="Datum bis")]
        public string? DateToText { get; set; }

        [RegularExpression("([0-1]{0,1}[0-9]|[2][0-3]):([0-5][0-9])", ErrorMessage = "'{0}' hat ungültiges Format")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Display(Name="Uhrzeit von")]
        public string? TimeFrom { get; set; }

        [RegularExpression("([0-1]{0,1}[0-9]|[2][0-3]):([0-5][0-9])", ErrorMessage = "'{0}' hat ungültiges Format")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Display(Name="Uhrzeit bis")]
        public string? TimeTo { get; set; }

        [ValidateClosingDate("DateFromText")]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:d}")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Display(Name="Anmeldeschluss")]
        public string? ClosingDateText { get; set; }

        [Display(Name="Anzahl Damen")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Range(0, 6, ErrorMessage = "'{0}' zwischen {1} und {2}")]
        public int NumPlayersFemale { get; set; }

        [Display(Name="Anzahl Herren")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Range(0, 6, ErrorMessage = "'{0}' zwischen {1} und {2}")]
        public int NumPlayersMale { get; set; }

        [Display(Name="Anzahl Teams")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Range(0, 998, ErrorMessage = "'{0}' zwischen {1} und {2}")]
        public int NumOfTeams { get; set; }

        [Display(Name = "Spielstärke von")]
        public long PlayingAbilityFrom { get; set; }

        [Display(Name = "Spielstärke bis")]
        public long PlayingAbilityTo { get; set; }

        [Display(Name = "Belag")]
        public long Surface { get; set; }

        [Display(Name="Name des Austragungsorts (Halle bzw. Platz)")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.VenueMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Venue { get; set; }

        [Display(Name="Straße")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.StreetMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Street { get; set; }

        [Display(Name = "Land")]
        [MaxLength(Tournament.CountryIdMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? CountryId { get; set; }

        [Display(Name="Postleitzahl")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.PostalCodeMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? PostalCode { get; set; }

        [Display(Name="Ort")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.CityMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? City { get; set; }

        [Display(Name="Veranstalter")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.OrganizerMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Organizer { get; set; }

        [Display(Name = "Ansprechpartner")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.ContactAddressMaxLength, ErrorMessage = "{0}: Max. {1} Zeichen")]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? ContactAddress { get; set; }

        [Display(Name = "E-Mail Ansprechpartner")]
        [RegularExpression(@"^\w+([-+.']\w+)*@\w+([-.]\w+)*\.\w+([-.]\w+)*$", ErrorMessageResourceName = "EmailAddressInvalid", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.EmailMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Email { get; set; }

        [Display(Name = "Web-Adresse")]
        [RegularExpression(@"^(http:\/\/www\.|https:\/\/www\.|http:\/\/|https:\/\/)?[a-z0-9]+([\-\.]{1}[a-z0-9]+)*\.[a-z]{2,5}(:[0-9]{1,5})?(\/.*)?$", ErrorMessage = "'{0}' hat ungültiges Format")]
        [MaxLength(Tournament.WebsiteMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Website { get; set; }

        [Display(Name="Startgebühr")]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:0.00}")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Range(0.00, 998.00, ErrorMessage = "'{0}' zwischen {1} und {2}")]
        public decimal EntryFee { get; set; }

        [Display(Name= "Kaution")]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:0.00}")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [Range(0.00, 998.00, ErrorMessage = "'{0}' zwischen {1} und {2}")]
        public decimal Bond { get; set; }

        [Display(Name = "'Weitere Infos'")]
        [MaxLength(Tournament.InfoMaxLength, ErrorMessage = "{0}: Max. {1} Zeichen")]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Info { get; set; }

        [Display(Name="'Gemeldet von' Name")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.PostedByNameMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? PostedByName { get; set; }

        [Display(Name="'Gemeldet von' E-Mail")]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [EmailAddress(ErrorMessageResourceName = "EmailAddressInvalid", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        [MaxLength(Tournament.PostedByEmailMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? PostedByEmail { get; set; }

        [MaxLength(Tournament.PostedByPasswordMaxLength, ErrorMessage = TooLongMessage)]
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? PostedByPassword { get; set; }

        public bool ShowTournament { get; set; }

        [Display(Name = "Ergebnis der Rechenaufgabe im Bild")]
        [ValidationAttributes.ValidateCaptchaText]
        [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
        public string? Captcha { get; set; }
    }

    #region IValidatableObject Members

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var errors = new List<ValidationResult>();

        if (NumPlayersMale + NumPlayersFemale > 6)
        {
            errors.Add(new ValidationResult("Zu viele Spieler", [nameof(NumPlayersMale), nameof(NumPlayersFemale)]));
        }

        if (NumPlayersMale + NumPlayersFemale < 2)
        {
            errors.Add(new ValidationResult("Zu wenige Spieler", [nameof(NumPlayersMale), nameof(NumPlayersFemale)]));
        }

        return errors;
    }

    #endregion
}

	
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class ValidateDateAttribute : ValidationAttribute
{
    public ValidateDateAttribute()
    {
        ErrorMessage = "'{0}' muss mind. 2 Tage, max. 1 Jahr in der Zukunft liegen";
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        // Unparseable input is reported by ValidateDateFormatAttribute
        if (value is not string text || !DateTime.TryParse(text, CultureInfo.CurrentCulture, out var date))
            return null;

        // Computed on each call: attribute instances are cached for the life of the process
        var inRange = date >= DateTime.Now.Date.AddDays(2) && date <= DateTime.Now.Date.AddYears(1);
        return inRange ? null : new ValidationResult(FormatErrorMessage(validationContext.DisplayName));
    }
}

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class ValidateDateFormatAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        // Missing values are reported by the RequiredAttribute
        return string.IsNullOrWhiteSpace(value as string) || DateTime.TryParse(value as string, CultureInfo.CurrentCulture, out _)
            ? null
            : new ValidationResult($"'{validationContext.DisplayName}' hat ungültiges Format");
    }
}

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class ValidateClosingDateAttribute : ValidationAttribute
{
    private readonly string _otherDateFieldname;

    public ValidateClosingDateAttribute(string otherDate)
    {
        _otherDateFieldname = otherDate ?? throw new ArgumentNullException(nameof(otherDate));
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        // Missing values are reported by the RequiredAttribute
        if (string.IsNullOrWhiteSpace(value as string))
            return null;

        if (!DateTime.TryParse(value as string, out var closingDate))
        {
            return new ValidationResult($"'{validationContext.DisplayName}' hat ungültiges Format");
        }
			
        // then the other property
        var property = validationContext.ObjectType.GetProperty(_otherDateFieldname);

        // check it is not null
        if (property == null)
            return new ValidationResult(string.Format("Unknown property: {0}", _otherDateFieldname));

        // check types
        if (((EditModel)validationContext.ObjectInstance).ClosingDateText.GetType() != property.PropertyType)
            return new ValidationResult(string.Format("The types of {0} and {1} must be the same", validationContext.DisplayName, _otherDateFieldname));

        // get the other value. If it is unreadable, this is reported for the other field
        if (!DateTime.TryParse(property.GetValue(validationContext.ObjectInstance, null) as string, CultureInfo.CurrentCulture, out var otherDate))
        {
            otherDate = DateTime.MaxValue;
        }

        return closingDate >= DateTime.Now.Date.AddDays(1) && closingDate.Date < otherDate.Date
            ? null
            : new ValidationResult(string.Format(ErrorMessage = "'{0}' muss vor Turnierbeginn und mind. 1 Tag in der Zukunft liegen", validationContext.DisplayName));
    }
}
