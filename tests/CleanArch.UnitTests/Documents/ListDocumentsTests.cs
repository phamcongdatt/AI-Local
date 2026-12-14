using CleanArch.Application.UseCases.Documents.Queries;
using CleanArch.Domain.Entities;

namespace CleanArch.UnitTests.Documents;

public class ListDocumentsTests
{
    [Fact]
    public async Task List_ReturnsOnlyCurrentVersions_NewestFirst_AndPaginates()
    {
        using var h = new IngestHarness();
        await h.UploadText("một", "a.txt");
        await h.Upload().Handle(new CleanArch.Application.UseCases.Documents.Commands.UploadDocumentCommand(
            "a.txt", new MemoryStream("một bản mới"u8.ToArray()), ExternalId: "x"), default);
        await h.Upload().Handle(new CleanArch.Application.UseCases.Documents.Commands.UploadDocumentCommand(
            "a.txt", new MemoryStream("hai bản mới hơn nữa"u8.ToArray()), ExternalId: "x"), default); // v2 của "x", v1 hết hiệu lực
        await h.UploadText("ba khác", "c.txt");
        var handler = new ListDocumentsQueryHandler(h.Documents);

        var all = (await handler.Handle(new ListDocumentsQuery(), default)).Value!;
        var page2 = (await handler.Handle(new ListDocumentsQuery(Page: 2, PageSize: 2), default)).Value!;

        Assert.Equal(3, all.Total); // v1 của "x" không tính
        Assert.Equal(all.Items.OrderByDescending(d => d.Id).Select(d => d.Id), all.Items.Select(d => d.Id));
        Assert.Single(page2.Items);
        Assert.Equal(3, page2.Total);
    }

    [Fact]
    public async Task List_FiltersByStatusAndTitle()
    {
        using var h = new IngestHarness();
        await h.UploadText("alpha", "bao-cao.txt");
        await h.UploadText("beta", "hop-dong.txt");
        var handler = new ListDocumentsQueryHandler(h.Documents);

        var byTitle = (await handler.Handle(new ListDocumentsQuery(Title: "hop"), default)).Value!;
        var done = (await handler.Handle(new ListDocumentsQuery(Status: DocumentStatus.Done), default)).Value!;

        Assert.Equal("hop-dong", Assert.Single(byTitle.Items).Title);
        Assert.Empty(done.Items);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 201)]
    public void Validator_RejectsBadPaging(int page, int size) =>
        Assert.False(new ListDocumentsQueryValidator().Validate(new ListDocumentsQuery(Page: page, PageSize: size)).IsValid);
}
