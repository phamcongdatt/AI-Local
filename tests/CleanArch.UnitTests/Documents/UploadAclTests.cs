using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.UnitTests.Documents;

public class UploadAclTests
{
    private static Task<CleanArch.Application.Common.Result<CleanArch.Application.UseCases.Documents.DTOs.UploadDocumentResultDto>>
        Upload(IngestHarness h, string content, params string[]? acl) =>
        h.Upload().Handle(new UploadDocumentCommand("a.txt", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content)), Acl: acl), default);

    private static Task<List<string>> Principals(IngestHarness h, long documentId) =>
        h.Acls.ListAsync(a => a.DocumentId == documentId, a => a.Principal, a => a.Principal, 0, 100);

    [Fact]
    public async Task Upload_StoresNormalizedDistinctAcl()
    {
        using var h = new IngestHarness();

        var r = await Upload(h, "x", "GROUP:Ke-Toan", " group:ke-toan", "user:nam");

        Assert.Equal(["group:ke-toan", "user:nam"], await Principals(h, r.Value!.DocumentId));
    }

    [Fact]
    public async Task Upload_WithoutAcl_StoresNone_SoDocumentIsDenyByDefault()
    {
        using var h = new IngestHarness();

        var r = await h.UploadText("x");

        Assert.Empty(await Principals(h, r.Value!.DocumentId));
    }

    [Fact]
    public async Task ReUploadSameContent_WithNewAcl_ReplacesManualAcl()
    {
        using var h = new IngestHarness();
        var first = await Upload(h, "x", "group:a");

        var again = await Upload(h, "x", "group:b");

        Assert.True(again.Value!.AlreadyExisted);
        Assert.Equal(["group:b"], await Principals(h, first.Value!.DocumentId));
    }

    [Fact]
    public async Task ReUploadSameContent_WithoutAcl_KeepsExistingAcl()
    {
        using var h = new IngestHarness();
        var first = await Upload(h, "x", "group:a");

        await Upload(h, "x", acl: null);

        Assert.Equal(["group:a"], await Principals(h, first.Value!.DocumentId));
    }

    [Theory]
    [InlineData("ke-toan")]
    [InlineData("team ke-toan:x")]
    [InlineData("group:")]
    [InlineData("group:có khoảng trắng")]
    public async Task Upload_InvalidPrincipal_FailsValidation(string principal)
    {
        var validator = new UploadDocumentCommandValidator();
        var cmd = new UploadDocumentCommand("a.txt", new MemoryStream([1]), Acl: [principal]);

        Assert.False((await validator.ValidateAsync(cmd)).IsValid);
    }
}
