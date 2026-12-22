using Microsoft.Data.SqlClient;

namespace TournamentCalendar.Tests;

/// <summary>
/// Deletes committed test rows by their marker prefix on a new connection, so it also runs after a failed test.
/// Real GUIDs, e-mail addresses and postal codes do not start with a marker prefix.
/// </summary>
internal static class TestRowPurge
{
    /// <summary>Prefix of the rows written by the characterization, workflow and golden tests.</summary>
    public const string CtPrefix = "ct-";

    /// <summary>LocalDB catalog that the application uses in development.</summary>
    public const string LocalDbConnectionString = "Server=(LocalDB)\\MSSQLLocalDB;Initial Catalog=TournamentCalendar;Integrated Security=SSPI";

    public static async Task DeleteRowsWithPrefixAsync(string prefix)
    {
        await using var connection = new SqlConnection(LocalDbConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM dbo.Calendar WHERE [Guid] LIKE @pattern OR PostalCode LIKE @pattern OR PostedByEmail LIKE @pattern;
            DELETE FROM dbo.InfoService WHERE [Guid] LIKE @pattern OR Email LIKE @pattern;
            """;
        command.Parameters.AddWithValue("@pattern", prefix + "%");
        await command.ExecuteNonQueryAsync();
    }
}
