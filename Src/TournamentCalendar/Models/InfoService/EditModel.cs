using System.ComponentModel.DataAnnotations;
using Axuno.Tools.GeoSpatial;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Primitives;
using TournamentCalendar.Resources;
using TournamentCalendar.Data;
using TournamentCalendar.Domain.Models;
using TournamentCalendar.Library;

namespace TournamentCalendar.Models.InfoService;

public enum EditMode
{
    New, Change
}

[Bind("Gender, FirstName, LastName, CountryId, ZipCode, City, Street, " +
      "Email, Guid, IsAddressEntered, Captcha"
)]
public class EditModel : IValidatableObject
{
    private const string TooLongMessage = "'{0}' darf höchstens {1} Zeichen lang sein";
    private const int MinDistance = 50;
    private const int MaxDistance = 6300;

    private bool _isAddressEntered = true;
    private ILogger<EditModel>? _logger;
    private IAppDb? _appDb;
    // The registration as stored in the database, or a new one
    private InfoServiceRegistration _registration = new();
    internal readonly string[] CountryIds = ["DE", "AT", "CH", "LI", "IT", "NL", "BE", "LU", "FR", "PL", "DK", "CZ", "SK"];

    public EditModel SetAppDb(IAppDb appDb)
    {
        _appDb = appDb;
        return this;
    }

    public EditModel SetAppDb(IAppDb appDb, string guid)
    {
        _appDb = appDb;
        LoadData(guid);
        IsAddressEntered = true;
        return this;
    }

    public EditModel SetLogger(ILogger<EditModel> logger)
    {
        _logger = logger;
        return this;
    }

    private bool LoadData(string guid)
    {
        var registration = _appDb!.InfoServiceRepository.GetRegistrationByGuid(guid);
        if (registration == null) return false;

        _registration = registration;
        Guid = registration.Guid;
        Email = registration.Email;
        Gender = registration.Gender;
        FirstName = registration.FirstName;
        LastName = registration.LastName;
        CountryId = registration.CountryId;
        ZipCode = registration.ZipCode;
        City = registration.City;
        Street = registration.Street;
        return true;
    }

    public bool TryFetchEntity()
    {
        return string.IsNullOrWhiteSpace(Guid) || LoadData(Guid);
    }

