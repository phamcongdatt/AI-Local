using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Acl.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Acl;

/// <summary>Thay toàn bộ principal ánh xạ của một người dùng (rỗng = gỡ hết).</summary>
public record ReplaceUserPrincipalsCommand(string UserKey, IReadOnlyList<string> Principals)
    : IRequest<Result<UserPrincipalsDto>>;

public class ReplaceUserPrincipalsCommandValidator : AbstractValidator<ReplaceUserPrincipalsCommand>
{
    public ReplaceUserPrincipalsCommandValidator()
    {
        RuleFor(x => x.UserKey).NotEmpty().MaximumLength(256).Must(k => !k.Any(char.IsWhiteSpace) && !k.Contains(':'))
            .WithMessage("UserKey không được chứa khoảng trắng hoặc dấu hai chấm.");
        RuleFor(x => x.Principals).NotNull();
        RuleFor(x => x.Principals.Count).LessThanOrEqualTo(200).When(x => x.Principals is not null);
        RuleForEach(x => x.Principals).Must(PrincipalNormalizer.IsValid)
            .WithMessage("Principal phải có dạng loại:giá-trị (loại là chữ thường, ví dụ user, group, role, department).");
    }
}

public class ReplaceUserPrincipalsCommandHandler(IRepository<UserPrincipal> mappings, IUnitOfWork uow)
    : IRequestHandler<ReplaceUserPrincipalsCommand, Result<UserPrincipalsDto>>
{
    public async Task<Result<UserPrincipalsDto>> Handle(ReplaceUserPrincipalsCommand request, CancellationToken ct)
    {
        var user = PrincipalNormalizer.Normalize(request.UserKey);
        var principals = PrincipalNormalizer.NormalizeAll(request.Principals);

        await uow.ExecuteInTransactionAsync(async token =>
        {
            await mappings.DeleteWhereAsync(m => m.UserKey == user, token);
            await mappings.AddRangeAsync(principals.Select(p => new UserPrincipal { UserKey = user, PrincipalCode = p }), token);
            await uow.SaveChangesAsync(token);
        }, ct);

        return Result<UserPrincipalsDto>.Success(new UserPrincipalsDto(user, principals.Order().ToList()));
    }
}
