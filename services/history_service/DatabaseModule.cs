using Microsoft.EntityFrameworkCore;

namespace HistoryService.Database;

public static class DatabaseModule
{
    public static IServiceCollection AddHistoryDatabase(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException(
                "Connection string 'Postgres' is not configured.");

        services.AddDbContext<HistoryDbContext>(options =>
            options.UseNpgsql(connectionString));

        return services;
    }

    public static async Task InitializeHistoryDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HistoryDbContext>();

        await db.Database.EnsureCreatedAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE \"AskedEvents\" ADD COLUMN IF NOT EXISTS \"Attended\" boolean NULL;",
            cancellationToken);
    }
}