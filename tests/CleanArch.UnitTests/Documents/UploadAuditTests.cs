using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Documents.DTOs;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.UnitTests.Documents;

public sealed class UploadAuditTests : IDisposable
{
    private readonly IngestHarness _h = new();

    public void Dispose() => _h.Dispose();

    private AuditRecorder Recorder()
    {
        var ctx = _h.NewContext();
        return new AuditRecorder(new EfRepository<AuditLog>(ctx), new UnitOfWork(ctx), _h.Clock);
    }

    private Task<List<AuditLog>> Logs() =>
        _h.NewContext().Set<AuditLog>().IgnoreQueryFilters().Where(l => l.Action == AuditActions.DocumentUpload).ToListAsync();

    [Fact]
    public async Task RecordUpload_NewDocument_WritesLogWithFileNameVersionAndDocumentId()
    {
        await Recorder().RecordUploadAsync("an", "hd.pdf", null,
            new UploadDocumentResultDto(7, DocumentStatus.Pending, AlreadyExisted: false, Version: 1), default);

        var log = Assert.Single(await Logs());
        Assert.Equal("an", log.UserKey);
        Assert.Equal("hd.pdf (v1)", log.Query);
        Assert.Equal("7", log.DocumentIds);
    }

    [Fact]
    public async Task RecordUpload_NewVersionWithExternalId_ShowsVersionAndExternalId()
    {
        await Recorder().RecordUploadAsync("connector:5", "hd.pdf", "HD-1",
            new UploadDocumentResultDto(8, DocumentStatus.Pending, AlreadyExisted: false, Version: 2), default);

        var log = Assert.Single(await Logs());
        Assert.Equal("connector:5", log.UserKey);
        Assert.Equal("hd.pdf (v2) externalId=HD-1", log.Query);
    }

    [Fact]
    public async Task RecordUpload_AlreadyExisted_WritesNothing()
    {
        await Recorder().RecordUploadAsync("an", "hd.pdf", null,
            new UploadDocumentResultDto(7, DocumentStatus.Done, AlreadyExisted: true, Version: 1), default);

        Assert.Empty(await Logs());
    }
}
