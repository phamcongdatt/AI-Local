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

public class AskQueryHandler(HybridSearchService search, IChatModel chat, AuditRecorder audit, AskRetryPolicy? retry = null,
    ContextCompressor? compressor = null) : IRequestHandler<AskQuery, Result<AskAnswerDto>>
{
    public async Task<Result<AskAnswerDto>> Handle(AskQuery request, CancellationToken ct)
    {
        // Câu xã giao hiển nhiên: trả lời ngay, không đụng tới tài liệu, không đính nguồn, không tốn lần gọi model phân loại.
        if (ChatPrompt.IsObviousSmallTalk(request.Question)) return await SmallTalkAsync(request, ct);

        var principals = PrincipalNormalizer.NormalizeAll(request.Principals);
        var outcome = (await RetrievalLoop.SearchAsync(search, chat, retry, request.Question, principals,
            request.Filter ?? SearchFilter.None, ct)).Outcome;
        var hits = outcome.Hits;

        await audit.RecordAsync(request.UserKey, AuditActions.Ask, request.Question,
            hits.Select(h => h.ChunkId), hits.Select(h => h.DocumentId), ct);

        // Không có đoạn nào được phép: không bao giờ đưa tài liệu cho model (FR-ASK-004). Một lần gọi duy nhất, không kèm
        // đoạn trích: xã giao thì đáp ngắn, hỏi thông tin tài liệu thì model trả đúng câu "không tìm thấy".
        if (hits.Count == 0) return await NoDocumentsReplyAsync(request.Question, ct);

        var context = compressor is null ? hits : await compressor.CompressAsync(request.Question, hits, ct);
        var completed = await chat.CompleteAsync(RagPrompt.Build(request.Question, context), ct);
        if (!completed.IsSuccess)
            return Result<AskAnswerDto>.Failure("Không thể tạo câu trả lời lúc này. Vui lòng thử lại sau.");

        var answer = completed.Value!.Trim();

        // Model kết luận không đủ thông tin: không hiển thị các nguồn không liên quan như thể là căn cứ.
        if (answer.StartsWith(RagPrompt.NotFoundAnswer, StringComparison.OrdinalIgnoreCase)) return NotFound;

        // Trả lời mà không trích dẫn đoạn nào (xã giao, kiến thức chung): không đính nguồn, coi là câu trò chuyện.
        var cited = RagPrompt.KeepCited(answer, RagPrompt.ToSources(hits), outcome.HasStrongEvidence);
        return Result<AskAnswerDto>.Success(cited.Count == 0
            ? new AskAnswerDto(answer, Found: false, [], IsChat: true)
            : new AskAnswerDto(answer, Found: true, cited));
    }

    private static Result<AskAnswerDto> NotFound =>
        Result<AskAnswerDto>.Success(new AskAnswerDto(RagPrompt.NotFoundAnswer, Found: false, []));

    private async Task<Result<AskAnswerDto>> SmallTalkAsync(AskQuery request, CancellationToken ct)
    {
        await audit.RecordAsync(request.UserKey, AuditActions.Ask, request.Question, [], [], ct);
        return Result<AskAnswerDto>.Success(new AskAnswerDto(ChatPrompt.FixedReply(request.Question)!, Found: false, [], IsChat: true));
    }

    private async Task<Result<AskAnswerDto>> ChatReplyAsync(string question, CancellationToken ct)
    {
        var reply = await chat.CompleteAsync(ChatPrompt.BuildReply(question), ct);
        return reply.IsSuccess && !string.IsNullOrWhiteSpace(reply.Value)
            ? Result<AskAnswerDto>.Success(new AskAnswerDto(reply.Value.Trim(), Found: false, [], IsChat: true))
            : NotFound;
    }

    /// <summary>Không có đoạn trích: model tự phân biệt xã giao với câu hỏi tài liệu ngay trong một lần trả lời.</summary>
    private async Task<Result<AskAnswerDto>> NoDocumentsReplyAsync(string question, CancellationToken ct)
    {
        var result = await ChatReplyAsync(question, ct);
        return result.IsSuccess && result.Value!.Answer.StartsWith(RagPrompt.NotFoundAnswer, StringComparison.OrdinalIgnoreCase)
            ? NotFound
            : result;
    }
}
