using CleanArch.Application.Common;
using CleanArch.Domain.Entities;

namespace CleanArch.Application.Interfaces;

/// <param name="ConfigJson">Cấu hình riêng của connector (cột <c>Connector.ConfigJson</c>); không chứa mật khẩu rõ.</param>
public record ConnectorContext(long ConnectorId, string? ConfigJson);

/// <param name="ExternalId">Mã ổn định của bản ghi ở nguồn (watch folder: đường dẫn tương đối, dùng dấu '/').</param>
/// <param name="ModifiedUtc">Thời điểm nguồn sửa lần cuối, dùng để bỏ qua bản ghi không đổi.</param>
public record ConnectorChange(string ExternalId, string FileName, long Size, DateTime ModifiedUtc);

/// <summary>
/// Một loại nguồn nạp tài liệu (FR-CON-001). Thêm loại mới chỉ cần thêm một class cài đặt và đăng ký DI;
/// lõi nạp (<c>RunConnectorSyncCommand</c>) không phải sửa.
/// </summary>
public interface IConnector
{
    ConnectorType Type { get; }

    /// <summary>Kiểm tra cấu hình và khả năng truy cập nguồn. Trả thông điệp mô tả khi thành công.</summary>
    Task<Result<string>> TestAsync(ConnectorContext context, CancellationToken ct = default);

    /// <summary>Liệt kê các bản ghi sẵn sàng để nạp (bỏ qua bản ghi còn đang được ghi dở).</summary>
    Task<Result<IReadOnlyList<ConnectorChange>>> ListChangesAsync(ConnectorContext context, CancellationToken ct = default);

    /// <summary>Mở nội dung bản ghi; người gọi chịu trách nhiệm đóng stream.</summary>
    Task<Stream> FetchAsync(ConnectorContext context, ConnectorChange change, CancellationToken ct = default);

    /// <summary>Dịch quyền ở nguồn sang principal (<c>loại:giá-trị</c>). Rỗng nghĩa là không ai được xem (deny by default).</summary>
    IReadOnlyList<string> MapAcl(ConnectorContext context, ConnectorChange change);
}
