using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using SD.LLBLGen.Pro.ORMSupportClasses;
using TournamentCalendar.Collecting;
using TournamentCalendar.Data;
using TournamentCalendar.Services;
using TournamentCalendarDAL.EntityClasses;
using TournamentCalendarDAL.HelperClasses;

namespace TournamentCalendar.Tests;

/// <summary>
/// Records the behavior of the tournament calendar (enter, change, approve, display) from HTTP request to
/// database row. The tests do not use the types which are subject to the migration away from LLBLGen Pro.
/// </summary>
[TestFixture]
[NonParallelizable]
public class CalendarWorkflowTests : WorkflowTestBase
{
    private const string DateFormat = "dd.MM.yyyy";
    private static readonly DateTime LongAgo = new(2020, 2, 3, 4, 5, 6);
    private static readonly DateTime StartDate = DateTime.Today.AddDays(30);

    // Unique per test run, so real entries are never found as duplicates
    private string PostalCode => RunId;

    [TearDown]
    public async Task DeleteTestRows()
    {
        using var da = DbContext.GetNewAdapter();
        da.DeleteEntitiesDirectly(typeof(CalendarEntity),
            new RelationPredicateBucket(new FieldLikePredicate(CalendarFields.PostedByEmail, null, $"ct-{RunId}-%")));
        await PurgeCache();
    }

    #region *** New entry ***

