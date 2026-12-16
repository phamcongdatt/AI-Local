using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CleanArch.Application.Interfaces;
using CleanArch.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace CleanArch.Infrastructure.Storage;

/// <summary>Lưu file trên đĩa theo hash: {root}/ab/cd/{sha256}.</summary>
public partial class LocalFileStore : IFileStore
{
    private const string TempFolder = ".tmp";

    private readonly string _root;

    public LocalFileStore(IOptions<StorageOptions> options)
    {
        _root = Path.GetFullPath(options.Value.RootPath);
        Directory.CreateDirectory(_root);
    }

    public async Task<StoredFile> SaveAsync(Stream content, CancellationToken ct = default)
    {
        var tempDir = Path.Combine(_root, TempFolder);
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, Guid.NewGuid().ToString("N"));

        try
        {
            string hash;
            long size;
            // Ghi ra file tạm và băm cùng lúc để không giữ cả file trong bộ nhớ.
            await using (var temp = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             bufferSize: 81920, useAsync: true))
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int read;
                size = 0;
                while ((read = await content.ReadAsync(buffer, ct)) > 0)
                {
                    sha.AppendData(buffer, 0, read);
                    await temp.WriteAsync(buffer.AsMemory(0, read), ct);
                    size += read;
                }
                hash = Convert.ToHexStringLower(sha.GetHashAndReset());
            }

            var relative = $"{hash[..2]}/{hash.Substring(2, 2)}/{hash}";
            var finalPath = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));

            if (File.Exists(finalPath))
                return new StoredFile(hash, relative, size, AlreadyExisted: true);

            Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
            try
            {
                File.Move(tempPath, finalPath);
            }
            catch (IOException) when (File.Exists(finalPath))
            {
                // Request khác vừa ghi cùng nội dung: coi như đã tồn tại.
                return new StoredFile(hash, relative, size, AlreadyExisted: true);
            }
            return new StoredFile(hash, relative, size, AlreadyExisted: false);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken ct = default)
    {
        // Chỉ chấp nhận đúng định dạng do SaveAsync sinh ra, chặn path traversal.
        if (!ValidPath().IsMatch(path))
            throw new ArgumentException("Đường dẫn file không hợp lệ.", nameof(path));

        var full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full))
            throw new FileNotFoundException("Không tìm thấy file trong kho.", path);

        Stream stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string path, CancellationToken ct = default)
    {
        if (!ValidPath().IsMatch(path))
            throw new ArgumentException("Đường dẫn file không hợp lệ.", nameof(path));

        var full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(full)) File.Delete(full);
        return Task.CompletedTask;
    }

    [GeneratedRegex("^[0-9a-f]{2}/[0-9a-f]{2}/[0-9a-f]{64}$")]
    private static partial Regex ValidPath();
}
