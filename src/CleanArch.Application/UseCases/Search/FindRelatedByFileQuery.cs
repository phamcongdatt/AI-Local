using System.Text.Json;
using CleanArch.Application.Common;
using CleanArch.Application.Interfaces;
using CleanArch.Application.UseCases.Ask.DTOs;
using CleanArch.Application.UseCases.Audit;
using CleanArch.Application.UseCases.Chats;
using CleanArch.Application.UseCases.Search.DTOs;
using CleanArch.Domain.Common;
using CleanArch.Domain.Entities;
using MediatR;

namespace CleanArch.Application.UseCases.Search;

/// <summary>
/// Người dùng gửi một file để tìm tài liệu liên quan. File chỉ được đọc trong bộ nhớ để lấy từ khoá, không lưu vào kho;
/// kết quả đi qua cùng đường tìm kiếm lọc ACL nên chỉ gồm tài liệu người đó có quyền xem.
/// </summary>
/// <param name="Content">Phải đọc và tua được (seekable).</param>
/// <param name="Question">Ghi chú thêm của người dùng (tuỳ chọn), được ghép vào câu truy vấn.</param>
/// <param name="SessionId">Phiên chat để ghi lượt tìm này vào; null thì tạo phiên mới. Chỉ ghi khi có <paramref name="UserKey"/>.</param>
public record FindRelatedByFileQuery(
    string FileName, Stream Content, string? Question,
    IReadOnlyCollection<string> Principals, SearchFilter? Filter = null, string? UserKey = null, long? SessionId = null)
    : IRequest<Result<RelatedDocumentsDto>>;