    public async Task<bool> TryGetLongitudeLatitude(GoogleConfiguration googleConfig)
    {
        // Without zip code and city there is nothing to look up, and no location to keep
        if (string.IsNullOrWhiteSpace(ZipCode) && string.IsNullOrWhiteSpace(City))
        {
            _registration.Latitude = _registration.Longitude = null;
            return true;
        }

        if (IsNew || CountryId != _registration.CountryId || Street != _registration.Street || ZipCode != _registration.ZipCode || City != _registration.City)
        {
            // The stored coordinates belong to the old address. They stay cleared, if the lookup fails.
            _registration.Latitude = _registration.Longitude = null;
            try
            {
                // try to get longitude and latitude by Google Maps API
                var completeAddress = string.Join(", ", ZipCode, City, Street);

                var location = await GoogleGeo.GetLocation(CountryId ?? string.Empty, completeAddress, googleConfig.ServiceApiKey, TimeSpan.FromSeconds(15));
                if (location.GeoLocation.Latitude != null && location.GeoLocation.Latitude.Degrees > 1 && location.GeoLocation.Longitude?.Degrees > 1)
                {
                    if (location.GeoLocation.LocationType != GoogleGeo.LocationType.RoofTop)
                    {
                        _logger?.LogWarning(
                            "Location type is {LocationType} for CountryId='{CountryId}', ZipCode='{ZipCode}', City='{City}', Street='{Street}', GoogleGeo status: {StatusText}",
                            location.GeoLocation.LocationType, CountryId, ZipCode, City, Street, location.StatusText);
                    }

                    _registration.Longitude = location.GeoLocation.Longitude.TotalDegrees;
                    _registration.Latitude = location.GeoLocation.Latitude.TotalDegrees;
                }
                else
                {
                    _logger?.LogWarning(
                        "Could not get user location for CountryId='{CountryId}', ZipCode='{ZipCode}', City='{City}', Street='{Street}', GoogleGeo status: {StatusText}",
                        CountryId, ZipCode, City, Street, location.StatusText);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error while trying to get user location");
                return false;
            }
        }

        return true;
    }

    public IEnumerable<SelectListItem> GetGenderList()
    {
        return new List<SelectListItem>(3)
        {
            new() {Value = "", Text = "Bitte wählen"},
            // a value of string.Empty will cause a required validation error
            new() {Value = "f", Text = "Frau"},
            new() {Value = "m", Text = "Herr"},
            new() {Value = "u", Text = "keine"}
        };
    }

    [BindNever]
    public EditMode EditMode
    { get; set; }

    public bool IsNew => _registration.Id == 0;
    public double? Latitude => _registration.Latitude;
    public double? Longitude => _registration.Longitude;
    public DateTime ModifiedOn => _registration.ModifiedOn;
    public DateTime? ConfirmedOn => _registration.ConfirmedOn;

    [MaxLength(InfoServiceRegistration.GuidMaxLength, ErrorMessage = TooLongMessage)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string Guid { get; set; } = string.Empty;

    [DataType(DataType.EmailAddress)]
    [RegularExpression(
        @"^(?("")("".+?""@)|(([0-9a-zA-Z]((\.(?!\.))|[-!#\$%&'\*\+/=\?\^`\{\}\|~\w])*)(?<=[0-9a-zA-Z])@))(?(\[)(\[(\d{1,3}\.){3}\d{1,3}\])|(([0-9a-zA-Z][-\w]*[0-9a-zA-Z]\.)+[a-zA-Z]{2,6}))$"
        , ErrorMessage = "E-Mail hat ungültiges Format")]
    [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
    [MaxLength(InfoServiceRegistration.EmailMaxLength, ErrorMessage = TooLongMessage)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [Display(Name = "E-Mail")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
    [MaxLength(InfoServiceRegistration.GenderMaxLength, ErrorMessage = TooLongMessage)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [Display(Name = "Anrede")]
    public string Gender { get; set; } = string.Empty;

    [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
    [MaxLength(InfoServiceRegistration.FirstNameMaxLength, ErrorMessage = TooLongMessage)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [Display(Name = "Vorname")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
    [MaxLength(InfoServiceRegistration.LastNameMaxLength, ErrorMessage = TooLongMessage)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [Display(Name = "Familienname")]
    public string LastName { get; set; } = string.Empty;

    /// <summary>
    /// Must be declared before the address properties, because model binding follows the order of declaration,
    /// and posted address values have priority over the values cleared here.
    /// </summary>
#pragma warning disable S6964
    [ValidateAddressFields("CountryId, ZipCode, City")]
    [Display(Name = "Entfernungsberechnung zum Veranstaltungsort aktivieren")]
    public bool IsAddressEntered
    {
        get { return _isAddressEntered; }
        set
        {
            _isAddressEntered = value;
            if (!_isAddressEntered)
            {
                CountryId = null;
                ZipCode = City = Street = string.Empty;
            }
        }
    }
#pragma warning restore S6964

    [MaxLength(InfoServiceRegistration.CountryIdMaxLength, ErrorMessage = TooLongMessage)]
    [Display(Name = "Land")]
    public string? CountryId { get; set; }

    [MaxLength(InfoServiceRegistration.ZipCodeMaxLength, ErrorMessage = TooLongMessage)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [Display(Name = "Postleitzahl")]
    public string ZipCode { get; set; } = string.Empty;

    [MaxLength(InfoServiceRegistration.CityMaxLength, ErrorMessage = TooLongMessage)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [Display(Name = "Ort")]
    public string City { get; set; } = string.Empty;

    [MaxLength(InfoServiceRegistration.StreetMaxLength, ErrorMessage = TooLongMessage)]
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    [Display(Name = "Straße")]
    public string Street { get; set; } = string.Empty;

    [ValidateNever]
    public InfoServiceRegistration? ExistingEntryWithSameEmail { get; private set; }

    [Display(Name = "Ergebnis der Rechenaufgabe im Bild")]
    [ValidationAttributes.ValidateCaptchaText]
    [Required(ErrorMessageResourceName = "PropertyValueRequired", ErrorMessageResourceType = typeof(DataAnnotationResource))]
    public string Captcha { get; set; } = string.Empty;

    public async Task<IEnumerable<SelectListItem>> GetCountriesList()
    {
        var countries = await _appDb!.CountriesRepository.GetCountriesList(CountryIds, CancellationToken.None);

        // add to countries list in the sequence of countryIds array
        return CountryIds.Select(id => countries.First(c => c.Id == id)).Select(
            item => new SelectListItem {Value = item.Id, Text = item.Name}).ToList();
    }

    public void Normalize(ModelStateDictionary modelState)
    {
        /*
         * ASP.NET MVC assumes that if you’re rendering a View in response to an HTTP POST, 
         * and you’re using the Html Helpers, then you are most likely to be re-displaying a 
         * form that has failed validation. Therefore, the Html Helpers actually check in ModelState 
         * for the value to display in a field BEFORE they look in the Model. This enables them to 
         * redisplay erroneous data that was entered by the user, and a matching error message if needed.
         * BUT this way normalized values could not be shown to the user.
        */

        // The form also displays stored values which are not posted (e.g. whether the registration is confirmed)
        if (EditMode == EditMode.Change && IsNew)
            _registration = _appDb!.InfoServiceRepository.GetRegistrationByGuid(Guid) ?? _registration;

        Normalize();
        var values = new Dictionary<string, string?>
        {
            [nameof(Guid)] = Guid,
            [nameof(Email)] = Email,
            [nameof(Gender)] = Gender,
            [nameof(FirstName)] = FirstName,
            [nameof(LastName)] = LastName,
            [nameof(CountryId)] = CountryId,
            [nameof(ZipCode)] = ZipCode,
            [nameof(City)] = City,
            [nameof(Street)] = Street
        };

        foreach (var (fieldName, value) in values)
        {
            // if the field names exists and there was no error, 
            // for this field, then set the value from the Model to ModelState
            if (value != null && modelState[fieldName]?.Errors.Count == 0 && modelState[fieldName]?.RawValue != null)
                modelState.SetModelValue(fieldName, new ValueProviderResult(new StringValues(value), CultureInfo.InvariantCulture));
        }
    }

    public void Normalize()
    {
        Guid = StripTagsAndTrim(Guid);
        Email = StripTagsAndTrim(Email);
        Gender = StripTagsAndTrim(Gender);
        FirstName = StripTagsAndTrim(FirstName);
        LastName = StripTagsAndTrim(LastName);
        // CountryId may be NULL, but not "" because of foreign key
        CountryId = string.IsNullOrWhiteSpace(CountryId) ? null : StripTagsAndTrim(CountryId);
        ZipCode = StripTagsAndTrim(ZipCode);
        City = StripTagsAndTrim(City);
        Street = StripTagsAndTrim(Street);

        _registration.MaxDistance = IsAddressEntered
            ? Math.Clamp(_registration.MaxDistance ?? MaxDistance, MinDistance, MaxDistance)
            : MinDistance;
    }

    private static string StripTagsAndTrim(string value) => Axuno.Tools.String.StringHelper.StripTags(value).Trim();

    public async Task<Models.Shared.ConfirmModel<InfoServiceRegistration>> Save(CancellationToken cancellationToken)
    {
        _registration.ModifiedOn = DateTime.Now;

        if (IsNew)
        {
            Guid = System.Guid.NewGuid().ToString("N");
            _registration.SubscribedOn = _registration.ModifiedOn;
        }

        // A new or changed email address must be confirmed with the link in the email.
        // Saving the form is no confirmation, because it does not prove access to the mailbox.
        if (IsNew || !string.Equals(_registration.Email, Email, StringComparison.OrdinalIgnoreCase))
            _registration.ConfirmedOn = null;

        _registration.Guid = Guid;
        _registration.Email = Email;
        _registration.Gender = Gender;
        _registration.FirstName = FirstName;
        _registration.LastName = LastName;
        _registration.CountryId = CountryId;
        _registration.ZipCode = ZipCode;
        _registration.City = City;
        _registration.Street = Street;

        var confirmModel = new Models.Shared.ConfirmModel<InfoServiceRegistration> { SaveSuccessful = false };

        try
        {
            confirmModel.SaveSuccessful = await _appDb!.InfoServiceRepository.Save(_registration, cancellationToken);
            confirmModel.Entity = _registration;
        }
        catch (Exception ex)
        {
            confirmModel.Exception = ex;
        }

        return confirmModel;
    }

    #region IValidatableObject Members

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if(_appDb == null) return [];

        // Will be called only after individual fields are valid
        var errors = new List<ValidationResult>();

        var email = Email.Trim();

        ExistingEntryWithSameEmail = null;

        // email address was found in a different record than the current one
        if (_appDb.InfoServiceRepository.GetRegistrationByEmail(email) is { } existing && existing.Guid != Guid)
        {
            errors.Add(new ValidationResult($"E-Mail '{email}' ist bereits registriert", [Email]));

            // the controller will decide what to do now
            ExistingEntryWithSameEmail = existing;
        }
        return errors;
    }

    #endregion
}

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class ValidateAddressFieldsAttribute : ValidationAttribute
{
    public ValidateAddressFieldsAttribute(string addressFieldNames)
    {
        if (addressFieldNames == null)
            throw new ArgumentNullException(nameof(addressFieldNames));
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value == null)
            return new ValidationResult(validationContext + " ist erforderlich");

        if (value is true) // null, if IsAddressEntered is not true
        {
            var model = (EditModel) validationContext.ObjectInstance;

            if (model.CountryId == null || !model.CountryIds.ToList().Contains(model.CountryId)
                                        || (string.IsNullOrWhiteSpace(model.ZipCode) && string.IsNullOrWhiteSpace(model.City)))
                return new ValidationResult(
                    "Land, sowie Postleitzahl oder Ort ausfüllen oder Entfernungskontrollkästchen abwählen");
        }

        return null;
    }
}
