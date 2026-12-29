using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;
using TournamentCalendar.Data.Ef;
using TournamentCalendar.Data.Ef.Entities;
using TournamentCalendar.Domain.Models;

namespace TournamentCalendar.Tests;

/// <summary>
/// Checks the EF column lengths against the domain limits and the existing DDL. Builds the model only, no database is needed.
/// </summary>
[TestFixture]
public class EntityLengthTests
{
    private static readonly IModel Model = new AppDbContext(
        new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=unused;Database=unused").Options).Model;

    private static IEnumerable<TestCaseData> DomainLimits() =>
        DomainLimitsOf(typeof(Tournament), typeof(CalendarEntry))
            .Concat(DomainLimitsOf(typeof(InfoServiceRegistration), typeof(InfoServiceEntry)));

    // Pairs each "...MaxLength" constant with the entity property of the same name, e.g. Tournament.InfoMaxLength -> CalendarEntry.Info
    private static IEnumerable<TestCaseData> DomainLimitsOf(Type domainType, Type entityType) =>
        domainType.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.Name.EndsWith("MaxLength", StringComparison.Ordinal))
            .Select(f =>
            {
                var property = f.Name[..^"MaxLength".Length];
                return new TestCaseData(entityType, property, (int)f.GetRawConstantValue()!)
                    .SetName($"{entityType.Name}.{property}");
            });

    [TestCaseSource(nameof(DomainLimits))]
    public void Column_IsAtLeastAsWideAsDomainLimit(Type entityType, string propertyName, int domainMaxLength)
    {
        var property = Model.FindEntityType(entityType)?.FindProperty(propertyName);

        Assert.That(property, Is.Not.Null, $"{entityType.Name} has no property {propertyName}");
        Assert.That(property!.GetMaxLength(), Is.GreaterThanOrEqualTo(domainMaxLength));
    }

    [Test]
    public void StringColumns_AreNvarcharOfTheirMaxLength()
    {
        var mismatches = Model.GetEntityTypes()
            .SelectMany(e => e.GetProperties())
            .Where(p => p.ClrType == typeof(string))
            .Where(p => p.GetColumnType() != $"nvarchar({p.GetMaxLength()})")
            .Select(p => $"{p.DeclaringType.Name}.{p.Name}")
            .ToList();

        Assert.That(mismatches, Is.Empty);
    }
}
