using System.Runtime.CompilerServices;
using System.Text.Json;
using NUnit.Framework;

namespace TournamentCalendar.Tests;

/// <summary>
/// Compares a value with the JSON fixture <c>Golden\&lt;name&gt;.json</c> next to the calling test file.
/// Set the environment variable UPDATE_GOLDEN=1 to write the fixture instead of comparing.
/// Line endings are normalized, so the comparison does not depend on the checkout's line-ending setting.
/// </summary>
internal static class GoldenFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static void AssertMatches(object actual, string name, [CallerFilePath] string testFilePath = "")
    {
        var path = Path.Combine(Path.GetDirectoryName(testFilePath)!, "Golden", name + ".json");
        var json = JsonSerializer.Serialize(actual, Options).Replace("\r\n", "\n") + "\n";

        if (Environment.GetEnvironmentVariable("UPDATE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json.Replace("\n", Environment.NewLine));
            return;
        }

        Assert.That(File.Exists(path), Is.True, $"Golden fixture missing: {path}. Run with UPDATE_GOLDEN=1 to create it.");
        var expected = File.ReadAllText(path).Replace("\r\n", "\n");
        Assert.That(json, Is.EqualTo(expected), $"Golden fixture differs: {path}");
    }
}
