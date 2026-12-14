using CleanArch.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Connector> Connectors => Set<Connector>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();
    public DbSet<IngestJob> IngestJobs => Set<IngestJob>();
    public DbSet<DocumentAcl> DocumentAcls => Set<DocumentAcl>();
    public DbSet<UserPrincipal> UserPrincipals => Set<UserPrincipal>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ConnectorRun> ConnectorRuns => Set<ConnectorRun>();
    public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Product>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<Connector>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasQueryFilter(x => !x.IsDeleted);
            // Connector mặc định cho tài liệu nạp thủ công/REST khi chưa cấu hình nguồn riêng.
            e.HasData(new Connector
            {
                Id = Connector.ManualId,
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
            e.HasOne(x => x.Connector).WithMany().HasForeignKey(x => x.ConnectorId).OnDelete(DeleteBehavior.Restrict);
            // Chỉ phiên bản đang hiệu lực phải duy nhất theo ExternalId; các bản cũ cùng ExternalId được giữ lại.
            e.HasIndex(x => new { x.ConnectorId, x.ExternalId }).IsUnique()
                .HasFilter("[ExternalId] IS NOT NULL AND [IsCurrent] = 1");
            e.HasOne<Document>().WithMany().HasForeignKey(x => x.PreviousVersionId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.ContentHash);
            e.HasQueryFilter(x => !x.IsDeleted);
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

        b.Entity<UserPrincipal>(e =>
        {
            e.Property(x => x.UserKey).HasMaxLength(256);
            e.Property(x => x.PrincipalCode).HasMaxLength(256);
            e.HasIndex(x => new { x.UserKey, x.PrincipalCode }).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted);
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
            e.HasQueryFilter(x => !x.IsDeleted);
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
            e.HasIndex(x => new { x.UserKey, x.LastActivityAt });
            e.HasQueryFilter(x => !x.IsDeleted);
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
}
