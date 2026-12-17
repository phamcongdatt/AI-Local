using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Folders;

/// <param name="ParentId">null = tạo kho (thư mục gốc).</param>
public record CreateFolderCommand(long? ParentId, string Name, FolderKind Kind = FolderKind.Other) : IRequest<Result<long>>;

public class CreateFolderCommandValidator : AbstractValidator<CreateFolderCommand>
{
    public CreateFolderCommandValidator()
    {
        RuleFor(x => x.Name).Must(FolderPath.IsValidName).WithMessage(FolderErrors.InvalidName);
        RuleFor(x => x.Kind).IsInEnum();
    }
}

public class CreateFolderCommandHandler(IRepository<Folder> folders, IUnitOfWork uow) : IRequestHandler<CreateFolderCommand, Result<long>>
{
    public async Task<Result<long>> Handle(CreateFolderCommand r, CancellationToken ct)
    {
        var name = r.Name.Trim();
        var tenantId = 0L;
        if (r.ParentId is { } parentId)
        {
            var depth = 1;
            for (long? cursor = parentId; cursor is { } id; depth++)
            {
                var node = await folders.FirstOrDefaultAsync(f => f.Id == id, f => new { f.TenantId, f.ParentId }, ct);
                if (node is null) return Result<long>.Failure(FolderErrors.NotFound);
                tenantId = node.TenantId;
                cursor = node.ParentId;
                if (depth >= FolderPath.MaxDepth) return Result<long>.Failure(FolderErrors.TooDeep);
            }
        }

        var siblings = await folders.ListAsync(f => f.ParentId == r.ParentId, f => f.Name, f => f.Id, 0, FolderService.MaxFolders, ct);
        if (siblings.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            return Result<long>.Failure(FolderErrors.Exists);

        var folder = new Folder { TenantId = tenantId, ParentId = r.ParentId, Name = name, Kind = r.ParentId is null ? r.Kind : FolderKind.Other };
        await folders.AddAsync(folder, ct);
        await uow.SaveChangesAsync(ct);
        return Result<long>.Success(folder.Id);
    }
}
