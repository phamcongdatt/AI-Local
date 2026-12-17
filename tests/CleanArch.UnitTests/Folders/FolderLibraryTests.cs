using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Documents.Commands;
using CleanArch.Application.UseCases.Folders;
using CleanArch.Domain.Entities;
using CleanArch.UnitTests.Documents;
using Microsoft.EntityFrameworkCore;

namespace CleanArch.UnitTests.Folders;

/// <summary>Kho → thư mục → tài liệu: đường dẫn lồng nhau, quyền kế thừa, di chuyển, chia sẻ, kho dùng chung và cây hiển thị.</summary>
public sealed class FolderLibraryTests : IDisposable
{
    private const long Tenant = 1;
    private readonly IngestHarness _h = new();

    public void Dispose() => _h.Dispose();

    private int _seq;

    /// <summary>Mỗi lần tải lên là một tài liệu riêng (externalId riêng) trừ khi test chỉ định để tạo phiên bản mới.</summary>
    private async Task<long> Upload(string content, string? path = null, string? externalId = null, params string[]? acl)
    {
        externalId ??= $"doc-{++_seq}";
        var r = await _h.Upload().Handle(new UploadDocumentCommand("a.txt", new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content)),
            ExternalId: externalId, Acl: acl, Path: path), default);
        Assert.True(r.IsSuccess, r.Error);
        return r.Value!.DocumentId;
    }

    private Task<List<(string Principal, AclSource Source)>> AclOf(long documentId) =>
        _h.Acls.ListAsync(a => a.DocumentId == documentId, a => new ValueTuple<string, AclSource>(a.Principal, a.Source), a => a.Principal, 0, 100);

    private async Task<long> FolderId(string name, long? parent = null) =>
        (await _h.FolderRepo.ListAsync(f => f.Name == name && f.ParentId == parent, f => f.Id, f => f.Id, 0, 5)).Single();

    private SetFolderAclCommandHandler SetAcl() => new(_h.FolderRepo, _h.Connectors, _h.Folders());

    private Task<Result<long>> SetFolderAcl(long folderId, params string[] principals) =>
        SetAcl().Handle(new SetFolderAclCommand(principals, FolderId: folderId), default);

    private ShareDocumentCommandHandler Sharing() => new(_h.Documents, _h.Acls, _h.Uow);

    [Fact]
    public async Task Upload_WithPath_CreatesNestedFolders_AndReusesThem()
    {
        var a = await Upload("một", "Kinh doanh/Hợp đồng/2026");
        var b = await Upload("hai", "kinh doanh/hợp đồng/2026/");

        Assert.Equal(3, await _h.FolderRepo.CountAsync());
        var kho = await FolderId("Kinh doanh");
        var hd = await FolderId("Hợp đồng", kho);
        var year = await FolderId("2026", hd);
        Assert.Equal(year, (await _h.ReloadDocument(a)).FolderId);
        Assert.Equal(year, (await _h.ReloadDocument(b)).FolderId);
        Assert.Null((await _h.FolderRepo.GetByIdAsync(kho))!.ParentId);
    }

    [Theory]
    [InlineData("Kho/../x")]
    [InlineData("a/b/c/d/e/f/g/h/i/j/k")]
    public async Task Upload_WithBadPath_IsRejected_AndStoresNothing(string path)
    {
        var r = await _h.Upload().Handle(new UploadDocumentCommand("a.txt", new MemoryStream([1]), Path: path), default);

        Assert.False(r.IsSuccess);
        Assert.Equal(0, await _h.CountDocuments());
        Assert.False(new UploadDocumentCommandValidator().Validate(new UploadDocumentCommand("a.txt", new MemoryStream([1]), Path: path)).IsValid);
    }

    [Fact]
    public async Task Upload_WithoutPath_LeavesDocumentUnfiled()
    {
        var id = await Upload("x");

        Assert.Null((await _h.ReloadDocument(id)).FolderId);
        Assert.Equal(0, await _h.FolderRepo.CountAsync());
    }

    [Fact]
    public async Task FolderAcl_Inherits_ToDocumentsInSubfolders_ButNotElsewhere()
    {
        var inside = await Upload("trong", "Kinh doanh/Hợp đồng/2026");
        var outside = await Upload("ngoài", "Nhân sự");
        var unfiled = await Upload("chưa phân loại");

        await SetFolderAcl(await FolderId("Kinh doanh"), "dept:kinh-doanh", "user:an");

        Assert.Equal([("dept:kinh-doanh", AclSource.Folder), ("user:an", AclSource.Folder)], await AclOf(inside));
        Assert.Empty(await AclOf(outside));
        Assert.Empty(await AclOf(unfiled));
    }

    [Fact]
    public async Task FolderAcl_AddsUpAcrossParents_AndSubfolderAddsItsOwn()
    {
        var doc = await Upload("x", "Kho/Con");
        await SetFolderAcl(await FolderId("Kho"), "dept:a");
        await SetFolderAcl(await FolderId("Con", await FolderId("Kho")), "dept:b");

        Assert.Equal([("dept:a", AclSource.Folder), ("dept:b", AclSource.Folder)], await AclOf(doc));
    }

    [Fact]
    public async Task ChangingFolderAcl_RemovesOldInheritedRows_ButKeepsManualAndShare()
    {
        var doc = await Upload("x", "Kho", acl: ["user:thu-cong"]);
        await Sharing().Handle(new ShareDocumentCommand(["user:chia-se"], DocumentId: doc), default);
        var kho = await FolderId("Kho");
        await SetFolderAcl(kho, "dept:cu");

        await SetFolderAcl(kho, "dept:moi");

        Assert.Equal([("dept:moi", AclSource.Folder), ("user:chia-se", AclSource.Share), ("user:thu-cong", AclSource.Manual)], await AclOf(doc));
    }

    [Fact]
    public async Task ClearingFolderAcl_RemovesAllInheritedRows()
    {
        var doc = await Upload("x", "Kho");
        var kho = await FolderId("Kho");
        await SetFolderAcl(kho, "dept:a");

        await SetFolderAcl(kho);

        Assert.Empty(await AclOf(doc));
    }

    [Fact]
    public async Task FolderAcl_WhenManualAclHasSamePrincipal_DoesNotDuplicate_AndManualWins()
    {
        var doc = await Upload("x", "Kho", acl: ["dept:a"]);

        await SetFolderAcl(await FolderId("Kho"), "dept:a");

        Assert.Equal([("dept:a", AclSource.Manual)], await AclOf(doc));
    }

    [Fact]
    public async Task ManualUpload_OverridesInheritedRowWithSamePrincipal_WithoutError()
    {
        var doc = await Upload("x", "Kho", externalId: "E1");
        await SetFolderAcl(await FolderId("Kho"), "dept:a");

        await Upload("x", externalId: "E1", acl: ["dept:a"]);

        Assert.Equal([("dept:a", AclSource.Manual)], await AclOf(doc));
    }

    [Fact]
    public async Task NewFolderCreatedByUpload_InheritsExistingParentAcl()
    {
        await Upload("đầu", "Kho");
        await SetFolderAcl(await FolderId("Kho"), "dept:a");

        var later = await Upload("sau", "Kho/Mới");

        Assert.Equal([("dept:a", AclSource.Folder)], await AclOf(later));
    }

    [Fact]
    public async Task MoveDocument_ChangesInheritedAcl()
    {
        var doc = await Upload("x", "A");
        await Upload("y", "B");
        await SetFolderAcl(await FolderId("A"), "dept:a");
        await SetFolderAcl(await FolderId("B"), "dept:b");
        var move = new MoveDocumentCommandHandler(_h.Documents, _h.FolderRepo, _h.Uow, _h.Folders());

        var r = await move.Handle(new MoveDocumentCommand(doc, await FolderId("B")), default);

        Assert.True(r.IsSuccess);
        Assert.Equal([("dept:b", AclSource.Folder)], await AclOf(doc));

        await move.Handle(new MoveDocumentCommand(doc, null), default);
        Assert.Empty(await AclOf(doc));
        Assert.Null((await _h.ReloadDocument(doc)).FolderId);
    }

    [Fact]
    public async Task Move_UnknownDocumentOrFolder_Fails()
    {
        var doc = await Upload("x");
        var move = new MoveDocumentCommandHandler(_h.Documents, _h.FolderRepo, _h.Uow, _h.Folders());

        Assert.Equal(FolderErrors.DocumentNotFound, (await move.Handle(new MoveDocumentCommand(999, null), default)).Error);
        Assert.Equal(FolderErrors.NotFound, (await move.Handle(new MoveDocumentCommand(doc, 999), default)).Error);
    }

    [Fact]
    public async Task NewVersion_StaysInFolder_KeepsShares_AndInheritsFolderAcl()
    {
        var v1 = await Upload("một", "Kho", "HD-1");
        await SetFolderAcl(await FolderId("Kho"), "dept:a");
        await Sharing().Handle(new ShareDocumentCommand(["user:chia-se"], DocumentId: v1), default);

        var v2 = await Upload("hai", externalId: "HD-1");

        Assert.NotEqual(v1, v2);
        Assert.Equal(await FolderId("Kho"), (await _h.ReloadDocument(v2)).FolderId);
        Assert.Equal([("dept:a", AclSource.Folder), ("user:chia-se", AclSource.Share)], await AclOf(v2));
    }

    [Fact]
    public async Task ReuploadingSameContentWithAnotherPath_MovesTheDocument()
    {
        var doc = await Upload("x", "A");
        await SetFolderAcl(await FolderId("A"), "dept:a");

        var again = await Upload("x", "B");

        Assert.Equal(doc, again);
        Assert.Equal(await FolderId("B"), (await _h.ReloadDocument(doc)).FolderId);
        Assert.Empty(await AclOf(doc));
    }

    [Fact]
    public async Task Share_OnlyAddsAccess_AndRevokeOnlyRemovesWhatWasShared()
    {
        var doc = await Upload("x", acl: ["user:an"]);

        var shared = await Sharing().Handle(new ShareDocumentCommand(["USER:An", "dept:b"], DocumentId: doc), default);
        var again = await Sharing().Handle(new ShareDocumentCommand(["dept:b"], DocumentId: doc), default);
        var revoked = await Sharing().Handle(new ShareDocumentCommand(["user:an", "dept:b"], DocumentId: doc, Revoke: true), default);

        Assert.Equal(1, shared.Value!.Changed);
        Assert.Equal(0, again.Value!.Changed);
        Assert.Equal(1, revoked.Value!.Changed);
        Assert.Equal([("user:an", AclSource.Manual)], await AclOf(doc));
    }

    [Fact]
    public async Task Share_ByConnectorAndExternalId_OnlyReachesThatConnectorsDocuments()
    {
        var mine = await Upload("x", externalId: "HD-1");
        var other = new Connector { Name = "Khác", Type = ConnectorType.Rest, TenantId = Tenant, IsEnabled = true };
        await _h.Connectors.AddAsync(other);
        await _h.Uow.SaveChangesAsync();
        var manualId = (await _h.Connectors.ListAsync(c => c.Type == ConnectorType.Manual, c => c.Id, c => c.Id, 0, 1)).Single();

        var ok = await Sharing().Handle(new ShareDocumentCommand(["user:an"], ConnectorId: manualId, ExternalId: "HD-1"), default);
        var wrong = await Sharing().Handle(new ShareDocumentCommand(["user:an"], ConnectorId: other.Id, ExternalId: "HD-1"), default);

        Assert.Equal(mine, ok.Value!.DocumentId);
        Assert.Equal(FolderErrors.DocumentNotFound, wrong.Error);
        Assert.Equal([("user:an", AclSource.Share)], await AclOf(mine));
    }

    [Fact]
    public async Task Share_WithEveryone_NeedsExplicitConfirmation()
    {
        var doc = await Upload("x");

        var refused = await Sharing().Handle(new ShareDocumentCommand([WellKnownPrincipals.Everyone], DocumentId: doc), default);
        var accepted = await Sharing().Handle(new ShareDocumentCommand([WellKnownPrincipals.Everyone], DocumentId: doc, ConfirmEveryone: true), default);

        Assert.Equal(FolderErrors.ConfirmEveryone, refused.Error);
        Assert.True(accepted.IsSuccess);
        Assert.Equal([("all:tenant", AclSource.Share)], await AclOf(doc));
    }

    [Fact]
    public void ShareValidator_RejectsBadInput()
    {
        var v = new ShareDocumentCommandValidator();

        Assert.False(v.Validate(new ShareDocumentCommand([], DocumentId: 1)).IsValid);
        Assert.False(v.Validate(new ShareDocumentCommand(["khong-hop-le"], DocumentId: 1)).IsValid);
        Assert.False(v.Validate(new ShareDocumentCommand(["user:an"])).IsValid);
        Assert.True(v.Validate(new ShareDocumentCommand(["user:an"], ConnectorId: 1, ExternalId: "x")).IsValid);
    }

    [Fact]
    public async Task FolderAcl_Everyone_NeedsExplicitConfirmation_ThenReachesDocuments()
    {
        var doc = await Upload("x", "Chung");
        var kho = await FolderId("Chung");

        var refused = await SetAcl().Handle(new SetFolderAclCommand([WellKnownPrincipals.Everyone], FolderId: kho), default);
        Assert.Equal(FolderErrors.ConfirmEveryone, refused.Error);
        Assert.Empty(await AclOf(doc));

        await SetAcl().Handle(new SetFolderAclCommand([WellKnownPrincipals.Everyone], FolderId: kho, ConfirmEveryone: true), default);
        Assert.Equal([("all:tenant", AclSource.Folder)], await AclOf(doc));
    }

    [Fact]
    public async Task FolderAclByPath_CreatesMissingPath_AndAppliesToExistingDocuments()
    {
        var connectorId = (await _h.Connectors.ListAsync(c => c.Type == ConnectorType.Manual, c => c.Id, c => c.Id, 0, 1)).Single();
        var doc = await Upload("x", "Kho/Con");

        var r = await SetAcl().Handle(new SetFolderAclCommand(["dept:a"], ConnectorId: connectorId, Path: "Kho/Con/Moi"), default);
        var onExisting = await SetAcl().Handle(new SetFolderAclCommand(["dept:b"], ConnectorId: connectorId, Path: "Kho"), default);

        Assert.True(r.IsSuccess && onExisting.IsSuccess);
        Assert.Equal(await FolderId("Moi", await FolderId("Con", await FolderId("Kho"))), r.Value);
        Assert.Equal([("dept:b", AclSource.Folder)], await AclOf(doc));
    }

    [Fact]
    public async Task FolderAclByPath_RejectsUnknownConnectorAndBadPath()
    {
        var connectorId = (await _h.Connectors.ListAsync(c => c.Type == ConnectorType.Manual, c => c.Id, c => c.Id, 0, 1)).Single();

        var unknown = await SetAcl().Handle(new SetFolderAclCommand(["dept:a"], ConnectorId: 999, Path: "Kho"), default);
        var bad = await SetAcl().Handle(new SetFolderAclCommand(["dept:a"], ConnectorId: connectorId, Path: "../x"), default);

        Assert.Equal(FolderErrors.UnknownConnector, unknown.Error);
        Assert.False(bad.IsSuccess);
        Assert.Equal(0, await _h.FolderRepo.CountAsync());
    }

    [Fact]
    public async Task CreateFolder_RejectsDuplicateSiblingAndTooDeep()
    {
        var create = new CreateFolderCommandHandler(_h.FolderRepo, _h.Uow);
        var kho = (await create.Handle(new CreateFolderCommand(null, " Kho ", FolderKind.Department), default)).Value;

        var duplicate = await create.Handle(new CreateFolderCommand(null, "kho"), default);
        var child = await create.Handle(new CreateFolderCommand(kho, "kho"), default);
        Assert.Equal(FolderErrors.Exists, duplicate.Error);
        Assert.True(child.IsSuccess);
        Assert.Equal(FolderKind.Department, (await _h.FolderRepo.GetByIdAsync(kho))!.Kind);
        Assert.Equal("Kho", (await _h.FolderRepo.GetByIdAsync(kho))!.Name);

        var parent = kho;
        for (var depth = 2; depth <= FolderPath.MaxDepth; depth++)
            parent = (await create.Handle(new CreateFolderCommand(parent, $"c{depth}"), default)).Value;
        Assert.Equal(FolderErrors.TooDeep, (await create.Handle(new CreateFolderCommand(parent, "quá sâu"), default)).Error);
        Assert.Equal(FolderErrors.NotFound, (await create.Handle(new CreateFolderCommand(999, "x"), default)).Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a/b")]
    [InlineData("..")]
    public void CreateFolderValidator_RejectsBadNames(string name) =>
        Assert.False(new CreateFolderCommandValidator().Validate(new CreateFolderCommand(null, name)).IsValid);

    private GetLibraryTreeQueryHandler Tree() => new(_h.FolderRepo, _h.FolderAcls, _h.Documents);

    [Fact]
    public async Task Tree_Admin_SeesEverything_IncludingUnfiledAndAcl()
    {
        var filed = await Upload("a", "Kho/Con");
        var unfiled = await Upload("b");
        await SetFolderAcl(await FolderId("Kho"), "dept:a");

        var tree = (await Tree().Handle(new GetLibraryTreeQuery([], IsAdmin: true), default)).Value!;

        Assert.Equal(["Con", "Kho"], tree.Folders.Select(f => f.Name).Order());
        Assert.Equal(["dept:a"], tree.Folders.Single(f => f.Name == "Kho").Acl);
        Assert.Null(tree.Documents.Single(d => d.Id == unfiled).FolderId);
        Assert.NotNull(tree.Documents.Single(d => d.Id == filed).FolderId);
    }

    [Fact]
    public async Task Tree_NormalUser_SeesOnlyPermittedDocuments_AndTheirFolderPath()
    {
        var mine = await Upload("của tôi", "Kho/Con", acl: ["user:an"]);
        await Upload("người khác", "Kho/Khác", acl: ["user:bao"]);
        await Upload("kho khác", "Riêng", acl: ["user:bao"]);

        var tree = (await Tree().Handle(new GetLibraryTreeQuery(["user:an"], IsAdmin: false), default)).Value!;

        Assert.Equal([mine], tree.Documents.Select(d => d.Id));
        Assert.Equal(["Con", "Kho"], tree.Folders.Select(f => f.Name).Order());
        Assert.All(tree.Folders, f => Assert.Empty(f.Acl));
    }

    [Fact]
    public async Task Tree_NormalUser_SeesFoldersGrantedDirectly_AndInheritedDocuments()
    {
        await Upload("x", "Chung/Con");
        await SetAcl().Handle(new SetFolderAclCommand([WellKnownPrincipals.Everyone], FolderId: await FolderId("Chung"), ConfirmEveryone: true), default);

        var tree = (await Tree().Handle(new GetLibraryTreeQuery(["user:an", WellKnownPrincipals.Everyone], IsAdmin: false), default)).Value!;
        var stranger = (await Tree().Handle(new GetLibraryTreeQuery(["user:an"], IsAdmin: false), default)).Value!;

        Assert.Single(tree.Documents);
        Assert.Equal(["Chung", "Con"], tree.Folders.Select(f => f.Name).Order());
        Assert.Empty(stranger.Documents);
        Assert.Empty(stranger.Folders);
    }

    [Fact]
    public async Task DocumentAclQuery_ListsEveryReasonAUserCanSee()
    {
        var doc = await Upload("x", "Kho", acl: ["user:an"]);
        await SetFolderAcl(await FolderId("Kho"), "dept:a");
        await Sharing().Handle(new ShareDocumentCommand(["user:bao"], DocumentId: doc), default);

        var r = await new GetDocumentAclQueryHandler(_h.Documents, _h.Acls).Handle(new GetDocumentAclQuery(doc), default);

        Assert.Equal([("dept:a", AclSource.Folder), ("user:an", AclSource.Manual), ("user:bao", AclSource.Share)],
            r.Value!.Select(e => (e.Principal, e.Source)));
        Assert.Equal(FolderErrors.DocumentNotFound,
            (await new GetDocumentAclQueryHandler(_h.Documents, _h.Acls).Handle(new GetDocumentAclQuery(999), default)).Error);
    }

    [Fact]
    public void FolderPath_ParsesAndValidates()
    {
        Assert.True(FolderPath.TryParse(" A / B\\C ", out var parts, out _));
        Assert.Equal(["A", "B", "C"], parts);
        Assert.True(FolderPath.TryParse(null, out var none, out _));
        Assert.Empty(none);
        Assert.False(FolderPath.TryParse(new string('x', FolderPath.MaxNameLength + 1), out _, out _));
        Assert.False(FolderPath.TryParse("a/\u0007b", out _, out _));
    }
}
