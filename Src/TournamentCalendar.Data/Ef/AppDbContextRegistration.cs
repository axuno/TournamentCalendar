using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace TournamentCalendar.Data.Ef;

public static class AppDbContextRegistration
{
    /// <summary>
    /// Registers <see cref="AppDbContext"/> for SQL Server. The context is scoped, like the other repositories.
    /// </summary>
    public static IServiceCollection AddAppDbContext(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
        return services;
    }
}
