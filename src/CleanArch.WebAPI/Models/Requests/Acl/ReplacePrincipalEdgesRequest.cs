namespace CleanArch.WebAPI.Models.Requests.Acl;

public class ReplacePrincipalEdgesRequest
{
    public List<PrincipalEdgeItem> Edges { get; set; } = [];
}

public class PrincipalEdgeItem
{
    public required string Child { get; set; }
    public required string Parent { get; set; }
}
