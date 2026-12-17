namespace CleanArch.Application.UseCases.Audit;

public static class AuditActions
{
    public const string Search = "search";
    public const string SearchByFile = "search.file";
    public const string Ask = "ask";
    public const string FileOpen = "file.open";
    public const string FileDenied = "file.denied";
    public const string AclSync = "acl.sync";
    public const string ConnectorCreate = "connector.create";
    public const string ConnectorUpdate = "connector.update";
    public const string ConnectorDelete = "connector.delete";
    public const string ConnectorToggle = "connector.toggle";
    public const string ConnectorRotateKey = "connector.rotate-key";
    public const string DocumentTrashRequest = "document.trash-request";
    public const string DocumentTrashApprove = "document.trash-approve";
    public const string DocumentTrashReject = "document.trash-reject";
    public const string DocumentRestore = "document.restore";
    public const string DocumentReprocess = "document.reprocess";
    public const string DocumentUpload = "document.upload";
    public const string DocumentPurge = "document.purge";
    public const string DocumentShare = "document.share";
    public const string DocumentUnshare = "document.unshare";
    public const string DocumentMove = "document.move";
    public const string FolderCreate = "folder.create";
    public const string FolderAcl = "folder.acl";
    public const string AuthAdminToken = "auth.admin-token";
}
