using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.UnitTests.Support;

/// <summary>AppDbContext cho SQLite: bỏ các kiểu cột riêng của SQL Server (nvarchar(max), varbinary(max), char(64)).</summary>
public sealed class SqliteAppDbContext(DbContextOptions<AppDbContext> options, ITenantContext? tenant = null) : AppDbContext(options, tenant)
{
    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        foreach (var property in b.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
        {
            var type = property.FindAnnotation("Relational:ColumnType")?.Value as string;
            if (type is null) continue;
            if (type.Contains("max", StringComparison.OrdinalIgnoreCase) || type.StartsWith("char(", StringComparison.OrdinalIgnoreCase))
                property.SetColumnType(null);
        }
    }
}

/// <summary>DB SQLite trong bộ nhớ dùng AppDbContext thật, để test cả EfRepository và UnitOfWork.</summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDb()
    {
        _connection.Open();
        Context = New();
        Context.Database.EnsureCreated();
    }

    public AppDbContext Context { get; }

    /// <summary>Context mới trên cùng DB, dùng để đọc lại dữ liệu không bị ảnh hưởng bởi tracker.</summary>
    public AppDbContext New(ITenantContext? tenant = null) =>
        new SqliteAppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options, tenant);

    public void Dispose()
    {
        Context.Dispose();
        _connection.Dispose();
    }
}

/// <summary>Tenant giả cho test: đặt thẳng tenant hiện hành, không cần HTTP.</summary>
public sealed class FakeTenantContext(long tenantId = 0, bool isSystem = false) : ITenantContext
{
    public long TenantId { get; private set; } = tenantId;
    public bool IsSystem { get; private set; } = isSystem;

    public IDisposable Enter(long id)
    {
        var (t, s) = (TenantId, IsSystem);
        (TenantId, IsSystem) = (id, false);
        return new Restore(() => (TenantId, IsSystem) = (t, s));
    }

    public IDisposable EnterSystem()
    {
        var (t, s) = (TenantId, IsSystem);
        IsSystem = true;
        return new Restore(() => (TenantId, IsSystem) = (t, s));
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
