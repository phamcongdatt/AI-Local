using CleanArch.Application.UseCases.Acl.DTOs;

namespace CleanArch.WebAPI.Models.Requests.Acl;

public class ReplacePrincipalEdgesRequest
{
    public List<PrincipalEdgeItem> Edges { get; set; } = [];

    /// <summary>Tên hiển thị các principal (ví dụ phòng ban). Bỏ qua trường này = giữ nguyên danh mục tên cũ.</summary>
    public List<PrincipalNodeItem>? Nodes { get; set; }

    public IReadOnlyList<PrincipalEdgeDto> ToEdgeDtos() => Edges.Select(e => new PrincipalEdgeDto(e.Child, e.Parent)).ToList();

    public IReadOnlyList<PrincipalNodeDto>? ToNodeDtos() => Nodes?.Select(n => new PrincipalNodeDto(n.Principal, n.Name)).ToList();
}

public class PrincipalEdgeItem
{
    public required string Child { get; set; }
    public required string Parent { get; set; }
}

public class PrincipalNodeItem
{
    public required string Principal { get; set; }
    public required string Name { get; set; }
}
