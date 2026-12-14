using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Acl;

/// <param name="UserKey">null = liệt kê mọi người dùng đã được ánh xạ.</param>
public record GetUserPrincipalsQuery(string? UserKey = null) : IRequest<Result<IReadOnlyList<UserPrincipalsDto>>>;

public class GetUserPrincipalsQueryHandler(IRepository<UserPrincipal> mappings)
    : IRequestHandler<GetUserPrincipalsQuery, Result<IReadOnlyList<UserPrincipalsDto>>>
{
    private const int MaxRows = 5000;

    public async Task<Result<IReadOnlyList<UserPrincipalsDto>>> Handle(GetUserPrincipalsQuery request, CancellationToken ct)
    {
        var user = request.UserKey is null ? null : PrincipalNormalizer.Normalize(request.UserKey);
        var rows = await mappings.ListAsync(m => user == null || m.UserKey == user,
            m => new { m.UserKey, m.PrincipalCode }, m => m.UserKey, 0, MaxRows, ct);

        IReadOnlyList<UserPrincipalsDto> result = rows.GroupBy(r => r.UserKey)
            .Select(g => new UserPrincipalsDto(g.Key, g.Select(x => x.PrincipalCode).Order().ToList())).ToList();
        return Result<IReadOnlyList<UserPrincipalsDto>>.Success(result);
    }
}
