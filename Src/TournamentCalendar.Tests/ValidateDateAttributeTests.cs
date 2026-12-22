using System.ComponentModel.DataAnnotations;
using NUnit.Framework;
using TournamentCalendar.Models.Calendar;

namespace TournamentCalendar.Tests;

[TestFixture]
public class ValidateDateAttributeTests
{
    private static ValidationResult? Validate(string? value) =>
        new ValidateDateAttribute().GetValidationResult(value, new ValidationContext(new object()) { DisplayName = "Datum von" });

    [Test]
    public void Accepts_OnlyFromTwoDaysUpToOneYearAhead()
    {
        var min = DateTime.Today.AddDays(2);
        var max = DateTime.Today.AddYears(1);

        Assert.Multiple(() =>
        {
            Assert.That(Validate(min.AddDays(-1).ToShortDateString()), Is.Not.Null);
            Assert.That(Validate(min.ToShortDateString()), Is.Null);
            Assert.That(Validate(max.ToShortDateString()), Is.Null);
            Assert.That(Validate(max.AddDays(1).ToShortDateString()), Is.Not.Null);
        });
    }

    [Test]
    public void Rejection_UsesDisplayNameInMessage()
    {
        var result = Validate(DateTime.Today.AddDays(1).ToShortDateString());

        Assert.That(result?.ErrorMessage, Is.EqualTo("'Datum von' muss mind. 2 Tage, max. 1 Jahr in der Zukunft liegen"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("abc")]
    public void EmptyOrUnparseable_IsLeftToFormatAttribute(string? value)
    {
        Assert.That(Validate(value), Is.Null);
    }
}
