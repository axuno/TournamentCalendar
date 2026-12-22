using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Axuno.Web;
using MailMergeLib;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Session;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalendar.Data;
using TournamentCalendar.Services;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

namespace TournamentCalendar.Tests;

/// <summary>
/// Records the behavior of the Volley-News workflow (register, change, approve, unsubscribe) from HTTP request to
/// database row. The tests do not use the types which are subject to the migration away from LLBLGen Pro.
/// Mails are written to a temporary directory, and requests to the geocoding service never leave the machine.
/// </summary>
[TestFixture]
[NonParallelizable]
public class InfoServiceWorkflowTests
{
    private const string CaptchaText = "42";
    private static readonly DateTime LongAgo = new(2020, 2, 3, 4, 5, 6);

    private readonly string _runId = Guid.NewGuid().ToString("N")[..8];
    private readonly BlockingProxy _proxy = new();
    private IWebProxy _originalProxy = null!;
    private string _mailDirectory = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private IDbContext _dbContext = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void GlobalSetup()
    {
        _originalProxy = HttpClient.DefaultProxy;
        HttpClient.DefaultProxy = _proxy;

        _mailDirectory = Path.Combine(Path.GetTempPath(), $"tc-mail-{_runId}");
        Directory.CreateDirectory(_mailDirectory);

        _factory = new TournamentAppFactory(Environments.Development).WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddAntiforgery(t =>
                {
                    t.Cookie.Name = AntiForgeryTokenExtractor.AntiForgeryCookieName;
                    t.FormFieldName = AntiForgeryTokenExtractor.AntiForgeryFieldName;
                });
                services.AddSingleton<ISessionStore, SolvedCaptchaSessionStore>();
                services.PostConfigure<MailMergeServiceConfig>(config =>
                {
                    foreach (var smtpClient in config.Settings.SenderConfig.SmtpClientConfig)
                    {
                        smtpClient.MessageOutput = MessageOutput.Directory;
                        smtpClient.MailOutputDirectory = _mailDirectory;
                    }
                });
            }));
        _dbContext = _factory.Services.GetRequiredService<IDbContext>();
    }

    [OneTimeTearDown]
    public void GlobalTeardown()
    {
        HttpClient.DefaultProxy = _originalProxy;
        _proxy.Dispose();
        _factory.Dispose();
        Directory.Delete(_mailDirectory, true);
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        _proxy.RequestedHosts.Clear();
        foreach (var file in Directory.GetFiles(_mailDirectory)) File.Delete(file);
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        using var da = _dbContext.GetNewAdapter();
        da.DeleteEntitiesDirectly(typeof(InfoServiceEntity), 
            new RelationPredicateBucket(new FieldLikePredicate(InfoServiceFields.Email, null, $"ct-{_runId}-%")));
    }

    #region *** Register ***

    [Test]
    public async Task Register_WithAddress_SavesUnconfirmedRowAndSendsMail()
    {
        var email = Email("new");

        var html = await PostEntry(Form(email));

        var row = Fetch(email)!;
        Assert.That(Describe(row), Is.EqualTo("f|Erika|Muster|DE|86150|Augsburg|Teststr. 1|lat=|lng=|6300"));
        Assert.That(row.Guid, Does.Match("^[0-9a-f]{32}$"));
        Assert.That(row.ConfirmedOn, Is.Null);
        Assert.That(row.SubscribedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That(row.ModifiedOn, Is.EqualTo(row.SubscribedOn));
        Assert.That(new[] { row.Title, row.Comments, row.UserName, row.UserPassword }, Has.All.EqualTo(string.Empty));
        Assert.That(html, Does.Contain("gespeichert. Vielen Dank").And.Contain($"an {email} geschickt").And.Contain("über den Link in der E-Mail"));
        Assert.That(_proxy.RequestedHosts, Is.EqualTo(new[] { "maps.googleapis.com" }));

        var mail = SingleMail();
        Assert.That(mail, Does.Contain($"Erika Muster <{email}>").Or.Contain($"\"Erika Muster\" <{email}>"));
        Assert.That(mail, Does.Contain($"E-Mail: {email}"));
        Assert.That(mail, Does.Contain($"Registrierungsdatum: {DateTime.Now:dd.MM.yyyy}"));
        Assert.That(mail, Does.Contain($"/volley-news/approve/{row.Guid}").And.Contain($"/volley-news/entry/{row.Guid}"));
    }

    [TestCase("ZipCode", "f|Erika|Muster|DE||Augsburg|Teststr. 1|lat=|lng=|6300")]
    [TestCase("City", "f|Erika|Muster|DE|86150||Teststr. 1|lat=|lng=|6300")]
    [TestCase("Street", "f|Erika|Muster|DE|86150|Augsburg||lat=|lng=|6300")]
    public async Task Register_WithOneEmptyAddressField_SavesEmptyString(string emptyField, string expected)
    {
        var email = Email("empty");
        var form = Form(email);
        form[emptyField] = string.Empty;

        await PostEntry(form);

        Assert.That(Describe(Fetch(email)), Is.EqualTo(expected));
    }

    [Test]
    public async Task Register_WithoutAddress_SavesNoCountryAndMinimumDistance()
    {
        var email = Email("noaddr");

        var response = await PostEntryRaw(WithoutAddress(Form(email)));

        Assert.That(LocationCookie(response), Is.Null, "A location chosen by the visitor is kept");
        Assert.That(Describe(Fetch(email)), Is.EqualTo("f|Erika|Muster|<null>||||lat=|lng=|50"));
        Assert.That(_proxy.RequestedHosts, Is.Empty);
    }

    [Test]
    public async Task Register_AddressDeselectedButPosted_SavesPostedAddress()
    {
        var email = Email("posted");
        var form = Form(email);
        form["IsAddressEntered"] = "false";

        await PostEntry(form);

        Assert.That(Describe(Fetch(email)), Is.EqualTo("f|Erika|Muster|DE|86150|Augsburg|Teststr. 1|lat=|lng=|50"));
    }

    [Test]
    public async Task Register_WithTagsAndSpaces_SavesNormalizedValues()
    {
        var email = Email("norm");
        var form = Form(email);
        form["FirstName"] = "  <b>Erika</b> ";
        form["City"] = " Augsburg<br> ";

        await PostEntry(form);

        Assert.That(Describe(Fetch(email)), Is.EqualTo("f|Erika|Muster|DE|86150|Augsburg|Teststr. 1|lat=|lng=|6300"));
    }

    [Test]
    public async Task Register_IgnoresFieldsWhichAreNotOnTheForm()
    {
        var email = Email("over");
        var form = Form(email);
        foreach (var (key, value) in ForeignFields()) form[key] = value;

        await PostEntry(form);

        var row = Fetch(email)!;
        Assert.That(Describe(row), Is.EqualTo("f|Erika|Muster|DE|86150|Augsburg|Teststr. 1|lat=|lng=|6300"));
        Assert.That(row.ConfirmedOn, Is.Null);
        Assert.That(new[] { row.Title, row.Comments, row.UserName, row.UserPassword }, Has.All.EqualTo(string.Empty));
    }

    [Test]
    public async Task Register_WithMissingRequiredFields_ShowsErrorsAndSavesNothing()
    {
        var email = Email("invalid");
        var form = Form(email);
        form["Gender"] = form["LastName"] = form["Captcha"] = string.Empty;
        form["FirstName"] = "  <b>Erika</b> ";

        var html = await PostEntry(form);

        Assert.That(ValidationErrors(html), Is.EqualTo(new[]
        {
            "'Anrede' ist erforderlich",
            "'Familienname' ist erforderlich",
            "'Ergebnis der Rechenaufgabe im Bild' ist erforderlich"
        }));
        Assert.That(InputValue(html, "FirstName"), Is.EqualTo("Erika"));
        Assert.That(InputValue(html, "Email"), Is.EqualTo(email));
        Assert.That(Fetch(email), Is.Null);
        Assert.That(Directory.GetFiles(_mailDirectory), Is.Empty);
    }

    [TestCase("FirstName", 50, "Vorname")]
    [TestCase("LastName", 50, "Familienname")]
    [TestCase("ZipCode", 6, "Postleitzahl")]
    [TestCase("City", 50, "Ort")]
    [TestCase("Street", 255, "Straße")]
    [TestCase("Gender", 50, "Anrede")]
    [TestCase("Email", 50, "E-Mail")]
    public async Task Register_WithTooLongValue_IsRejected(string field, int maxLength, string displayName)
    {
        var email = Email("long");
        var form = Form(email);
        form[field] = field == "Email" ? new string('x', maxLength) + email : new string('x', maxLength + 1);

        var html = await PostEntry(form);

        Assert.That(ValidationErrors(html), Is.EqualTo(new[] { $"'{displayName}' darf höchstens {maxLength} Zeichen lang sein" }));
        Assert.That(Fetch(form["Email"]), Is.Null);
    }

    [Test]
    public async Task Register_WithEmptyForm_ReportsOnlyRequiredFields()
    {
        var html = await PostEntry(new Dictionary<string, string>
        {
            ["Email"] = "", ["Gender"] = "", ["FirstName"] = "", ["LastName"] = "", ["CountryId"] = "", ["ZipCode"] = "",
            ["City"] = "", ["Street"] = "", ["IsAddressEntered"] = "true", ["Captcha"] = ""
        });

        Assert.That(ValidationErrors(html), Is.EqualTo(new[]
        {
            "'E-Mail' ist erforderlich",
            "'Anrede' ist erforderlich",
            "'Vorname' ist erforderlich",
            "'Familienname' ist erforderlich",
            "Land, sowie Postleitzahl oder Ort ausfüllen oder Entfernungskontrollkästchen abwählen",
            "'Ergebnis der Rechenaufgabe im Bild' ist erforderlich"
        }));
    }

    [TestCase("XX", "86150", "Augsburg")]
    [TestCase("", "86150", "Augsburg")]
    [TestCase("DE", "", "")]
    public async Task Register_WithIncompleteAddress_IsRejected(string countryId, string zipCode, string city)
    {
        var email = Email("addr");
        var form = Form(email);
        form["CountryId"] = countryId;
        form["ZipCode"] = zipCode;
        form["City"] = city;

        var html = await PostEntry(form);

        Assert.That(ValidationErrors(html), Is.EqualTo(new[]
        {
            "Land, sowie Postleitzahl oder Ort ausfüllen oder Entfernungskontrollkästchen abwählen"
        }));
        Assert.That(Fetch(email), Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Entry_EmailOfUnconfirmedEntry_ResendsMailWithoutShowingEntry(bool isChange)
    {
        var existing = Insert(Email("dup"), confirmedOn: null);
        var form = isChange ? Form(Insert(Email("mine"), confirmedOn: LongAgo)) : Form(string.Empty);
        form["Email"] = existing.Email.ToUpperInvariant();
        form["LastName"] = "Neu";

        var html = await PostEntry(form);

        Assert.That(html, Does.Contain("noch nicht bestätigt").And.Contain("noch einmal geschickt"));
        foreach (var stored in new[] { existing.Guid, existing.LastName, existing.City, existing.Street })
            Assert.That(html, Does.Not.Contain(stored));
        Assert.That(SingleMail(), Does.Contain(existing.Email)
            .And.Contain($"/volley-news/approve/{existing.Guid}").And.Contain($"/volley-news/entry/{existing.Guid}"));
        var row = Fetch(existing.Email)!;
        Assert.That(Describe(row), Is.EqualTo(Describe(existing)));
        Assert.That((row.ConfirmedOn, row.ModifiedOn), Is.EqualTo(((DateTime?) null, LongAgo)));
        if (isChange) Assert.That(Fetch(Email("mine"))!.LastName, Is.EqualTo("Alt"));
    }

    [Test]
    public async Task Register_EmailOfUnconfirmedEntry_WithWrongCaptcha_SendsNoMail()
    {
        var existing = Insert(Email("dup"), confirmedOn: null);
        var form = Form(existing.Email);
        form["Captcha"] = "wrong";

        var html = await PostEntry(form);

        Assert.That(ValidationErrors(html), Has.Length.EqualTo(1));
        Assert.That(html, Does.Not.Contain("noch nicht bestätigt").And.Not.Contain(existing.Guid));
        Assert.That(Directory.GetFiles(_mailDirectory), Is.Empty);
    }

    [Test]
    public async Task Register_EmailOfConfirmedEntry_IsRejected()
    {
        var existing = Insert(Email("dup"), confirmedOn: LongAgo);

        var html = await PostEntry(Form(existing.Email));

        Assert.That(html, Does.Contain($"E-Mail '{existing.Email}' ist bereits registriert"));
        Assert.That(Describe(Fetch(existing.Email)), Is.EqualTo(Describe(existing)));
    }

    #endregion

    #region *** Change ***

    [Test]
    public async Task Entry_ShowsStoredValues()
    {
        var existing = Insert(Email("show"), confirmedOn: LongAgo);

        var response = await _client.GetAsync($"/volley-news/entry/{existing.Guid}");
        var html = await Html(response);

        Assert.That(InputValue(html, "Guid"), Is.EqualTo(existing.Guid));
        Assert.That(InputValue(html, "Email"), Is.EqualTo(existing.Email));
        Assert.That(InputValue(html, "FirstName"), Is.EqualTo("Max"));
        Assert.That(InputValue(html, "LastName"), Is.EqualTo("Alt"));
        Assert.That(InputValue(html, "ZipCode"), Is.EqualTo("80331"));
        Assert.That(InputValue(html, "City"), Is.EqualTo("München"));
        Assert.That(InputValue(html, "Street"), Is.EqualTo("Altweg 2"));
        Assert.That(html, Does.Match("<option selected=\"selected\" value=\"m\">"));
        Assert.That(html, Does.Match("<option selected=\"selected\" value=\"AT\">"));
        Assert.That(html, Does.Contain("03.02.2020 - 04:05:06"));
        Assert.That(html, Does.Contain("showLocationOnGoogleMaps(48.1, 11.5)"));
        Assert.That(InputTag(html, "unsubscribe"), Does.Not.Contain("disabled"));
        Assert.That(LocationCookie(response), Is.EqualTo("48.1|11.5"));
    }

    [Test]
    public async Task Register_ShowsEmptyFormWithMaxLengths()
    {
        var html = await Html(await _client.GetAsync("/volley-news/register"));

        var maxLengths = new[] { "Email", "FirstName", "LastName", "ZipCode", "City", "Street" }
            .Select(name => Regex.Match(InputTag(html, name), "maxlength=\"(\\d+)\"").Groups[1].Value);
        Assert.That(maxLengths, Is.EqualTo(new[] { "50", "50", "50", "6", "50", "255" }));
        Assert.That(InputTag(html, "IsAddressEntered"), Does.Contain("checked"));
        Assert.That(InputTag(html, "unsubscribe"), Does.Contain("disabled"));
        Assert.That(html, Does.Not.Contain("name=\"Guid\""));
    }

    [Test]
    public async Task Entry_UnknownGuid_Redirects()
    {
        var response = await _client.GetAsync($"/volley-news/entry/{Guid.NewGuid():N}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/volley-news"));
    }

    [Test]
    public async Task Change_WithSameAddress_KeepsCoordinatesAndConfirmation()
    {
        var existing = Insert(Email("change"), confirmedOn: LongAgo);
        var form = Form(existing);
        form["FirstName"] = "Moritz";

        var html = await PostEntry(form);

        var row = Fetch(existing.Email)!;
        Assert.That(row.Id, Is.EqualTo(existing.Id));
        Assert.That(row.Guid, Is.EqualTo(existing.Guid));
        Assert.That(Describe(row), Is.EqualTo("m|Moritz|Alt|AT|80331|München|Altweg 2|lat=48.1|lng=11.5|100"));
        Assert.That(row.ConfirmedOn, Is.EqualTo(LongAgo));
        Assert.That(row.SubscribedOn, Is.EqualTo(LongAgo));
        Assert.That(row.ModifiedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That(new[] { row.Title, row.Comments, row.UserName, row.UserPassword }, Is.EqualTo(new[] { "T", "C", "U", "P" }));
        Assert.That(_proxy.RequestedHosts, Is.Empty);
        Assert.That(html, Does.Contain("als bestätigt").And.Not.Contain("über den Link in der E-Mail"));
        Assert.That(SingleMail(), Does.Contain($"/volley-news/approve/{row.Guid}"));
    }

    [TestCase("ZipCode", "80333", true)]
    [TestCase("City", "Wien", true)]
    [TestCase("Street", "", true)]
    [TestCase("CountryId", "DE", false)]
    [TestCase("City", " München ", true)]
    public async Task Change_AddressField_DecidesAboutGeocoding(string field, string value, bool isGeocoded)
    {
        var existing = Insert(Email("geo"), confirmedOn: LongAgo);
        var form = Form(existing);
        form[field] = value;

        await PostEntry(form);

        var row = Fetch(existing.Email)!;
        Assert.That(row.Fields[field].CurrentValue, Is.EqualTo(value.Trim()));
        Assert.That(_proxy.RequestedHosts, Is.EqualTo(isGeocoded ? new[] { "maps.googleapis.com" } : Array.Empty<string>()));
        // Coordinates are kept, if geocoding fails
        Assert.That((row.Latitude, row.Longitude), Is.EqualTo((48.1, 11.5)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Change_WithEmptyStoredAddress_DecidesAboutGeocoding(bool isAddressEntered)
    {
        var existing = Insert(Email("nostreet"), confirmedOn: LongAgo);
        existing.Street = string.Empty;
        if (!isAddressEntered)
        {
            existing.ZipCode = existing.City = string.Empty;
            existing.CountryId = null;
        }
        using (var da = _dbContext.GetNewAdapter())
        {
            Assert.That(da.SaveEntity(existing, true), Is.True, "Test setup: update failed");
        }

        await PostEntry(isAddressEntered ? Form(existing) : WithoutAddress(Form(existing)));

        Assert.That(Fetch(existing.Email)!.Street, Is.Empty);
        Assert.That(_proxy.RequestedHosts, Is.Empty);
    }

    [Test]
    public async Task Change_Email_RequiresConfirmationWithLinkInMail()
    {
        var existing = Insert(Email("mail1"), confirmedOn: LongAgo);
        var form = Form(existing);
        form["Email"] = Email("mail2");

        var html = await PostEntry(form);

        var row = Fetch(form["Email"])!;
        Assert.That(row.Id, Is.EqualTo(existing.Id));
        Assert.That(row.ConfirmedOn, Is.Null);
        Assert.That(html, Does.Contain("über den Link in der E-Mail").And.Not.Contain("als bestätigt"));
        Assert.That(SingleMail(), Does.Contain(form["Email"]).And.Contain($"/volley-news/approve/{row.Guid}"));
        Assert.That(Fetch(existing.Email), Is.Null);

        await Html(await _client.GetAsync($"/volley-news/approve/{row.Guid}"));
        Assert.That(Fetch(form["Email"])!.ConfirmedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
    }

    [Test]
    public async Task Change_EmailCaseOnly_KeepsConfirmationDate()
    {
        var existing = Insert(Email("case"), confirmedOn: LongAgo);
        var form = Form(existing);
        form["Email"] = existing.Email.ToUpperInvariant();

        await PostEntry(form);

        var row = Fetch(existing.Email)!;
        Assert.That(row.Email, Is.EqualTo(form["Email"]));
        Assert.That(row.ConfirmedOn, Is.EqualTo(LongAgo));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Change_WithError_EnablesUnsubscribeOnlyForConfirmedEntry(bool isConfirmed)
    {
        var existing = Insert(Email("error"), confirmedOn: isConfirmed ? LongAgo : null);
        var form = Form(existing);
        form["Email"] = Email("error2");
        form["LastName"] = string.Empty;

        var html = await PostEntry(form);

        Assert.That(ValidationErrors(html), Is.EqualTo(new[] { "'Familienname' ist erforderlich" }));
        Assert.That(InputValue(html, "Email"), Is.EqualTo(form["Email"]));
        Assert.That(InputTag(html, "unsubscribe").Contains("disabled"), Is.EqualTo(!isConfirmed));
        Assert.That(Fetch(existing.Email)!.ConfirmedOn, Is.EqualTo(existing.ConfirmedOn));
    }

    [Test]
    public async Task Change_AddressDeselected_ClearsAddressAndKeepsConfirmationDate()
    {
        var existing = Insert(Email("clear"), confirmedOn: LongAgo);

        var response = await PostEntryRaw(WithoutAddress(Form(existing)));

        var row = Fetch(existing.Email)!;
        Assert.That(Describe(row), Is.EqualTo("m|Max|Alt|<null>||||lat=|lng=|50"));
        Assert.That(LocationCookie(response), Is.Empty, "The location cookie is removed");
        Assert.That(row.ConfirmedOn, Is.EqualTo(LongAgo));
        Assert.That(_proxy.RequestedHosts, Is.Empty);
    }

    [TestCase(10, 50)]
    [TestCase(7000, 6300)]
    [TestCase(null, 6300)]
    [TestCase(6300, 6300)]
    public async Task Change_ClampsStoredDistanceAndKeepsConfirmationDate(int? stored, int expected)
    {
        var existing = Insert(Email("dist"), confirmedOn: LongAgo, maxDistance: stored);

        await PostEntry(Form(existing));

        var row = Fetch(existing.Email)!;
        Assert.That(row.MaxDistance, Is.EqualTo(expected));
        Assert.That(row.ConfirmedOn, Is.EqualTo(LongAgo));
    }

    [Test]
    public async Task Change_UnconfirmedEntry_StaysUnconfirmedAndSendsMail()
    {
        var existing = Insert(Email("unconf"), confirmedOn: null);

        await PostEntry(Form(existing));

        Assert.That(Fetch(existing.Email)!.ConfirmedOn, Is.Null);
        Assert.That(SingleMail(), Does.Contain($"/volley-news/approve/{existing.Guid}"));
    }

    [Test]
    public async Task Change_IgnoresFieldsWhichAreNotOnTheForm()
    {
        var existing = Insert(Email("over"), confirmedOn: LongAgo);
        var form = Form(existing);
        foreach (var (key, value) in ForeignFields()) form[key] = value;

        await PostEntry(form);

        var row = Fetch(existing.Email)!;
        Assert.That(row.Id, Is.EqualTo(existing.Id));
        Assert.That(Describe(row), Is.EqualTo(Describe(existing)));
        Assert.That((row.ConfirmedOn, row.SubscribedOn), Is.EqualTo(((DateTime?) LongAgo, LongAgo)));
        Assert.That(new[] { row.Title, row.Comments, row.UserName, row.UserPassword }, Is.EqualTo(new[] { "T", "C", "U", "P" }));
    }

    [Test]
    public async Task Change_UnknownGuid_ShowsFormAndSavesNothing()
    {
        var form = Form(Email("unknown"));
        form["Guid"] = Guid.NewGuid().ToString("N");

        var html = await PostEntry(form);

        Assert.That(InputValue(html, "Guid"), Is.EqualTo(form["Guid"]));
        Assert.That(Fetch(form["Email"]), Is.Null);
        Assert.That(Directory.GetFiles(_mailDirectory), Is.Empty);
    }

    [Test]
    public async Task Change_ToEmailOfOtherConfirmedEntry_IsRejected()
    {
        var other = Insert(Email("other"), confirmedOn: LongAgo);
        var existing = Insert(Email("mine"), confirmedOn: LongAgo);
        var form = Form(existing);
        form["Email"] = other.Email;

        var html = await PostEntry(form);

        Assert.That(html, Does.Contain($"E-Mail '{other.Email}' ist bereits registriert"));
        Assert.That(Fetch(existing.Email), Is.Not.Null);
    }

    #endregion

    #region *** Approve, unsubscribe, location ***

    [Test]
    public async Task Approve_UnconfirmedEntry_SetsOnlyConfirmationDate()
    {
        var existing = Insert(Email("appr"), confirmedOn: null);

        var html = await Html(await _client.GetAsync($"/volley-news/approve/{existing.Guid}"));

        var row = Fetch(existing.Email)!;
        Assert.That(html, Does.Contain("msg-success").And.Contain("<strong>bestätigt</strong> gespeichert"));
        Assert.That(row.ConfirmedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That(row.ModifiedOn, Is.EqualTo(LongAgo));
        Assert.That(Describe(row), Is.EqualTo(Describe(existing)));
    }

    [Test]
    public async Task Approve_ConfirmedEntry_KeepsConfirmationDate()
    {
        var existing = Insert(Email("appr"), confirmedOn: LongAgo);

        var html = await Html(await _client.GetAsync($"/volley-news/approve/{existing.Guid}"));

        Assert.That(html, Does.Contain("msg-success"));
        Assert.That(Fetch(existing.Email)!.ConfirmedOn, Is.EqualTo(LongAgo));
    }

    [Test]
    public async Task Approve_UnknownGuid_ShowsError()
    {
        var html = await Html(await _client.GetAsync($"/volley-news/approve/{Guid.NewGuid():N}"));

        Assert.That(html, Does.Contain("msg-error").And.Contain("nicht zu finden"));
    }

    [Test]
    public async Task Unsubscribe_ExistingEntry_DeletesRow()
    {
        var existing = Insert(Email("unsub"), confirmedOn: LongAgo);

        var html = await Html(await _client.PostAsync("/volley-news/unsubscribe",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Guid"] = existing.Guid })));

        Assert.That(html, Does.Contain("<strong>beendet</strong>"));
        Assert.That(Fetch(existing.Email), Is.Null);
    }

    [TestCase("")]
    [TestCase("does-not-exist")]
    public async Task Unsubscribe_UnknownEntry_ShowsError(string guid)
    {
        var html = await Html(await _client.PostAsync("/volley-news/unsubscribe",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Guid"] = guid })));

        Assert.That(html, Does.Contain("wurde nicht gefunden"));
    }

    [TestCase(true, "48.1|11.5")]
    [TestCase(false, "")]
    public async Task LocationFromGuid_SetsOrClearsLocationCookie(bool isExisting, string expected)
    {
        var guid = isExisting ? Insert(Email("loc"), confirmedOn: LongAgo).Guid : Guid.NewGuid().ToString("N");

        var response = await _client.GetAsync($"/geolocation/location/{guid}");

        Assert.That(LocationCookie(response), Is.EqualTo(expected));
    }

    #endregion

    #region *** Helpers ***

    private string Email(string name) => $"ct-{_runId}-{name}@example.org";

    private static Dictionary<string, string> Form(string email) => new()
    {
        ["Email"] = email,
        ["Gender"] = "f",
        ["FirstName"] = "Erika",
        ["LastName"] = "Muster",
        ["IsAddressEntered"] = "true",
        ["CountryId"] = "DE",
        ["ZipCode"] = "86150",
        ["City"] = "Augsburg",
        ["Street"] = "Teststr. 1",
        ["Captcha"] = CaptchaText
    };

    private static Dictionary<string, string> Form(InfoServiceEntity entity) => new()
    {
        ["Guid"] = entity.Guid,
        ["Email"] = entity.Email,
        ["Gender"] = entity.Gender,
        ["FirstName"] = entity.FirstName,
        ["LastName"] = entity.LastName,
        ["IsAddressEntered"] = "true",
        ["CountryId"] = entity.CountryId,
        ["ZipCode"] = entity.ZipCode,
        ["City"] = entity.City,
        ["Street"] = entity.Street,
        ["Captcha"] = CaptchaText
    };

    /// <summary>
    /// The browser does not post the address fields, because they get disabled when the checkbox is not selected.
    /// </summary>
    private static Dictionary<string, string> WithoutAddress(Dictionary<string, string> form)
    {
        form["IsAddressEntered"] = "false";
        foreach (var name in new[] { "CountryId", "ZipCode", "City", "Street" }) form.Remove(name);
        return form;
    }

    private static Dictionary<string, string> ForeignFields() => new()
    {
        ["Id"] = "1",
        ["IsNew"] = "true",
        ["EditMode"] = "Change",
        ["MaxDistance"] = "77",
        ["Latitude"] = "1",
        ["Longitude"] = "1",
        ["ConfirmedOn"] = "2001-01-01",
        ["SubscribedOn"] = "2001-01-01",
        ["ModifiedOn"] = "2001-01-01",
        ["Title"] = "x",
        ["Comments"] = "x",
        ["UserName"] = "x",
        ["UserPassword"] = "x"
    };

    private InfoServiceEntity Insert(string email, DateTime? confirmedOn, int? maxDistance = 100)
    {
        var entity = new InfoServiceEntity
        {
            Guid = Guid.NewGuid().ToString("N"),
            Email = email,
            Gender = "m",
            Title = "T",
            FirstName = "Max",
            LastName = "Alt",
            CountryId = "AT",
            ZipCode = "80331",
            City = "München",
            Street = "Altweg 2",
            Latitude = 48.1,
            Longitude = 11.5,
            MaxDistance = maxDistance,
            UserName = "U",
            UserPassword = "P",
            Comments = "C",
            SubscribedOn = LongAgo,
            ModifiedOn = LongAgo,
            ConfirmedOn = confirmedOn
        };
        using var da = _dbContext.GetNewAdapter();
        Assert.That(da.SaveEntity(entity, true), Is.True, "Test setup: insert failed");
        return entity;
    }

    private InfoServiceEntity? Fetch(string email)
    {
        var entity = new InfoServiceEntity();
        using var da = _dbContext.GetNewAdapter();
        return da.FetchEntityUsingUniqueConstraint(entity, new PredicateExpression(InfoServiceFields.Email == email)) ? entity : null;
    }

    private static string Describe(InfoServiceEntity? e)
    {
        return e is null
            ? "<no row>"
            : FormattableString.Invariant($"{e.Gender}|{e.FirstName}|{e.LastName}|{e.Fields["CountryId"].CurrentValue ?? "<null>"}|{e.ZipCode}|{e.City}|{e.Street}|lat={e.Latitude}|lng={e.Longitude}|{e.MaxDistance}");
    }

    private async Task<HttpResponseMessage> PostEntryRaw(Dictionary<string, string> form)
    {
        // The cookie container of the client returns the antiforgery cookie
        var (fieldValue, _) = await AntiForgeryTokenExtractor.ExtractAntiForgeryValues(await _client.GetAsync("/volley-news/register"));
        return await _client.PostAsync("/volley-news/entry", new FormUrlEncodedContent(
            new Dictionary<string, string>(form) { [AntiForgeryTokenExtractor.AntiForgeryFieldName] = fieldValue }));
    }

    private async Task<string> PostEntry(Dictionary<string, string> form) => await Html(await PostEntryRaw(form));

    private static async Task<string> Html(HttpResponseMessage response)
    {
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), html);
        return html;
    }

    private static string InputTag(string html, string name) => Regex.Match(html, $"<input[^>]*name=\"{name}\"[^>]*>").Value;

    private static string InputValue(string html, string name) => Regex.Match(InputTag(html, name), "value=\"([^\"]*)\"").Groups[1].Value;

    private static string[] ValidationErrors(string html)
    {
        return Regex.Matches(html, "<span[^>]*field-validation-error[^>]*>([^<]+)<").Select(m => m.Groups[1].Value).ToArray();
    }

    private static string? LocationCookie(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies)) return null;
        var cookie = cookies.LastOrDefault(c => c.StartsWith(CookieService.LocationCookieName + "=", StringComparison.Ordinal));
        return cookie is null ? null : Uri.UnescapeDataString(cookie.Split(';')[0].Split('=', 2)[1]);
    }

    private string SingleMail()
    {
        var files = Directory.GetFiles(_mailDirectory);
        Assert.That(files, Has.Length.EqualTo(1));
        var message = MimeKit.MimeMessage.Load(files[0]);
        return message.To + Environment.NewLine + message.TextBody;
    }

    /// <summary>
    /// Local proxy server which records the requested hosts and rejects every request.
    /// Note: <see cref="GetProxy"/> must not throw, because <see cref="HttpClient"/> would then connect directly.
    /// </summary>
    private sealed class BlockingProxy : IWebProxy, IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly Uri _address;

        public BlockingProxy()
        {
            _listener.Start();
            _address = new Uri($"http://127.0.0.1:{((IPEndPoint) _listener.LocalEndpoint).Port}");
            _ = RejectRequests();
        }

        public ConcurrentQueue<string> RequestedHosts { get; } = [];
        public ICredentials? Credentials { get; set; }
        public Uri GetProxy(Uri destination) => _address;
        public bool IsBypassed(Uri host) => false;
        public void Dispose() => _listener.Dispose();

        private async Task RejectRequests()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync();
                    using var reader = new StreamReader(client.GetStream());
                    // First line is e.g. "CONNECT maps.googleapis.com:443 HTTP/1.1"
                    var requestLine = await reader.ReadLineAsync() ?? string.Empty;
                    while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                    RequestedHosts.Enqueue(requestLine.Split(' ', ':')[1]);
                    await client.GetStream().WriteAsync("HTTP/1.1 502 Blocked by test\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
                }
            }
            catch (Exception e) when (e is ObjectDisposedException or SocketException)
            {
                // The listener was stopped
            }
        }
    }

    /// <summary>
    /// Creates sessions where the captcha was already displayed to the user.
    /// </summary>
    private sealed class SolvedCaptchaSessionStore : ISessionStore
    {
        public ISession Create(string sessionKey, TimeSpan idleTimeout, TimeSpan ioTimeout, Func<bool> tryEstablishSession, bool isNewSessionKey)
        {
            var session = new InMemorySession();
            session.SetString(CaptchaSvgGenerator.CaptchaSessionKeyName, CaptchaText);
            return session;
        }
    }

    private sealed class InMemorySession : ISession
    {
        private readonly Dictionary<string, byte[]> _values = [];

        public bool IsAvailable => true;
        public string Id => "test";
        public IEnumerable<string> Keys => _values.Keys;
        public void Clear() => _values.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _values.Remove(key);
        public void Set(string key, byte[] value) => _values[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _values.TryGetValue(key, out value!);
    }

    #endregion
}
