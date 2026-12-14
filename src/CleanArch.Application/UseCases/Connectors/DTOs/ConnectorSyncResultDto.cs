namespace CleanArch.Application.UseCases.Connectors.DTOs;

/// <param name="Scanned">Số bản ghi connector liệt kê được.</param>
/// <param name="Ingested">Số bản ghi đã nạp (mới hoặc phiên bản mới).</param>
/// <param name="Skipped">Số bản ghi không đổi so với lần nạp trước.</param>
/// <param name="Failed">Số bản ghi lỗi (đọc file hoặc nạp thất bại).</param>
/// <param name="Error">Lỗi mức connector (cấu hình sai, không truy cập được nguồn); null nếu chạy được.</param>
public record ConnectorSyncResultDto(long ConnectorId, int Scanned, int Ingested, int Skipped, int Failed, string? Error = null);
