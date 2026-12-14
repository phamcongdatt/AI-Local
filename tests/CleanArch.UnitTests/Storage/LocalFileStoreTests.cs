using System.Security.Cryptography;
using System.Text;
using CleanArch.Infrastructure.Options;
using CleanArch.Infrastructure.Storage;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace CleanArch.UnitTests.Storage;

public sealed class LocalFileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kv-test-" + Guid.NewGuid().ToString("N"));
    private readonly LocalFileStore _store;

    public LocalFileStoreTests() =>
        _store = new LocalFileStore(MsOptions.Create(new StorageOptions { RootPath = _root }));

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    private static MemoryStream Bytes(string s) => new(Encoding.UTF8.GetBytes(s));

    [Fact]
    public async Task Save_StoresByHashInTwoLevelFolders()
    {
        var content = "xin chào";
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

        var stored = await _store.SaveAsync(Bytes(content));

        Assert.Equal(expected, stored.Hash);
        Assert.Equal($"{expected[..2]}/{expected.Substring(2, 2)}/{expected}", stored.Path);
        Assert.False(stored.AlreadyExisted);
        Assert.True(File.Exists(Path.Combine(_root, expected[..2], expected.Substring(2, 2), expected)));
    }

    [Fact]
    public async Task Save_SameContentTwice_ReportsAlreadyExisted_AndLeavesNoTempFiles()
    {
        await _store.SaveAsync(Bytes("abc"));
        var second = await _store.SaveAsync(Bytes("abc"));

        Assert.True(second.AlreadyExisted);
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, ".tmp")));
    }

    [Fact]
    public async Task OpenRead_ReturnsSavedContent()
    {
        var stored = await _store.SaveAsync(Bytes("nội dung"));
        await using var s = await _store.OpenReadAsync(stored.Path);
        using var reader = new StreamReader(s, Encoding.UTF8);
        Assert.Equal("nội dung", await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData("../../secret.txt")]
    [InlineData("..\\x")]
    [InlineData("/etc/passwd")]
    [InlineData("ab/cd/not-a-hash")]
    public async Task OpenRead_RejectsPathsOutsideStoreFormat(string path) =>
        await Assert.ThrowsAsync<ArgumentException>(() => _store.OpenReadAsync(path));

    [Fact]
    public async Task OpenRead_MissingFile_ThrowsFileNotFound()
    {
        var path = new string('a', 2) + "/" + new string('b', 2) + "/" + new string('c', 64);
        await Assert.ThrowsAsync<FileNotFoundException>(() => _store.OpenReadAsync(path));
    }
}
