namespace CleanArch.Application.UseCases.Acl.DTOs;

/// <summary>Tên hiển thị của một principal (ví dụ <c>dept:ke-toan</c> → "Phòng Kế toán").</summary>
public record PrincipalNodeDto(string Principal, string Name);
