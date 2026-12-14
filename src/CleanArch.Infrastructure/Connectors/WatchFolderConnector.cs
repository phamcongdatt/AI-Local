using System.Text.Json;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace CleanArch.Infrastructure.Connectors;

/// <summary>
/// ConfigJson của connector watch folder. <c>FolderAcl</c> ánh xạ tên thư mục con cấp 1 sang principal;
/// <c>DefaultAcl</c> áp cho mọi file. Cả hai rỗng thì không ai xem được (deny by default).
/// </summary>
public class WatchFolderConfig
{
    public string Path { get; set; } = "";
    public bool Recursive { get; set; } = true;

    /// <summary>File phải không đổi (theo giờ ghi cuối) ít nhất chừng này giây mới được nạp.</summary>
    public int StableSeconds { get; set; } = 5;

    public List<string> DefaultAcl { get; set; } = [];
    public Dictionary<string, List<string>> FolderAcl { get; set; } = [];
}

/// <summary>Theo dõi một thư mục bằng quét định kỳ (FR-CON-002). ExternalId là đường dẫn tương đối dùng dấu '/'.</summary>
public class WatchFolderConnector(TimeProvider clock, ILogger<WatchFolderConnector> logger) : IConnector
{
    private const int MaxExternalIdLength = 256;
    private const int MaxStableSeconds = 3600;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public ConnectorType Type => ConnectorType.WatchFolder;

    public Task<Result<string>> TestAsync(ConnectorContext context, CancellationToken ct = default)
    {
        var config = ParseConfig(context);
        return Task.FromResult(config.IsSuccess
            ? Result<string>.Success($"Thư mục hợp lệ: {config.Value!.Path}")
            : Result<string>.Failure(config.Error!));
    }

    public Task<Result<IReadOnlyList<ConnectorChange>>> ListChangesAsync(ConnectorContext context, CancellationToken ct = default)
    {
        var parsed = ParseConfig(context);
        if (!parsed.IsSuccess)
            return Task.FromResult(Result<IReadOnlyList<ConnectorChange>>.Failure(parsed.Error!));

        var config = parsed.Value!;
        var root = System.IO.Path.GetFullPath(config.Path);
        var enumeration = new EnumerationOptions { RecurseSubdirectories = config.Recursive, IgnoreInaccessible = true };
        var stableBefore = clock.GetUtcNow().UtcDateTime.AddSeconds(-config.StableSeconds);

        var changes = new List<ConnectorChange>();
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", enumeration))
        {
            ct.ThrowIfCancellationRequested();
            if (!IsCandidate(file) || file.LastWriteTimeUtc > stableBefore || IsLocked(file)) continue;

            var externalId = System.IO.Path.GetRelativePath(root, file.FullName).Replace('\\', '/');
            if (externalId.Length > MaxExternalIdLength)
            {
                logger.LogWarning("Bỏ qua {Path}: đường dẫn tương đối dài quá {Max} ký tự", file.FullName, MaxExternalIdLength);
                continue;
            }
            changes.Add(new ConnectorChange(externalId, file.Name, file.Length, file.LastWriteTimeUtc));
        }
        return Task.FromResult(Result<IReadOnlyList<ConnectorChange>>.Success(changes));
    }

    public Task<Stream> FetchAsync(ConnectorContext context, ConnectorChange change, CancellationToken ct = default)
    {
        var config = ParseConfig(context);
        if (!config.IsSuccess) throw new InvalidOperationException(config.Error);

        var root = System.IO.Path.GetFullPath(config.Value!.Path);
        var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(root, change.ExternalId.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        // ExternalId do connector tự sinh, vẫn chặn thoát khỏi thư mục gốc phòng dữ liệu bị sửa.
        if (!full.StartsWith(root.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Đường dẫn nằm ngoài thư mục theo dõi.");

        Stream stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult(stream);
    }

    public IReadOnlyList<string> MapAcl(ConnectorContext context, ConnectorChange change)
    {
        var parsed = ParseConfig(context);
        if (!parsed.IsSuccess) return [];

        var config = parsed.Value!;
        var principals = new List<string>(config.DefaultAcl);

        var slash = change.ExternalId.IndexOf('/');
        if (slash > 0)
        {
            var folder = change.ExternalId[..slash];
            var rule = config.FolderAcl.FirstOrDefault(p => string.Equals(p.Key, folder, StringComparison.OrdinalIgnoreCase));
            if (rule.Value is not null) principals.AddRange(rule.Value);
        }
        return PrincipalNormalizer.NormalizeAll(principals);
    }

    private static Result<WatchFolderConfig> ParseConfig(ConnectorContext context)
    {
        if (string.IsNullOrWhiteSpace(context.ConfigJson))
            return Result<WatchFolderConfig>.Failure("Connector chưa có cấu hình.");

        WatchFolderConfig? config;
        try { config = JsonSerializer.Deserialize<WatchFolderConfig>(context.ConfigJson, JsonOptions); }
        catch (JsonException) { return Result<WatchFolderConfig>.Failure("ConfigJson không phải JSON hợp lệ."); }

        if (config is null || string.IsNullOrWhiteSpace(config.Path))
            return Result<WatchFolderConfig>.Failure("Cấu hình thiếu đường dẫn thư mục (Path).");
        if (config.StableSeconds is < 0 or > MaxStableSeconds)
            return Result<WatchFolderConfig>.Failure($"StableSeconds phải trong khoảng 0..{MaxStableSeconds}.");
        if (!Directory.Exists(config.Path))
            return Result<WatchFolderConfig>.Failure($"Không tìm thấy thư mục: {config.Path}");

        return Result<WatchFolderConfig>.Success(config);
    }

    /// <summary>Bỏ file ẩn, file tạm của Office (<c>~$</c>) và loại file hệ thống không hỗ trợ.</summary>
    private static bool IsCandidate(FileInfo file) =>
        !file.Name.StartsWith('.') && !file.Name.StartsWith("~$") && FileTypes.GetMimeType(file.Name) is not null;

    /// <summary>Tiến trình khác còn đang giữ file để ghi thì mở độc quyền sẽ lỗi → coi như chưa xong.</summary>
    private static bool IsLocked(FileInfo file)
    {
        try
        {
            using var _ = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.None);
            return false;
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return true; }
    }
}