public class FindRelatedByFileQueryHandler(
    IEnumerable<IContentExtractor> extractors, HybridSearchService search, AuditRecorder audit,
    IRepository<ChatSession> sessions, IRepository<ChatMessage> messages, IUnitOfWork uow, TimeProvider clock)
    : IRequestHandler<FindRelatedByFileQuery, Result<RelatedDocumentsDto>>
{
    public const long MaxFileBytes = 10L * 1024 * 1024;
    public const string UnsupportedType = "Chỉ nhận file PDF, Word (.docx), Excel (.xlsx) hoặc văn bản (.txt).";
    public const string TooLarge = "File quá lớn (tối đa 10 MB).";
    public const string NoText = "Không đọc được nội dung chữ trong file (file rỗng hoặc là bản scan).";

    private const int MaxKeywords = 12;
    private const int MaxDocuments = 10;
    private const int SnippetLength = 300;
    private const int MaxQuestionLength = 300;
    private const int MinKeywordLength = 4;
    private const double MinKeywordShare = 0.25;
    private const int MinKeywordMatches = 2;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan ExtractTimeout = TimeSpan.FromSeconds(30);
    private static readonly string[] Allowed = [FileTypes.Pdf, FileTypes.Docx, FileTypes.Xlsx, FileTypes.Text];

    public async Task<Result<RelatedDocumentsDto>> Handle(FindRelatedByFileQuery request, CancellationToken ct)
    {
        ChatSession? session = null;
        if (request is { UserKey: not null, SessionId: { } sessionId })
        {
            // Phiên của người khác coi như không tồn tại.
            session = await sessions.GetByIdAsync(sessionId, ct);
            if (session is null || session.UserKey != request.UserKey) return Result<RelatedDocumentsDto>.Failure(ChatErrors.NotFound);
        }

        var mime = FileTypes.GetMimeType(request.FileName);
        if (mime is null || !Allowed.Contains(mime)) return Result<RelatedDocumentsDto>.Failure(UnsupportedType);
        if (request.Content.Length > MaxFileBytes) return Result<RelatedDocumentsDto>.Failure(TooLarge);

        var extractor = extractors.FirstOrDefault(e => e.CanHandle(mime));
        if (extractor is null) return Result<RelatedDocumentsDto>.Failure(UnsupportedType);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ExtractTimeout);
        var extracted = await extractor.ExtractAsync(request.Content, timeout.Token);
        if (!extracted.IsSuccess) return Result<RelatedDocumentsDto>.Failure(extracted.Error!);

        var text = string.Join('\n', extracted.Value!.Pages.Where(p => !p.NeedsOcr).Select(p => p.Text));
        var keywords = TopKeywords(text);
        if (keywords.Count == 0) return Result<RelatedDocumentsDto>.Failure(NoText);

        var question = request.Question?.Trim();
        if (question is { Length: > MaxQuestionLength }) question = question[..MaxQuestionLength];
        var query = string.Join(' ', new[] { question }.Concat(keywords).Where(s => !string.IsNullOrWhiteSpace(s)));

        var principals = PrincipalNormalizer.NormalizeAll(request.Principals);
        var hits = await search.SearchAsync(query, principals, request.Filter ?? SearchFilter.None,
            SearchPolicy.MaxResultWindow, ct);

        // Chỉ giữ đoạn khớp đủ nhiều từ khoá của file: đoạn chỉ chứa một từ chung hoặc chỉ "na ná nghĩa" là nhiễu.
        var minMatches = Math.Min(keywords.Count, Math.Max(MinKeywordMatches, (int)Math.Ceiling(keywords.Count * MinKeywordShare)));
        var plainKeywords = keywords.Select(TextNormalizer.RemoveDiacritics).ToList();
        var relevant = hits.Where(h =>
        {
            var plain = TextNormalizer.RemoveDiacritics(h.DocumentTitle + " " + h.Text).ToLowerInvariant();
            return plainKeywords.Count(k => plain.Contains(k, StringComparison.Ordinal)) >= minMatches;
        });

        // Mỗi tài liệu một dòng, lấy đoạn xếp cao nhất; thứ tự tài liệu theo đoạn tốt nhất.
        var items = relevant.GroupBy(h => h.DocumentId).Select(g => g.First()).Take(MaxDocuments)
            .Select(h => new SearchHitDto(h.ChunkId, h.DocumentId, h.DocumentTitle, h.PageNumber, h.Ordinal,
                h.Text.Length <= SnippetLength ? h.Text : h.Text[..SnippetLength] + "…", h.Score))
            .ToList();

        // Ghi tên và loại file, không ghi nội dung.
        await audit.RecordAsync(request.UserKey, AuditActions.SearchByFile, $"{request.FileName} ({mime})",
            items.Select(i => i.ChunkId), items.Select(i => i.DocumentId), ct);

        var sources = items.Select((i, n) =>
            new AskSourceDto(n + 1, i.DocumentId, i.DocumentTitle, i.PageNumber, i.Ordinal, i.ChunkId, i.Snippet)).ToList();
        var reply = BuildReply(request.FileName, keywords, sources);

        long? savedSessionId = null;
        if (request.UserKey is { } userKey)
            savedSessionId = await SaveToChatAsync(session, userKey, request, reply, sources);

        return Result<RelatedDocumentsDto>.Success(
            new RelatedDocumentsDto(request.FileName, keywords, items, savedSessionId, reply, sources));
    }

    /// <summary>Câu trả lời lưu trong chat; [n] là chỉ số nguồn để giao diện hiện thành liên kết mở tài liệu.</summary>
    private static string BuildReply(string fileName, IReadOnlyList<string> keywords, IReadOnlyList<AskSourceDto> sources)
    {
        var tail = $" Từ khoá dùng để tìm: {string.Join(", ", keywords)}.";
        return sources.Count == 0
            ? $"Không có tài liệu nào bạn được xem liên quan tới file «{fileName}».{tail}"
            : $"Có {sources.Count} tài liệu liên quan tới file «{fileName}»: {string.Join(' ', sources.Select(s => $"[{s.Index}]"))}.{tail}";
    }

    private async Task<long> SaveToChatAsync(ChatSession? session, string userKey, FindRelatedByFileQuery request,
        string reply, IReadOnlyList<AskSourceDto> sources)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (session is null)
        {
            session = new ChatSession { UserKey = userKey, Title = ChatTitle.FromQuestion($"📎 {request.FileName}"), LastActivityAt = now };
            await sessions.AddAsync(session, CancellationToken.None);
            await uow.SaveChangesAsync(CancellationToken.None);
        }

        var question = string.IsNullOrWhiteSpace(request.Question) ? "" : "\n" + request.Question.Trim();
        await messages.AddRangeAsync(
        [
            new ChatMessage { SessionId = session.Id, Role = ChatRole.User, Content = $"📎 {request.FileName}{question}", CreatedAt = now },
            new ChatMessage
            {
                SessionId = session.Id, Role = ChatRole.Assistant, Content = reply, CreatedAt = now,
                SourcesJson = sources.Count > 0 ? JsonSerializer.Serialize(sources, Json) : null
            }
        ], CancellationToken.None);
        session.LastActivityAt = now;
        sessions.Update(session);
        await uow.SaveChangesAsync(CancellationToken.None);
        return session.Id;
    }

    /// <summary>Từ khoá hay gặp nhất trong file (bỏ từ chung chung và từ quá ngắn) làm đại diện nội dung.</summary>
    private static List<string> TopKeywords(string text) =>
        TextNormalizer.WithoutGenericTerms(TextNormalizer.Tokenize(text))
            .Where(t => t.Length >= MinKeywordLength)
            .GroupBy(t => t).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Take(MaxKeywords).Select(g => g.Key).ToList();
}
