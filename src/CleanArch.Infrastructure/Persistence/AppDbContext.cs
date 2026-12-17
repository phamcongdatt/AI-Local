using CleanArch.Application.Interfaces;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.Infrastructure.Persistence;

/// <param name="tenant">
/// Tenant của yêu cầu. Mọi thực thể <see cref="ITenantScoped"/> được lọc theo đây ở tầng DB và tự gán tenant khi thêm mới.
/// null chỉ dùng trong test: không giới hạn tenant.
/// </param>
public class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext? tenant = null) : DbContext(options)
{
    // Các thuộc tính này được query filter tham chiếu; EF đọc lại giá trị theo từng context/truy vấn.
    private bool IsSystemScope => tenant?.IsSystem ?? true;
    private long CurrentTenantId => tenant?.TenantId ?? 0;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantEmbedOrigin> TenantEmbedOrigins => Set<TenantEmbedOrigin>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Connector> Connectors => Set<Connector>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();
    public DbSet<IngestJob> IngestJobs => Set<IngestJob>();
    public DbSet<DocumentAcl> DocumentAcls => Set<DocumentAcl>();
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<FolderAcl> FolderAcls => Set<FolderAcl>();
    public DbSet<UserPrincipal> UserPrincipals => Set<UserPrincipal>();
    public DbSet<PrincipalEdge> PrincipalEdges => Set<PrincipalEdge>();
    public DbSet<PrincipalNode> PrincipalNodes => Set<PrincipalNode>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ConnectorRun> ConnectorRuns => Set<ConnectorRun>();
    public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Tenant>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasIndex(x => x.Code).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted);
            e.HasData(new Tenant
            {
                Id = Tenant.DefaultId,
                Code = "default",
                Name = "Mặc định",
                CreatedAt = new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc)
            });
        });

        b.Entity<TenantEmbedOrigin>(e =>
        {
            e.Property(x => x.Origin).HasMaxLength(300);
            e.HasIndex(x => new { x.TenantId, x.Origin }).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<Product>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<Connector>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasIndex(x => x.TenantId);
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
            // Connector mặc định cho tài liệu nạp thủ công/REST khi chưa cấu hình nguồn riêng.
            e.HasData(new Connector
            {
                Id = Connector.ManualId,
                TenantId = Tenant.DefaultId,
                Name = "Manual",
                Type = ConnectorType.Manual,
                IsEnabled = true,
                CreatedAt = new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc)
            });
        });

        b.Entity<Document>(e =>
        {
            e.Property(x => x.ExternalId).HasMaxLength(256);
            e.Property(x => x.Title).HasMaxLength(500);
            e.Property(x => x.ContentHash).HasColumnType("char(64)");
            e.Property(x => x.FilePath).HasMaxLength(1000);
            e.Property(x => x.MimeType).HasMaxLength(100);
            e.Property(x => x.TrashRequestedBy).HasMaxLength(256);
            e.Property(x => x.TrashedBy).HasMaxLength(256);
            e.Property(x => x.TrashReason).HasMaxLength(500);
            e.HasOne(x => x.Connector).WithMany().HasForeignKey(x => x.ConnectorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Folder).WithMany().HasForeignKey(x => x.FolderId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.FolderId);
            // Chỉ phiên bản đang hiệu lực phải duy nhất theo ExternalId; các bản cũ cùng ExternalId được giữ lại.
            e.HasIndex(x => new { x.ConnectorId, x.ExternalId }).IsUnique()
                .HasFilter("[ExternalId] IS NOT NULL AND [IsCurrent] = 1");
            e.HasOne<Document>().WithMany().HasForeignKey(x => x.PreviousVersionId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.ContentHash);
            e.HasIndex(x => x.TenantId);
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
        });

        b.Entity<DocumentChunk>(e =>
        {
            e.Property(x => x.Text).HasColumnType("nvarchar(max)");
            e.Property(x => x.Embedding).HasColumnType("varbinary(max)");
            e.HasOne(x => x.Document).WithMany(d => d.Chunks).HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.DocumentId, x.Ordinal }).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<DocumentAcl>(e =>
        {
            e.Property(x => x.Principal).HasMaxLength(256);
            e.HasOne(x => x.Document).WithMany(d => d.Acls).HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.DocumentId, x.Principal }).IsUnique();
            e.HasIndex(x => x.Principal);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<Folder>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.TenantId, x.ParentId, x.Name }).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
        });

        b.Entity<FolderAcl>(e =>
        {
            e.Property(x => x.Principal).HasMaxLength(256);
            e.HasOne(x => x.Folder).WithMany(f => f.Acls).HasForeignKey(x => x.FolderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.FolderId, x.Principal }).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
        });

        b.Entity<UserPrincipal>(e =>
        {
            e.Property(x => x.UserKey).HasMaxLength(256);
            e.Property(x => x.PrincipalCode).HasMaxLength(256);
            e.HasIndex(x => new { x.TenantId, x.UserKey, x.PrincipalCode }).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
        });

        b.Entity<PrincipalEdge>(e =>
        {
            e.Property(x => x.ChildPrincipal).HasMaxLength(256);
            e.Property(x => x.ParentPrincipal).HasMaxLength(256);
            e.HasIndex(x => new { x.TenantId, x.ChildPrincipal, x.ParentPrincipal }).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
        });

        b.Entity<PrincipalNode>(e =>
        {
            e.Property(x => x.Principal).HasMaxLength(256);
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.HasIndex(x => new { x.TenantId, x.Principal }).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.UserKey).HasMaxLength(256);
            e.Property(x => x.Action).HasMaxLength(50);
            e.Property(x => x.Query).HasMaxLength(1000);
            e.Property(x => x.ChunkIds).HasMaxLength(4000);
            e.Property(x => x.DocumentIds).HasMaxLength(2000);
            e.HasIndex(x => x.At);
            e.HasIndex(x => x.UserKey);
            e.HasIndex(x => x.TenantId);
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
        });

        b.Entity<ConnectorRun>(e =>
        {
            e.Property(x => x.Error).HasMaxLength(2000);
            e.HasOne(x => x.Connector).WithMany().HasForeignKey(x => x.ConnectorId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ConnectorId, x.StartedAt });
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<ChatSession>(e =>
        {
            e.Property(x => x.UserKey).HasMaxLength(256);
            e.Property(x => x.Title).HasMaxLength(200);
            e.HasIndex(x => new { x.TenantId, x.UserKey, x.LastActivityAt });
            e.HasQueryFilter(x => !x.IsDeleted && (IsSystemScope || x.TenantId == CurrentTenantId));
        });

        b.Entity<ChatMessage>(e =>
        {
            e.Property(x => x.Content).HasColumnType("nvarchar(max)");
            e.Property(x => x.SourcesJson).HasColumnType("nvarchar(max)");
            e.HasOne(x => x.Session).WithMany(s => s.Messages).HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.SessionId);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<IngestJob>(e =>
        {
            e.Property(x => x.Error).HasMaxLength(2000);
            e.HasOne(x => x.Document).WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.State, x.CreatedAt });
            e.HasQueryFilter(x => !x.IsDeleted);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Thực thể mới chưa có tenant thì thuộc tenant của yêu cầu. Ở chế độ hệ thống (không có tenant cụ thể) mới dùng tenant
    /// mặc định; chỗ nào biết tenant đúng (ví dụ tài liệu của connector) thì tự gán trước nên không bị ghi đè.
    /// </summary>
    private void StampTenant()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantScoped>().Where(e => e.State == EntityState.Added && e.Entity.TenantId == 0))
        {
            // Không xác định được tenant thì từ chối ghi, không đoán (tránh dữ liệu lọt vào tenant sai).
            if (!IsSystemScope && CurrentTenantId == 0)
                throw new InvalidOperationException("Không xác định được tenant của yêu cầu nên không thể ghi dữ liệu.");
            entry.Entity.TenantId = IsSystemScope ? Tenant.DefaultId : CurrentTenantId;
        }
    }
}
