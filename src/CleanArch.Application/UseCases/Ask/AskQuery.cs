using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Search;
using FluentValidation;
using MediatR;

namespace CleanArch.Application.UseCases.Ask;

/// <param name="Principals">Principal của người hỏi (do IPrincipalResolver cấp).</param>
public record AskQuery(string Question, IReadOnlyCollection<string> Principals, SearchFilter? Filter = null, string? UserKey = null)
    : IRequest<Result<AskAnswerDto>>;

public class AskQueryValidator : AbstractValidator<AskQuery>
{
    public AskQueryValidator() => RuleFor(x => x.Question).NotEmpty().MaximumLength(RagPrompt.MaxQuestionLength);
}

public class AskQueryHandler(HybridSearchService search, IChatModel chat, AuditRecorder audit) : IRequestHandler<AskQuery, Result<AskAnswerDto>>
{
    public async Task<Result<AskAnswerDto>> Handle(AskQuery request, CancellationToken ct)
    {
        // Câu xã giao hiển nhiên: trả lời ngay, không đụng tới tài liệu, không đính nguồn, không tốn lần gọi model phân loại.
        if (ChatPrompt.IsObviousSmallTalk(request.Question)) return await SmallTalkAsync(request, ct);

        var principals = PrincipalNormalizer.NormalizeAll(request.Principals);
        var outcome = await search.SearchWithEvidenceAsync(request.Question, principals, request.Filter ?? SearchFilter.None,
            SearchPolicy.AskContextChunks, ct, SearchPolicy.AskMaxChunksPerDocument, focusOnKeywordHits: true);
        var hits = outcome.Hits;

        // Chỉ khi tìm kiếm không cho bằng chứng mạnh mới nhờ model phân loại; đoạn tìm được không bao giờ đưa vào nhánh chat.
        if (!outcome.HasStrongEvidence && await ChatPrompt.IsSmallTalkAsync(chat, request.Question, ct))
            return await SmallTalkAsync(request, ct);

        await audit.RecordAsync(request.UserKey, AuditActions.Ask, request.Question,
            hits.Select(h => h.ChunkId), hits.Select(h => h.DocumentId), ct);

        // Không có đoạn nào được phép: không bao giờ đưa tài liệu cho model (FR-ASK-004).
        if (hits.Count == 0) return NotFound;

        var completed = await chat.CompleteAsync(RagPrompt.Build(request.Question, hits), ct);
        if (!completed.IsSuccess)
            return Result<AskAnswerDto>.Failure("Không thể tạo câu trả lời lúc này. Vui lòng thử lại sau.");

        var answer = completed.Value!.Trim();

        // Model tự kết luận không đủ thông tin: không hiển thị các nguồn không liên quan như thể là căn cứ.
        if (answer.StartsWith(RagPrompt.NotFoundAnswer, StringComparison.OrdinalIgnoreCase)) return NotFound;

        return Result<AskAnswerDto>.Success(new AskAnswerDto(answer, Found: true, RagPrompt.KeepCited(answer, RagPrompt.ToSources(hits))));
    }

    private static Result<AskAnswerDto> NotFound =>
        Result<AskAnswerDto>.Success(new AskAnswerDto(RagPrompt.NotFoundAnswer, Found: false, []));

    private async Task<Result<AskAnswerDto>> SmallTalkAsync(AskQuery request, CancellationToken ct)
    {
        await audit.RecordAsync(request.UserKey, AuditActions.Ask, request.Question, [], [], ct);
        return await ChatReplyAsync(request.Question, ct);
    }

    private async Task<Result<AskAnswerDto>> ChatReplyAsync(string question, CancellationToken ct)
    {
        var reply = await chat.CompleteAsync(ChatPrompt.BuildReply(question), ct);
        return reply.IsSuccess && !string.IsNullOrWhiteSpace(reply.Value)
            ? Result<AskAnswerDto>.Success(new AskAnswerDto(reply.Value.Trim(), Found: false, [], IsChat: true))
            : NotFound;
    }
}
