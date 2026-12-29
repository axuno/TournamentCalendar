using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;
using TournamentCalendar.Data.Ef;

namespace TournamentCalendar.Tests;

/// <summary>
/// Checks the EF relationships against the foreign keys of the existing DDL. Builds the model only, no database is needed.
/// </summary>
[TestFixture]
public class EntityRelationshipTests
{
    private static readonly IModel Model = new AppDbContext(
        new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=unused;Database=unused").Options).Model;

    private static IEnumerable<IForeignKey> ForeignKeys() =>
        Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys());

    [Test]
    public void ForeignKeys_MatchTheDdl()
    {
        var foreignKeys = ForeignKeys()
            .Select(fk => $"{fk.DeclaringEntityType.ClrType.Name}({string.Join(", ", fk.Properties.Select(p => p.Name))}) -> {fk.PrincipalEntityType.ClrType.Name}");

        Assert.That(foreignKeys, Is.EquivalentTo(new[]
        {
            "CalendarEntry(CountryId) -> CountryEntry",
            "CalendarEntry(SurfaceId) -> TournamentSurfaceEntry",
            "CalendarEntry(PlayingAbilityFromId) -> PlayingAbilityEntry",
            "CalendarEntry(PlayingAbilityToId) -> PlayingAbilityEntry",
            "InfoServiceEntry(CountryId) -> CountryEntry",
        }));
    }

    [Test]
    public void ForeignKeys_DoNotCascadeDelete()
    {
        var deleteBehaviors = ForeignKeys().Select(fk => fk.DeleteBehavior).Distinct();

        Assert.That(deleteBehaviors, Is.EquivalentTo(new[] { DeleteBehavior.Restrict }));
    }
}
