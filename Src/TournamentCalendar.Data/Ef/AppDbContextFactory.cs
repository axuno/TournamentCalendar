using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using System;

namespace TournamentCalendar.Data.Ef;

/// <summary>
/// Creates <see cref="AppDbContext"/> for the EF Core tools (dotnet ef migrations and database commands).
/// The runtime app registers the context through <see cref="AppDbContextRegistration"/> instead.
/// </summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    // Overrides the LocalDB default, e.g. to run migrations against another server.
    private const string ConnectionStringVariable = "TOURNAMENTCALENDAR_CONNECTION";

    private const string DefaultConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=TournamentCalendar;Trusted_Connection=True;TrustServerCertificate=True";

    public AppDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable) ?? DefaultConnectionString;
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        return new AppDbContext(options);
    }
}
