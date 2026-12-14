using CleanArch.Domain.Entities;

namespace CleanArch.Application.UseCases.Documents.DTOs;

/// <param name="AlreadyExisted">true nếu file cùng nội dung đã là phiên bản hiện hành trong cùng nguồn (không tạo bản mới).</param>
/// <param name="Version">Số phiên bản của tài liệu trả về; &gt; 1 nghĩa là vừa tạo bản cập nhật.</param>
public record UploadDocumentResultDto(long DocumentId, DocumentStatus Status, bool AlreadyExisted, int Version = 1);
