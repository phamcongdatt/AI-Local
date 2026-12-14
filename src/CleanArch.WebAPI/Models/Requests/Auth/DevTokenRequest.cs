namespace CleanArch.WebAPI.Models.Requests.Auth;

public class DevTokenRequest
{
    public required string UserKey { get; set; }
    public List<string> Principals { get; set; } = [];
    public bool IsAdmin { get; set; }
}