    [Test]
    public async Task New_SavesUnapprovedRowAndSendsMail()
    {
        var html = await PostEntry(Form("new"));

        var row = Fetch("new")!;
        Assert.That(Describe(row), Is.EqualTo(
            $"Test-Cup|{StartDate:yyyy-MM-dd} 09:30|{StartDate.AddDays(1):yyyy-MM-dd} 18:15|{StartDate.AddDays(-5):yyyy-MM-dd}|" +
            $"Halle Süd|DE|{PostalCode}|Augsburg|Teststr. 1|lat=|lng=|teams=12|m=2|f=4|minM=False|minF=True|2|3-5|12.50|30.00|" +
            $"Info|VC Test|Erika Muster|contact@example.org|https://www.example.org|Max Muster|ct-{RunId}-new@example.org||||"));
        Assert.That(row.Guid, Does.Match("^[0-9a-f]{32}$"));
        Assert.That(row.CreatedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That(row.ModifiedOn, Is.EqualTo(row.CreatedOn));
        Assert.That((row.ApprovedOn, row.DeletedOn), Is.EqualTo(((DateTime?) null, (DateTime?) null)));
        Assert.That(Proxy.RequestedHosts, Is.EqualTo(new[] { "maps.googleapis.com" }));

        Assert.That(html, Does.Contain("wird aber im Kalender nicht gezeigt").And.Contain($"an {row.PostedByEmail} geschickt")
            .And.Contain("über den Link in der E-Mail aktiv schalten").And.Not.Contain("Neuer Turniereintrag"));

        var mail = SingleMail();
        Assert.That(mail, Does.Contain("Max Muster").And.Contain(row.PostedByEmail));
        Assert.That(mail, Does.Contain("Turniername: Test-Cup").And.Contain($"Datum: {StartDate:dd.MM.yyyy}"));
        Assert.That(mail, Does.Contain($"/calendar/approve/{row.Guid}").IgnoreCase
            .And.Contain($"/calendar/entry/{row.Guid}").IgnoreCase.And.Contain($"/calendar/{row.Id}").IgnoreCase);
    }

    /// <summary>
    /// The form contains the field only for editors. All others must use the link in the email.
    /// </summary>
    [TestCase(false, "true", false)]
    [TestCase(false, "false", false)]
    [TestCase(true, "true", true)]
    [TestCase(true, "false", false)]
    public async Task New_WithShowTournament_IsApprovedOnlyForEditors(bool isEditor, string value, bool isApproved)
    {
        if (isEditor) await SignIn();
        var form = Form("show");
        form["ShowTournament"] = value;

        var html = await PostEntry(form);

        var row = Fetch("show")!;
        Assert.That(row.ApprovedOn, isApproved ? Is.EqualTo(DateTime.Now).Within(1).Minutes : Is.Null);
        Assert.That(row.DeletedOn, Is.Null);
        Assert.That(html, Does.Contain(isApproved ? "und wird im Kalender gezeigt" : "wird aber im Kalender nicht gezeigt"));
        Assert.That(SingleMail(), Does.Contain(row.Guid));
    }

    [TestCase(false, false, "")]
    [TestCase(true, true, "admin")]
    public async Task New_StoresNameOfSignedInUser(bool isSignedIn, bool hasCheckbox, string expected)
    {
        if (isSignedIn) await SignIn();

        var formHtml = await Html(await Client.GetAsync("/calendar/entry"));
        await PostEntry(Form("user"));

        Assert.That(InputTag(formHtml, "ShowTournament"), hasCheckbox ? Is.Not.Empty : Is.Empty);
        Assert.That(Fetch("user")!.CreatedByUser, Is.EqualTo(expected));
    }

    [Test]
    public async Task New_WithEmptyOptionalFields_SavesRow()
    {
        var form = Form("empty");
        form["Email"] = form["Website"] = form["Info"] = string.Empty;

        await PostEntry(form);

        var row = Fetch("empty")!;
        Assert.That(new[] { row.Email, row.Website, row.Info }, Has.All.EqualTo(string.Empty));
    }

    [Test]
    public async Task New_NormalizesText()
    {
        var form = Form("norm");
        form["TournamentName"] = "  <b>Fett</b>-Cup ";
        form["Info"] = " Zeile 1\r\nZeile 2 ";
        form["Website"] = "example.org/cup";
        form["City"] = " Köln<br>";

        await PostEntry(form);

        var row = Fetch("norm")!;
        Assert.That(new[] { row.TournamentName, row.Info, row.Website, row.City },
            Is.EqualTo(new[] { "Fett-Cup", "Zeile 1\r\nZeile 2", "https://example.org/cup", "Köln" }));
    }

    [TestCase("0", "0", false, false)]
    [TestCase("1", "2", false, true)]
    [TestCase("2", "1", true, false)]
    [TestCase("1", "0", false, false)]
    [TestCase("0", "2", false, true)]
    public async Task New_MinMaxPlayers_LastFieldWins(string female, string male, bool isMinMale, bool isMinFemale)
    {
        var form = Form("minmax");
        form["MinMaxFemale"] = female;
        form["MinMaxMale"] = male;

        await PostEntry(form);

        var row = Fetch("minmax")!;
        Assert.That((row.IsMinPlayersMale, row.IsMinPlayersFemale), Is.EqualTo((isMinMale, isMinFemale)));
    }

    [TestCase(0, "10:00", 1, "18:00", "+0 10:00 +1 18:00")]
    [TestCase(1, "10:00", 0, "18:00", "+0 18:00 +1 10:00", Description = "swapped")]
    [TestCase(0, "18:00", 0, "10:00", "+0 10:00 +0 18:00", Description = "swapped")]
    [TestCase(0, "00:00", 1, "18:00", "+0 00:00 +1 00:00", Description = "start unknown")]
    [TestCase(0, "10:00", 0, "00:00", "+0 10:00 +0 00:00", Description = "end unknown")]
    public async Task New_NormalizesDates(int fromDays, string timeFrom, int toDays, string timeTo, string expected)
    {
        var form = Form("dates");
        form["DateFromText"] = StartDate.AddDays(fromDays).ToString(DateFormat);
        form["TimeFrom"] = timeFrom;
        form["DateToText"] = StartDate.AddDays(toDays).ToString(DateFormat);
        form["TimeTo"] = timeTo;

        await PostEntry(form);

        var row = Fetch("dates")!;
        Assert.That($"+{(row.DateFrom.Date - StartDate).Days} {row.DateFrom:HH:mm} +{(row.DateTo.Date - StartDate).Days} {row.DateTo:HH:mm}", Is.EqualTo(expected));
    }

    /// <summary>
    /// 99 is "unlimited", and "unlimited to 2" is not the same as "2 to unlimited".
    /// </summary>
    [TestCase(7, 2, 2, 7)]
    [TestCase(2, 7, 2, 7)]
    [TestCase(2, 99, 2, 99)]
    [TestCase(99, 2, 99, 2)]
    public async Task New_PlayingAbilityInWrongOrder_IsSwapped(long from, long to, long expectedFrom, long expectedTo)
    {
        var form = Form("ability");
        form["PlayingAbilityFrom"] = from.ToString();
        form["PlayingAbilityTo"] = to.ToString();

        await PostEntry(form);

        var row = Fetch("ability")!;
        Assert.That((row.PlayingAbilityFrom, row.PlayingAbilityTo), Is.EqualTo((expectedFrom, expectedTo)));
    }

    [TestCase("Surface", "99")]
    [TestCase("CountryId", "XX")]
    [TestCase("CountryId", "")]
    public async Task New_WithUnknownForeignKey_ShowsSaveError(string field, string value)
    {
        var form = Form("fk");
        form[field] = value;

        var html = await PostEntry(form);

        Assert.That(html, Does.Contain("Beim Speichern des Turniers ist ein Fehler aufgetreten").And.Contain("Neuer Turniereintrag"));
        Assert.That(Fetch("fk"), Is.Null);
        Assert.That(Directory.GetFiles(MailDirectory), Is.Empty);
    }

    #endregion

    #region *** Validation ***

    [TestCase("TournamentName", "", "'Turniername' ist erforderlich")]
    [TestCase("Organizer", "", "'Veranstalter' ist erforderlich")]
    [TestCase("Venue", "", "'Name des Austragungsorts (Halle bzw. Platz)' ist erforderlich")]
    [TestCase("PostalCode", "", "'Postleitzahl' ist erforderlich")]
    [TestCase("City", "", "'Ort' ist erforderlich")]
    [TestCase("Street", "", "'Straße' ist erforderlich")]
    [TestCase("ContactAddress", "", "'Ansprechpartner' ist erforderlich")]
    [TestCase("PostedByName", "", "''Gemeldet von' Name' ist erforderlich")]
    [TestCase("PostedByEmail", "", "''Gemeldet von' E-Mail' ist erforderlich|''Gemeldet von' E-Mail' enthält keine gültige E-Mail Adresse")]
    [TestCase("PostedByEmail", "no-mail", "''Gemeldet von' E-Mail' enthält keine gültige E-Mail Adresse")]
    [TestCase("Email", "no-mail", "'E-Mail Ansprechpartner' enthält keine gültige E-Mail Adresse")]
    [TestCase("Website", "no web", "'Web-Adresse' hat ungültiges Format")]
    [TestCase("DateFromText", "", "'Datum von' ist erforderlich")]
    [TestCase("DateFromText", "abc", "'Datum von' hat ungültiges Format")]
    [TestCase("DateToText", "", "'Datum bis' ist erforderlich")]
    [TestCase("DateToText", "31.02.2030", "'Datum bis' hat ungültiges Format")]
    [TestCase("DateFromText", "01.01.2020", "'Datum von' muss mind. 2 Tage, max. 1 Jahr in der Zukunft liegen|'Anmeldeschluss' muss vor Turnierbeginn und mind. 1 Tag in der Zukunft liegen")]
    [TestCase("DateToText", "01.01.2020", "'Datum bis' muss mind. 2 Tage, max. 1 Jahr in der Zukunft liegen")]
    [TestCase("ClosingDateText", "01.01.2020", "'Anmeldeschluss' muss vor Turnierbeginn und mind. 1 Tag in der Zukunft liegen")]
    [TestCase("ClosingDateText", "abc", "'Anmeldeschluss' hat ungültiges Format")]
    [TestCase("ClosingDateText", "", "'Anmeldeschluss' ist erforderlich")]
    [TestCase("TimeFrom", "25:00", "'Uhrzeit von' hat ungültiges Format")]
    [TestCase("TimeFrom", "5", "'Uhrzeit von' hat ungültiges Format")]
    [TestCase("TimeFrom", "", "'Uhrzeit von' ist erforderlich")]
    [TestCase("TimeTo", "25:00", "'Uhrzeit bis' hat ungültiges Format")]
    [TestCase("TimeTo", "abc", "'Uhrzeit bis' hat ungültiges Format")]
    [TestCase("TimeTo", "", "'Uhrzeit bis' ist erforderlich")]
    [TestCase("NumOfTeams", "999", "'Anzahl Teams' zwischen 0 und 998")]
    [TestCase("NumOfTeams", "", "Der Wert kann nicht leer sein.")]
    [TestCase("NumPlayersMale", "7", "'Anzahl Herren' zwischen 0 und 6")]
    [TestCase("NumPlayersFemale", "x", "Der Wert 'x' ist ungültig für 'Anzahl Damen'.")]
    [TestCase("EntryFee", "999", "'Startgebühr' zwischen 0 und 998")]
    [TestCase("EntryFee", "", "Der Wert kann nicht leer sein.")]
    [TestCase("Bond", "-1", "'Kaution' zwischen 0 und 998")]
    [TestCase("Captcha", "41", "Lösung der Rechenaufgabe war nicht richtig.")]
    [TestCase("Captcha", "", "'Ergebnis der Rechenaufgabe im Bild' ist erforderlich|Lösung der Rechenaufgabe war nicht richtig.")]
    public async Task Invalid_Value_IsRejected(string field, string value, string expected)
    {
        var form = Form("invalid");
        form[field] = value;

        var html = await AssertRejected(form);

        Assert.That(string.Join("|", SummaryErrors(html)), Is.EqualTo(expected));
        if (field.StartsWith("Date") || field.StartsWith("Time") || field.StartsWith("Closing"))
            Assert.That(InputValue(html, field), Is.EqualTo(value), "The input is displayed again");
    }

    [TestCase("TournamentName", 255)]
    [TestCase("Organizer", 255)]
    [TestCase("Venue", 100)]
    [TestCase("PostalCode", 10)]
    [TestCase("City", 100)]
    [TestCase("Street", 100)]
    [TestCase("ContactAddress", 1024)]
    [TestCase("Info", 2048)]
    [TestCase("PostedByName", 50)]
    public async Task TooLong_Value_IsRejected(string field, int maxLength)
    {
        var form = Form("long");
        form[field] = new string('x', maxLength + 1);
        await AssertRejected(form);

        form[field] = new string('x', maxLength);
        await PostEntry(form);
        Assert.That(Fetch("long"), Is.Not.Null);
    }

    [TestCase("CountryId", 2, "")]
    [TestCase("Special", 512, "")]
    [TestCase("PostedByPassword", 64, "")]
    [TestCase("Email", 255, "@example.org")]
    [TestCase("Website", 255, ".example.org")]
    public async Task TooLong_ValueWithOtherConstraints_IsRejected(string field, int maxLength, string suffix)
    {
        var form = Form("long");
        form[field] = new string('x', maxLength + 1 - suffix.Length) + suffix;

        var html = await PostEntry(form);

        Assert.That(html, Does.Contain("Es sind Fehler aufgetreten"));
        Assert.That(Fetch("long"), Is.Null);
    }

    [TestCase("1", "0", "Zu wenige Spieler")]
    [TestCase("4", "3", "Zu viele Spieler")]
    public async Task Invalid_NumberOfPlayers_IsRejected(string male, string female, string expected)
    {
        var form = Form("players");
        form["NumPlayersMale"] = male;
        form["NumPlayersFemale"] = female;

        var html = await AssertRejected(form);

        Assert.That(SummaryErrors(html), Is.EqualTo(new[] { expected, expected }));
    }

    [Test]
    public async Task Invalid_Form_KeepsInput()
    {
        var form = Form("keep");
        form["TournamentName"] = " x  y ";
        form["Street"] = string.Empty;

        var html = await PostEntry(form);

        Assert.That(InputValue(html, "TournamentName"), Is.EqualTo(" x  y "));
        Assert.That(InputValue(html, "DateFromText"), Is.EqualTo(form["DateFromText"]));
        Assert.That(InputValue(html, "EntryFee"), Is.EqualTo("12,50"));
        Assert.That(html, Does.Contain("Neuer Turniereintrag"));
    }

    #endregion

    #region *** Duplicates ***

    [TestCase(true, false, true)]
    [TestCase(true, true, false)]
    [TestCase(false, false, false)]
    public async Task New_SimilarEntry_IsRejectedOnlyIfVisible(bool isApproved, bool isDeleted, bool isRejected)
    {
        Insert("existing", isApproved, isDeleted);

        var html = await PostEntry(Form("dupe"));

        var message = $"Es ist bereits ein Turnier (Sand indoor) am {StartDate:dd.MM.yyyy}, PLZ {PostalCode}, für 4 Damen / 2 Herren vorhanden.";
        Assert.That(html, isRejected ? Does.Contain(message) : Does.Not.Contain("bereits ein Turnier"));
        Assert.That(Fetch("dupe"), isRejected ? Is.Null : Is.Not.Null);
    }

    [TestCase("Surface", "1")]
    [TestCase("PostalCode", "other")]
    [TestCase("CountryId", "AT")]
    [TestCase("NumPlayersMale", "1")]
    [TestCase("NumPlayersFemale", "3")]
    public async Task New_EntryDifferingInOneCriterion_IsNoDuplicate(string field, string value)
    {
        Insert("existing");
        var form = Form("nodupe");
        form[field] = value;

        await PostEntry(form);

        Assert.That(Fetch("nodupe"), Is.Not.Null);
    }

    [Test]
    public async Task Change_ToSimilarHiddenEntry_IsSaved()
    {
        Insert("existing", isDeleted: true);
        var form = Form(Insert("mine", postalCode: "mine"));
        form["PostalCode"] = PostalCode;

        await PostEntry(form);

        Assert.That(Fetch("mine")!.PostalCode, Is.EqualTo(PostalCode));
    }

    [Test]
    public async Task Change_ToSimilarEntry_IsRejected()
    {
        Insert("existing");
        var mine = Insert("mine", postalCode: "mine");
        var form = Form(mine);
        form["PostalCode"] = $"  {PostalCode}";

        var html = await PostEntry(form);

        Assert.That(html, Does.Contain("Es ist bereits ein Turnier (Sand indoor)"));
        Assert.That(InputValue(html, "PostalCode"), Is.EqualTo(PostalCode), "The normalized value is displayed");
        Assert.That(Fetch("mine")!.PostalCode, Is.EqualTo("mine"));
    }

    #endregion

    #region *** Change ***

    [Test]
    public async Task ChangeForm_ShowsStoredValues()
    {
        var existing = Insert("form");

        var html = await Html(await Client.GetAsync($"/calendar/entry/{existing.Guid}"));

        var names = new[] { "Guid", "TournamentName", "Organizer", "DateFromText", "TimeFrom", "DateToText", "TimeTo", "ClosingDateText", "NumOfTeams",
            "NumPlayersFemale", "NumPlayersMale", "Venue", "PostalCode", "City", "Street", "Email", "Website", "EntryFee", "Bond", "PostedByName", "PostedByEmail" };
        var form = Form(existing);
        Assert.That(names.Select(n => $"{n}={InputValue(html, n)}"), Is.EqualTo(names.Select(n => $"{n}={form[n]}")));
        Assert.That(html, Does.Contain("Turniereintrag ändern").And.Contain("Letzte Änderung: 03.02.2020 - 04:05:06")
            .And.Contain("bis zum Veranstaltungsdatum im Turnierkalender sichtbar").And.Contain("showLocationOnGoogleMaps(48.1, 11.5)"));
        Assert.That(SelectedOptions(html), Is.EqualTo("MinMaxFemale=1,MinMaxMale=2,PlayingAbilityFrom=3,PlayingAbilityTo=5,Surface=2,CountryId=DE"));
        Assert.That(InputTag(html, "TournamentName"), Does.Contain("maxlength=\"255\""));
        Assert.That(InputTag(html, "PostalCode"), Does.Contain("maxlength=\"10\""));
    }

    [Test]
    public async Task NewForm_ShowsDefaults()
    {
        var html = await Html(await Client.GetAsync("/calendar/entry"));

        var from = DateTime.Today.AddDays(2);
        var values = new[] { "Guid", "DateFromText", "TimeFrom", "DateToText", "TimeTo", "ClosingDateText", "NumOfTeams", "NumPlayersFemale", "NumPlayersMale", "EntryFee", "Bond" }
            .Select(n => InputValue(html, n));
        Assert.That(string.Join("|", values), Is.EqualTo($"|{from:dd.MM.yyyy}|09:00|{from:dd.MM.yyyy}|18:00|{from.AddDays(-1):dd.MM.yyyy}|0|3|3|0,00|0,00"));
        Assert.That(html, Does.Contain("Letzte Änderung: keine"));
        Assert.That(SelectedOptions(html), Is.EqualTo("MinMaxFemale=0,MinMaxMale=0,PlayingAbilityFrom=1,PlayingAbilityTo=1,Surface=1"));
    }

    [Test]
    public async Task ChangeForm_UnknownOrInvalidGuid()
    {
        var unknown = await Client.GetAsync($"/calendar/entry/{Guid.NewGuid():N}");
        var invalid = await Client.GetAsync("/calendar/entry/not-a-guid");

        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(unknown.Headers.Location!.ToString(), Is.EqualTo("/calendar/entry").IgnoreCase);
        Assert.That(invalid.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Change_SavesPostedValuesAndKeepsTheRest()
    {
        var existing = Insert("change");
        var form = Form("change");
        form["Guid"] = existing.Guid;
        form["TournamentName"] = "Neuer Name";
        form["EntryFee"] = "7,25";
        form["ShowTournament"] = "true";

        var html = await PostEntry(form);

        var row = Fetch("change")!;
        Assert.That((row.Id, row.Guid, row.CreatedOn, row.ApprovedOn, row.DeletedOn), Is.EqualTo((existing.Id, existing.Guid, LongAgo, (DateTime?) LongAgo, (DateTime?) null)));
        Assert.That(row.ModifiedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That((row.TournamentName, row.EntryFee), Is.EqualTo(("Neuer Name", 7.25m)));
        Assert.That(new[] { row.PostedByPassword, row.CreatedByUser, row.AttachmentFile, row.Special }, Is.EqualTo(new[] { "P", "U", "A", "S" }));
        Assert.That(html, Does.Contain("und wird im Kalender gezeigt").And.Not.Contain("geschickt"));
        Assert.That(Directory.GetFiles(MailDirectory), Is.Empty);
    }

    [Test]
    public async Task Change_ClearedOptionalFields_AreEmpty()
    {
        var existing = Insert("clear");
        var form = Form(existing);
        form["Email"] = form["Website"] = form["Info"] = string.Empty;

        await PostEntry(form);

        var row = Fetch("clear")!;
        Assert.That(new[] { row.Email, row.Website, row.Info }, Has.All.EqualTo(string.Empty));
    }

    [Test]
    public async Task Change_WithoutChanges_KeepsModificationDateAndCoordinates()
    {
        var existing = Insert("same");

        await PostEntry(Form(existing));

        var row = Fetch("same")!;
        Assert.That(row.ModifiedOn, Is.EqualTo(LongAgo));
        Assert.That(Describe(row), Is.EqualTo(Describe(existing)));
    }

    /// <summary>
    /// Columns with NULL are treated like empty strings, and stay NULL when not posted.
    /// </summary>
    [Test]
    public async Task Change_RowWithNullColumns_Works()
    {
        var existing = Insert("null", withNulls: true);
        var form = Form(existing);
        form["Venue"] = "Neue Halle";

        await PostEntry(form);

        var row = Fetch("null")!;
        Assert.That(row.Venue, Is.EqualTo("Neue Halle"));
        Assert.That(new[] { "Special", "PostedByPassword", "CreatedByUser", "AttachmentFile" }.Select(n => row.Fields[n].CurrentValue), Has.All.Null);
    }

    [TestCase("Street", "Neuweg 9", true)]
    [TestCase("PostalCode", "other", true)]
    [TestCase("City", "Ulm", true)]
    [TestCase("CountryId", "AT", true)]
    [TestCase("Venue", "Neue Halle", false)]
    [TestCase("Street", " Altweg 2 ", false)]
    public async Task Change_StartsGeocodingOnlyIfAddressChanged(string field, string value, bool isRequested)
    {
        var form = Form(Insert("geo"));
        form[field] = value;

        await PostEntry(form);

        var row = Fetch("geo")!;
        Assert.That(row.Fields[field].CurrentValue, Is.EqualTo(value.Trim()));
        Assert.That(Proxy.RequestedHosts, Is.EqualTo(isRequested ? new[] { "maps.googleapis.com" } : Array.Empty<string>()));
        Assert.That((row.Latitude, row.Longitude), Is.EqualTo(isRequested ? ((double?) null, (double?) null) : (48.1, 11.5)),
            "The coordinates of the old address are not kept for a new one");
    }

    [Test]
    public async Task Change_WithoutStoredCoordinates_RepeatsGeocoding()
    {
        var form = Form(Insert("geo"));
        form["Street"] = "Neuweg 9";
        await PostEntry(form);
        Assert.That(Fetch("geo")!.Latitude, Is.Null, "Test setup");
        Proxy.RequestedHosts.Clear();

        await PostEntry(form);

        Assert.That(Proxy.RequestedHosts, Is.EqualTo(new[] { "maps.googleapis.com" }));
    }

    [TestCase("false")]
    [TestCase("true")]
    public async Task Change_ShowTournament_HidesOrShowsEntry(string value)
    {
        var existing = Insert("toggle", isDeleted: value == "true");
        var form = Form(existing);
        form["ShowTournament"] = value;

        var html = await PostEntry(form);

        var row = Fetch("toggle")!;
        Assert.That(row.ApprovedOn, Is.EqualTo(LongAgo));
        Assert.That(row.DeletedOn, value == "true" ? Is.Null : Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That(row.ModifiedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That(html, Does.Contain(value == "true" ? "und wird im Kalender gezeigt" : "wird aber im Kalender nicht gezeigt"));
        Assert.That(Directory.GetFiles(MailDirectory), Is.Empty);
    }

    [TestCase("true")]
    [TestCase("false")]
    public async Task Change_UnapprovedEntry_IsApprovedAndSendsMail(string value)
    {
        var existing = Insert("unapproved", isApproved: false);
        var form = Form(existing);
        form["ShowTournament"] = value;

        await PostEntry(form);

        var row = Fetch("unapproved")!;
        Assert.That(row.ApprovedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That(row.DeletedOn.HasValue, Is.EqualTo(value == "false"));
        Assert.That(SingleMail(), Does.Contain(existing.Guid));
    }

    [TestCase(true, false, true)]
    [TestCase(true, true, false)]
    [TestCase(false, false, false)]
    public async Task Change_InvalidForm_ShowsStoredStatus(bool isApproved, bool isDeleted, bool isVisible)
    {
        var existing = Insert("inv", isApproved, isDeleted);
        var form = Form(existing);
        form["Street"] = string.Empty;

        var html = await PostEntry(form);

        Assert.That(html, Does.Contain("Turniereintrag ändern").And.Contain("Letzte Änderung: 03.02.2020 - 04:05:06"));
        Assert.That(html, Does.Contain(isVisible ? "bis zum Veranstaltungsdatum im Turnierkalender sichtbar" : "derzeit nicht sichtbar"));
        Assert.That(InputValue(html, "Guid"), Is.EqualTo(existing.Guid));
        Assert.That(Describe(Fetch("inv")), Is.EqualTo(Describe(existing)));
    }

    [Test]
    public async Task Change_UnknownGuid_RedirectsToNewEntry()
    {
        var form = Form("unknown");
        form["Guid"] = Guid.NewGuid().ToString("N");

        var response = await PostEntryRaw(form);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("/calendar/entry").IgnoreCase);
        Assert.That(Fetch("unknown"), Is.Null);
    }

    [Test]
    public async Task Change_ForeignFields_AreIgnored()
    {
        var existing = Insert("foreign");
        var form = Form(existing);
        foreach (var name in new[] { "ApprovedOn", "DeletedOn", "CreatedOn", "ModifiedOn", "DateFrom", "DateTo", "ClosingDate" }) form[name] = "2001-01-01";
        foreach (var name in new[] { "CreatedByUser", "AttachmentFile" }) form[name] = "x";
        foreach (var name in new[] { "IsNew", "IsMinPlayersMale" }) form[name] = "true";
        form["Id"] = "1";

        await PostEntry(form);

        var row = Fetch("foreign")!;
        Assert.That(Describe(row), Is.EqualTo(Describe(existing)));
        Assert.That((row.Id, row.CreatedOn, row.ModifiedOn, row.ApprovedOn, row.DeletedOn),
            Is.EqualTo((existing.Id, LongAgo, LongAgo, (DateTime?) LongAgo, (DateTime?) null)));
    }

    /// <summary>
    /// These fields are not part of the form, but they are accepted when posted.
    /// </summary>
    [Test]
    public async Task New_FieldsMissingInTheForm_AreAccepted()
    {
        var form = Form("hidden");
        form["Special"] = "special";
        form["PostedByPassword"] = "secret";
        form["Latitude"] = "48,5";
        form["Longitude"] = "11,25";

        await PostEntry(form);

        var row = Fetch("hidden")!;
        Assert.That((row.Special, row.PostedByPassword, row.Latitude, row.Longitude), Is.EqualTo(("special", "secret", (double?) 48.5, (double?) 11.25)));
    }

    #endregion

    #region *** Approve ***

    [TestCase(false)]
    [TestCase(true)]
    public async Task Approve_SetsOnlyApprovalDate(bool withNulls)
    {
        var existing = Insert("approve", isApproved: false, withNulls: withNulls);

        var html = await Html(await Client.GetAsync($"/calendar/approve/{existing.Guid}"));

        var row = Fetch("approve")!;
        Assert.That(html, Does.Contain("msg-success").And.Contain("und wird jetzt im Kalender gezeigt").And.Contain($"/calendar/{existing.Id}\"").IgnoreCase);
        Assert.That(row.ApprovedOn, Is.EqualTo(DateTime.Now).Within(1).Minutes);
        Assert.That((row.ModifiedOn, row.DeletedOn), Is.EqualTo((LongAgo, (DateTime?) null)));
        Assert.That(Describe(row), Is.EqualTo(Describe(existing)));
        Assert.That(NullColumns(row), Is.EqualTo(NullColumns(existing)));
    }

    [Test]
    public async Task Approve_ApprovedAndHiddenEntry_ChangesNothing()
    {
        var existing = Insert("approve", isDeleted: true);

        var html = await Html(await Client.GetAsync($"/calendar/approve/{existing.Guid}"));

        var row = Fetch("approve")!;
        Assert.That(html, Does.Contain("msg-success"));
        Assert.That((row.ApprovedOn, row.DeletedOn, row.ModifiedOn), Is.EqualTo((existing.ApprovedOn, existing.DeletedOn, existing.ModifiedOn)));
    }

    [Test]
    public async Task Approve_DuplicateOfHiddenEntry_IsApproved()
    {
        Insert("other", isDeleted: true);
        var existing = Insert("approve", isApproved: false);

        await Client.GetAsync($"/calendar/approve/{existing.Guid}");

        Assert.That(Fetch("approve")!.ApprovedOn, Is.Not.Null);
    }

    [Test]
    public async Task Approve_Duplicate_IsRejected()
    {
        var other = Insert("other");
        var existing = Insert("approve", isApproved: false);

        var html = await Html(await Client.GetAsync($"/calendar/approve/{existing.Guid}"));

        Assert.That(html, Does.Contain("Ein identischer Eintrag").And.Contain($"/calendar/{other.Id}\"").IgnoreCase);
        Assert.That(Fetch("approve")!.ApprovedOn, Is.Null);
    }

    [TestCase("")]
    [TestCase("/unknown")]
    public async Task Approve_UnknownGuid_ShowsError(string guid)
    {
        var html = await Html(await Client.GetAsync($"/calendar/approve{guid}"));

        Assert.That(html, Does.Contain("msg-error").And.Contain("nicht zu finden"));
    }

    #endregion

    #region *** Display ***

    [TestCase(true, false, true)]
    [TestCase(false, false, false)]
    [TestCase(true, true, false)]
    public async Task Display_ShowsOnlyActiveEntries(bool isApproved, bool isDeleted, bool isVisible)
    {
        var id = Insert("display", isApproved, isDeleted).Id;
        await PurgeCache();

        var overview = await Html(await Client.GetAsync("/calendar"));
        var list = await Html(await Client.GetAsync("/synd/calendar.html"));
        var single = await Client.GetAsync($"/calendar/{id}");

        Assert.That(overview.Contains($"<tr id=\"{id}\""), Is.EqualTo(isVisible));
        Assert.That(list.Contains($"/calendar/{id}\"", StringComparison.OrdinalIgnoreCase), Is.EqualTo(isVisible));
        Assert.That(single.StatusCode, Is.EqualTo(isVisible ? HttpStatusCode.OK : HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Display_Overview_ShowsColumns()
    {
        var id = Insert("overview").Id;
        await PurgeCache();

        var withoutLocation = await Html(await Client.GetAsync("/calendar"));
        var withLocation = await Html(await GetWithLocation("/calendar"));
        var list = await Html(await Client.GetAsync("/synd/calendar.html"));

        Assert.That(Cells(TableRow(withoutLocation, $"<tr id=\"{id}\"")), Is.EqualTo($"{StartDate:dd.MM.yy}|Alt-Cup|Mixed|Sand indoor|DE-{PostalCode}||"));
        Assert.That(Cells(TableRow(withLocation, $"<tr id=\"{id}\"")), Is.EqualTo($"{StartDate:dd.MM.yy}|Alt-Cup|Mixed|Sand indoor|DE-{PostalCode}|0|"));
        Assert.That(TableRow(withoutLocation, $"<tr id=\"{id}\""), Does.Contain("Details zu \"Alt-Cup\" - Alt e.V."));
        Assert.That(withoutLocation, Does.Contain("toggleColumn(table, 5, false)"));
        Assert.That(withLocation, Does.Contain("toggleColumn(table, 5, true)"));
        Assert.That(list, Does.Contain("Organisator: Alt e.V., Ort: München").And.Contain("Alt-Cup").And.Contain($"DE-{PostalCode}"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Display_SingleEntry_ShowsAllDetails(bool withLocation)
    {
        var url = $"/calendar/{Insert("single").Id}";
        await PurgeCache();

        var html = await Html(withLocation ? await GetWithLocation(url) : await Client.GetAsync(url));

        var table = Regex.Match(html, "<table id=\"single-tournament-table\".*?</table>", RegexOptions.Singleline).Value;
        Assert.That(Cells(table), Is.EqualTo(
            $"S|Alt-Cup|{StartDate:ddd, dd.MM.yyyy} bis {StartDate.AddDays(1):ddd, dd.MM.yyyy}|10:00 bis 17:00|{StartDate.AddDays(-7):ddd, dd.MM.yyyy}|" +
            "6er-Mixed - 6 Spieler, mind. 4 Damen 8 Mannschaften|Bezirksklasse bis Landesliga|Sand indoor|" +
            $"DE {PostalCode} München, Altweg 2{(withLocation ? " Luftlinie: 0 km zur Karte scrollen" : "")}|Alte Halle|Alt e.V. E-Mail Web|" +
            "Zeile 1 Zeile 2|5,00 Euro plus 10,00 Euro Kaution|Info 1 Info 2"));
        Assert.That(html, Does.Contain("mailto:old@example.org").And.Contain("href=\"http://old.example.org\"")
            .And.Contain("ShowLocationOnGoogleMaps(48.1, 11.5)")
            .And.Contain(withLocation ? "https://maps.google.de/maps?saddr=48.1,11.5&daddr=48.1,11.5" : "https://maps.google.de?q=48.1,11.5"));
        Assert.That(html, Does.Not.Contain("Bearbeiten"));
    }

    [Test]
    public async Task Display_SingleEntry_WithNullColumns()
    {
        var id = Insert("nulls", withNulls: true).Id;
        await PurgeCache();

        var html = await Html(await Client.GetAsync($"/calendar/{id}"));

        Assert.That(html, Does.Contain("Alt-Cup").And.Not.Contain("mailto:"));
    }

    [Test]
    public async Task Display_SingleEntry_EditorGetsEditLink()
    {
        var existing = Insert("editor");
        await PurgeCache();
        await SignIn();

        var html = await Html(await Client.GetAsync($"/calendar/{existing.Id}"));

        Assert.That(html, Does.Contain($"/calendar/entry/{existing.Guid}\">Bearbeiten").IgnoreCase);
    }

    [Test]
    public async Task Display_AfterApproval_IsUpdatedImmediately()
    {
        var existing = Insert("cache", isApproved: false);
        await PurgeCache();
        var before = await Html(await Client.GetAsync("/calendar"));

        await Client.GetAsync($"/calendar/approve/{existing.Guid}");
        var after = await Html(await Client.GetAsync("/calendar"));

        Assert.That((before.Contains($"<tr id=\"{existing.Id}\""), after.Contains($"<tr id=\"{existing.Id}\"")), Is.EqualTo((false, true)));
    }

    [Test]
    public async Task Newsletter_Show_DoesNotCreateRow()
    {
        using var da = DbContext.GetNewAdapter();
        var before = da.GetDbCount(new EntityCollection<SentNewsletterEntity>(), null);

        var html = await Html(await Client.GetAsync("/nl/show"));

        Assert.That(html, Is.EqualTo("show"));
        Assert.That(da.GetDbCount(new EntityCollection<SentNewsletterEntity>(), null), Is.EqualTo(before));
    }

    [Test]
    public async Task Newsletter_ContainsEntriesModifiedSinceLastNewsletter()
    {
        using var da = DbContext.GetNewAdapter();
        Assume.That(da.GetDbCount(new EntityCollection<SentNewsletterEntity>(), null), Is.Zero, "Requires an empty SentNewsletters table");
        var newsletter = new SentNewsletterEntity { StartedOn = new DateTime(2090, 1, 1), CompletedOn = new DateTime(2090, 1, 1), NumOfTournaments = 0, NumOfRecipients = 0 };
        await da.SaveEntityAsync(newsletter, true);

        try
        {
            Insert("nl-old");
            Insert("nl-new", modifiedOn: new DateTime(2091, 1, 1), postalCode: "new");
            Insert("nl-hidden", isDeleted: true, modifiedOn: new DateTime(2091, 1, 1), postalCode: "hidden");
            await PurgeCache();

            using var scope = Factory.Services.CreateScope();
            var model = await new Models.Newsletter.NewsletterModel(scope.ServiceProvider.GetRequiredService<IAppDb>(), new UserLocation(null, null))
                .InitializeAndLoad(CancellationToken.None);

            Assert.That(model.GetCalendarDisplayModel().Select(t => t.PostedByEmail), Is.EqualTo(new[] { $"ct-{RunId}-nl-new@example.org" }));
        }
        finally
        {
            await da.DeleteEntityAsync(newsletter);
        }
    }

    [TestCase(true, false, true)]
    [TestCase(true, true, true)]
    [TestCase(false, false, false)]
    public async Task Collect_FindsApprovedEntries(bool isApproved, bool isDeleted, bool isFound)
    {
        Insert("collect", isApproved, isDeleted);
        var originalFolder = Storage.StorageFolder;
        Storage.StorageFolder = Path.Combine(Path.GetTempPath(), $"tc-collect-{RunId}");
        Directory.CreateDirectory(Storage.StorageFolder);

        try
        {
            TourneyInfo Tourney(string name, string link) => new() { ProviderId = 1, Name = name, Date = StartDate, City = "München", Link = link, CollectedOn = DateTime.Today };
            Storage.SaveTourneysToFile(new CollectedTourneys { Tourneys = [Tourney("Alt Cup", "https://example.org/1"), Tourney("Anderes Turnier", "https://example.org/2")] }, DateTime.Today, true);
            using var scope = Factory.Services.CreateScope();

            var model = await Models.Collect.CollectionModelFactory.CreateListModel(DateTime.MaxValue, scope.ServiceProvider.GetRequiredService<IAppDb>(), CancellationToken.None);

            Assert.That(model.Errors, Is.Empty);
            Assert.That(model.ExistInCalendar, Is.EqualTo(isFound ? new[] { "https://example.org/1" } : Array.Empty<string>()));
        }
        finally
        {
            Directory.Delete(Storage.StorageFolder, true);
            Storage.StorageFolder = originalFolder;
        }
    }

    #endregion

    #region *** Helpers ***

    private Dictionary<string, string> Form(string name) => new()
    {
        ["TournamentName"] = "Test-Cup",
        ["Organizer"] = "VC Test",
        ["DateFromText"] = StartDate.ToString(DateFormat),
        ["TimeFrom"] = "09:30",
        ["DateToText"] = StartDate.AddDays(1).ToString(DateFormat),
        ["TimeTo"] = "18:15",
        ["ClosingDateText"] = StartDate.AddDays(-5).ToString(DateFormat),
        ["NumOfTeams"] = "12",
        ["MinMaxFemale"] = "1",
        ["NumPlayersFemale"] = "4",
        ["MinMaxMale"] = "2",
        ["NumPlayersMale"] = "2",
        ["PlayingAbilityFrom"] = "3",
        ["PlayingAbilityTo"] = "5",
        ["Surface"] = "2",
        ["Venue"] = "Halle Süd",
        ["CountryId"] = "DE",
        ["PostalCode"] = PostalCode,
        ["City"] = "Augsburg",
        ["Street"] = "Teststr. 1",
        ["ContactAddress"] = "Erika Muster",
        ["Email"] = "contact@example.org",
        ["Website"] = "https://www.example.org",
        ["EntryFee"] = "12,50",
        ["Bond"] = "30",
        ["Info"] = "Info",
        ["PostedByName"] = "Max Muster",
        ["PostedByEmail"] = $"ct-{RunId}-{name}@example.org",
        ["Captcha"] = CaptchaText
    };

    private static Dictionary<string, string> Form(CalendarEntity e) => new()
    {
        ["Guid"] = e.Guid,
        ["TournamentName"] = e.TournamentName,
        ["Organizer"] = e.Organizer,
        ["DateFromText"] = e.DateFrom.ToString(DateFormat),
        ["TimeFrom"] = e.DateFrom.ToString("HH:mm"),
        ["DateToText"] = e.DateTo.ToString(DateFormat),
        ["TimeTo"] = e.DateTo.ToString("HH:mm"),
        ["ClosingDateText"] = e.ClosingDate.ToString(DateFormat),
        ["NumOfTeams"] = e.NumOfTeams.ToString(),
        ["MinMaxFemale"] = "1",
        ["NumPlayersFemale"] = e.NumPlayersFemale.ToString(),
        ["MinMaxMale"] = "2",
        ["NumPlayersMale"] = e.NumPlayersMale.ToString(),
        ["PlayingAbilityFrom"] = e.PlayingAbilityFrom.ToString(),
        ["PlayingAbilityTo"] = e.PlayingAbilityTo.ToString(),
        ["Surface"] = e.Surface.ToString(),
        ["Venue"] = e.Venue,
        ["CountryId"] = e.CountryId,
        ["PostalCode"] = e.PostalCode,
        ["City"] = e.City,
        ["Street"] = e.Street,
        ["ContactAddress"] = e.ContactAddress,
        ["Email"] = e.Email,
        ["Website"] = e.Website,
        ["EntryFee"] = $"{e.EntryFee:0.00}",
        ["Bond"] = $"{e.Bond:0.00}",
        ["Info"] = e.Info,
        ["PostedByName"] = e.PostedByName,
        ["PostedByEmail"] = e.PostedByEmail,
        ["ShowTournament"] = "true",
        ["Captcha"] = CaptchaText
    };

    private CalendarEntity Insert(string name, bool isApproved = true, bool isDeleted = false, bool withNulls = false, DateTime? modifiedOn = null, string? postalCode = null)
    {
        var entity = new CalendarEntity
        {
            Guid = Guid.NewGuid().ToString("N"),
            TournamentName = "Alt-Cup",
            DateFrom = StartDate.AddHours(10),
            DateTo = StartDate.AddDays(1).AddHours(17),
            ClosingDate = StartDate.AddDays(-7),
            Venue = "Alte Halle",
            CountryId = "DE",
            PostalCode = postalCode ?? PostalCode,
            City = "München",
            Street = "Altweg 2",
            Latitude = 48.1,
            Longitude = 11.5,
            NumOfTeams = 8,
            NumPlayersMale = 2,
            NumPlayersFemale = 4,
            IsMinPlayersMale = false,
            IsMinPlayersFemale = true,
            Surface = 2,
            PlayingAbilityFrom = 3,
            PlayingAbilityTo = 5,
            EntryFee = 5,
            Bond = 10,
            Info = "Info 1\r\nInfo 2",
            Organizer = "Alt e.V.",
            ContactAddress = "Zeile 1\r\nZeile 2",
            Email = withNulls ? null : "old@example.org",
            Website = withNulls ? null : "http://old.example.org",
            PostedByName = "Max Alt",
            PostedByEmail = $"ct-{RunId}-{name}@example.org",
            PostedByPassword = withNulls ? null : "P",
            CreatedByUser = withNulls ? null : "U",
            AttachmentFile = withNulls ? null : "A",
            Special = withNulls ? null : "S",
            CreatedOn = LongAgo,
            ModifiedOn = modifiedOn ?? LongAgo,
            ApprovedOn = isApproved ? LongAgo : null,
            DeletedOn = isDeleted ? LongAgo : null
        };
        using var da = DbContext.GetNewAdapter();
        Assert.That(da.SaveEntity(entity, true), Is.True, "Test setup: insert failed");

        if (withNulls)
        {
            // The database default for omitted values is an empty string
            var values = new CalendarEntity();
            foreach (var column in new[] { "Email", "Website", "PostedByPassword", "CreatedByUser", "AttachmentFile", "Special" })
            {
                values.Fields[column].CurrentValue = null;
                values.Fields[column].IsChanged = true;
            }
            da.UpdateEntitiesDirectly(values, new RelationPredicateBucket(CalendarFields.Id == entity.Id));
            entity = Fetch(name)!;
            Assert.That(NullColumns(entity), Is.Not.Empty, "Test setup: columns are not NULL");
        }

        return entity;
    }

    private CalendarEntity? Fetch(string name)
    {
        var entity = new CalendarEntity();
        using var da = DbContext.GetNewAdapter();
        return da.FetchEntityUsingUniqueConstraint(entity, new PredicateExpression(CalendarFields.PostedByEmail == $"ct-{RunId}-{name}@example.org")) ? entity : null;
    }

    private ValueTask PurgeCache() => CalendarCachePurge.PurgeAsync(Factory.Services);

    private static string NullColumns(CalendarEntity e)
    {
        return string.Join(",", Enumerable.Range(0, e.Fields.Count).Select(i => e.Fields[i])
            .Where(f => f.DataType == typeof(string) && f.CurrentValue is null).Select(f => f.Name));
    }

    private static string Describe(CalendarEntity? e)
    {
        return e is null
            ? "<no row>"
            : FormattableString.Invariant($"{e.TournamentName}|{e.DateFrom:yyyy-MM-dd HH:mm}|{e.DateTo:yyyy-MM-dd HH:mm}|{e.ClosingDate:yyyy-MM-dd}|") +
              FormattableString.Invariant($"{e.Venue}|{e.CountryId}|{e.PostalCode}|{e.City}|{e.Street}|lat={e.Latitude}|lng={e.Longitude}|") +
              FormattableString.Invariant($"teams={e.NumOfTeams}|m={e.NumPlayersMale}|f={e.NumPlayersFemale}|minM={e.IsMinPlayersMale}|minF={e.IsMinPlayersFemale}|") +
              FormattableString.Invariant($"{e.Surface}|{e.PlayingAbilityFrom}-{e.PlayingAbilityTo}|{e.EntryFee:0.00}|{e.Bond:0.00}|") +
              $"{e.Info}|{e.Organizer}|{e.ContactAddress}|{e.Email}|{e.Website}|{e.PostedByName}|{e.PostedByEmail}|{e.PostedByPassword}|{e.CreatedByUser}|{e.AttachmentFile}|{e.Special}";
    }

    private async Task<HttpResponseMessage> PostEntryRaw(Dictionary<string, string> form)
    {
        // The cookie container of the client returns the antiforgery cookie
        var token = InputValue(await Html(await Client.GetAsync("/calendar/entry")), AntiForgeryTokenExtractor.AntiForgeryFieldName);
        return await Client.PostAsync("/calendar/entry", new FormUrlEncodedContent(
            new Dictionary<string, string>(form) { [AntiForgeryTokenExtractor.AntiForgeryFieldName] = token }));
    }

    private async Task<string> PostEntry(Dictionary<string, string> form) => await Html(await PostEntryRaw(form));

    private async Task<string> AssertRejected(Dictionary<string, string> form)
    {
        var html = await PostEntry(form);
        Assert.That(html, Does.Contain("Es sind Fehler aufgetreten"));
        Assert.That(Fetch(Regex.Match(form["PostedByEmail"], "-([a-z]+)@").Groups[1].Value), Is.Null);
        Assert.That(Directory.GetFiles(MailDirectory), Is.Empty);
        Assert.That(Proxy.RequestedHosts, Is.Empty);
        return html;
    }

    private static string[] SummaryErrors(string html)
    {
        var summary = Regex.Match(html, "<div class=\"[^\"]*validation-summary-errors.*?</div>", RegexOptions.Singleline).Value;
        return Regex.Matches(summary, "<li>(.*?)</li>").Select(m => m.Groups[1].Value).ToArray();
    }

    private async Task SignIn()
    {
        var token = InputValue(await Html(await Client.GetAsync("/sign-in")), AntiForgeryTokenExtractor.AntiForgeryFieldName);
        var response = await Client.PostAsync("/sign-in", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            [AntiForgeryTokenExtractor.AntiForgeryFieldName] = token,
            ["EmailOrUsername"] = "admin",
            ["Password"] = "password"
        }));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), "Sign-in failed");
    }

    private async Task<HttpResponseMessage> GetWithLocation(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Cookie", $"{CookieService.LocationCookieName}={Uri.EscapeDataString("48.1|11.5")}");
        return await Client.SendAsync(request);
    }

    private static string TableRow(string html, string start)
    {
        var index = html.IndexOf(start, StringComparison.Ordinal);
        Assert.That(index, Is.GreaterThan(-1), "Row not found");
        return html[index..html.IndexOf("</tr>", index, StringComparison.Ordinal)];
    }

    private static string Cells(string html)
    {
        return string.Join("|", Regex.Matches(html, "<td[^>]*>(.*?)</td>", RegexOptions.Singleline)
            .Select(m => Regex.Replace(Regex.Replace(m.Groups[1].Value, "<[^>]*>", " "), "\\s+", " ").Trim()));
    }

    private static string SelectedOptions(string html)
    {
        return string.Join(",", Regex.Matches(html, "<select[^>]*name=\"(\\w+)\"[^>]*>(.*?)</select>", RegexOptions.Singleline)
            .Select(m => (Name: m.Groups[1].Value, Option: Regex.Match(m.Groups[2].Value, "<option[^>]*selected=\"selected\"[^>]*>").Value))
            .Where(s => s.Option.Length > 0)
            .Select(s => $"{s.Name}={Regex.Match(s.Option, "value=\"([^\"]*)\"").Groups[1].Value}"));
    }

    #endregion
}
