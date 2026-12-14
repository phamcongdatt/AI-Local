namespace CleanArch.Application.Interfaces;

public enum ChatTurnRole { System, User, Assistant }

/// <summary>Một lượt hội thoại gửi cho model.</summary>
public record ChatTurn(ChatTurnRole Role, string Content);
