using CleanArch.Application.UseCases.Ask.DTOs;

namespace CleanArch.Application.UseCases.Chats.DTOs;

public record ChatSessionDto(long Id, string Title, DateTime LastActivityAt);

public record ChatMessageDto(long Id, string Role, string Content, IReadOnlyList<AskSourceDto> Sources, bool IsChat, DateTime CreatedAt);

public record ChatSessionDetailDto(long Id, string Title, IReadOnlyList<ChatMessageDto> Messages);
