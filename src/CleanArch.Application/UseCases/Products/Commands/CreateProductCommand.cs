using CleanArch.Application.Common;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Products.Commands;

public record CreateProductCommand(string Name, decimal Price) : IRequest<Result<long>>;

public class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0);
    }
}

public class CreateProductCommandHandler(IRepository<Product> repo, IUnitOfWork uow)
    : IRequestHandler<CreateProductCommand, Result<long>>
{
    public async Task<Result<long>> Handle(CreateProductCommand request, CancellationToken ct)
    {
        if (await repo.AnyAsync(x => x.Name == request.Name, ct))
            return Result<long>.Failure("Tên sản phẩm đã tồn tại.");

        var product = new Product { Name = request.Name, Price = request.Price };
        await repo.AddAsync(product, ct);
        await uow.SaveChangesAsync(ct);
        return Result<long>.Success(product.Id);
    }
}
