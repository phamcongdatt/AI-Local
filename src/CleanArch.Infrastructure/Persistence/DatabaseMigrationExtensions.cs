using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CleanArch.Infrastructure.Persistence;

public static class DatabaseMigrationExtensions
{
    /// <summary>Tự áp dụng các migration chưa chạy khi khởi động. Không làm gì nếu không có migration mới.</summary>
    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DatabaseMigration");

        // Bọc trong execution strategy, nếu không sẽ lỗi khi bật EnableRetryOnFailure.
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            if (pending.Count == 0)
            {
                logger.LogInformation("Database đã ở phiên bản mới nhất.");
                return;
            }

            logger.LogInformation("Áp dụng {Count} migration: {Names}", pending.Count, string.Join(", ", pending));
            await db.Database.MigrateAsync(ct);
        });
    }
}
