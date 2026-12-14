namespace CleanArch.WebAPI.Models.Requests.Acl;

public class ReplaceUserPrincipalsRequest
{
    public List<string> Principals { get; set; } = [];
}
