namespace CleanArch.Application.UseCases.Ask.DTOs;

/// <param name="Found">false khi không có đoạn nào được phép/liên quan để trả lời.</param>
/// <param name="IsChat">true khi là câu trả lời xã giao (không dựa trên tài liệu, không có nguồn).</param>
public record AskAnswerDto(string Answer, bool Found, IReadOnlyList<AskSourceDto> Sources, bool IsChat = false);
