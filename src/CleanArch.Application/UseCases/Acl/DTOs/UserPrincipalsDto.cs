namespace CleanArch.Application.UseCases.Acl.DTOs;

public record UserPrincipalsDto(string UserKey, IReadOnlyList<string> Principals);
