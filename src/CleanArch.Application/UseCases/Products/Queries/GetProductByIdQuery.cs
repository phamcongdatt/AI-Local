using CleanArch.Application.Common;
using CleanArch.Application.UseCases.Products.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Products.Queries;

public record GetProductByIdQuery(long Id) : IRequest<Result<ProductDto>>;

public class GetProductByIdQueryHandler(IRepository<Product> repo)
    : IRequestHandler<GetProductByIdQuery, Result<ProductDto>>
{
    public async Task<Result<ProductDto>> Handle(GetProductByIdQuery request, CancellationToken ct)
    {
        var dto = await repo.FirstOrDefaultAsync(x => x.Id == request.Id,
            x => new ProductDto(x.Id, x.Name, x.Price), ct);
        return dto is null ? Result<ProductDto>.Failure("Không tìm thấy sản phẩm.") : Result<ProductDto>.Success(dto);
    }
}
