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
    public const string DocumentDelete = "document.delete";
    public const string DocumentReprocess = "document.reprocess";
}
