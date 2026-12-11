using CleanArch.Application.UseCases.Products.Commands;
using CleanArch.Application.UseCases.Products.Queries;
using CleanArch.WebAPI.Models.Requests.Products;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace CleanArch.WebAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProductsController(ISender sender) : ControllerBase
{
    [HttpGet("{id:long}")]
    public async Task<IActionResult> Get(long id, CancellationToken ct)
    {
        var r = await sender.Send(new GetProductByIdQuery(id), ct);
        return r.IsSuccess ? Ok(r.Value) : NotFound(new { error = r.Error });
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateProductRequest req, CancellationToken ct)
    {
        var r = await sender.Send(new CreateProductCommand(req.Name, req.Price), ct);
        return r.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = r.Value }, new { id = r.Value })
            : BadRequest(new { error = r.Error });
    }
}
