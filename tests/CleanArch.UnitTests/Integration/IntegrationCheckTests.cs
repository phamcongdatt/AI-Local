using CleanArch.Application.Security;
using CleanArch.Application.UseCases.Integration;
using CleanArch.Domain.Entities;
using CleanArch.Infrastructure.Persistence;
using CleanArch.UnitTests.Support;
using CleanArch.WebAPI.Security;

namespace CleanArch.UnitTests.Integration;

public class IntegrationCheckTests : IDisposable
{
    private const string KeyId = "k1";
    private static readonly DateTime Now = new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);
    private readonly TestDb _db = new();

    public void Dispose() => _db.Dispose();

    private static long Ts(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();

    private static SignedIdentityVerifier Verifier() =>
        new(new Dictionary<string, string> { [KeyId] = "bi-mat-hmac-cua-he-thong-cu" }, TimeSpan.FromMinutes(5), new FixedTime(Now));

    [Fact]
    public void Diagnose_MissingHeaders() =>
        Assert.Equal(IntegrationErrorCodes.MissingCredentials, Verifier().Diagnose(KeyId, null, "nam", "sig"));

    [Fact]
    public void Diagnose_BadTimestampFormat() =>
        Assert.Equal(IntegrationErrorCodes.InvalidTimestamp, Verifier().Diagnose(KeyId, "hom-nay", "nam", "sig"));

    [Fact]
    public void Diagnose_ClockSkew_ReportedEvenForUnknownKeyId() =>
        Assert.Equal(IntegrationErrorCodes.TimestampSkew,
            Verifier().Diagnose("khong-ton-tai", Ts(Now.AddMinutes(-10)).ToString(), "nam", "sig"));

    [Fact]
    public void Diagnose_WrongKeyOrSignature_IsSameGenericCode_ForKnownAndUnknownKeyId()
    {
        var ts = Ts(Now).ToString();
        Assert.Equal(IntegrationErrorCodes.InvalidCredentials, Verifier().Diagnose(KeyId, ts, "nam", "sai"));
        Assert.Equal(IntegrationErrorCodes.InvalidCredentials, Verifier().Diagnose("khong-ton-tai", ts, "nam", "sai"));
    }

    [Fact]
    public void Problems_NeverMentionWhichKeyExists()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(IntegrationProblem.Signed(IntegrationErrorCodes.InvalidCredentials, Verifier()));
        Assert.DoesNotContain("tồn tại", json);
        Assert.Contains("invalid_credentials", json);
    }

    [Fact]
    public void WrongType_HintsConnectorPath_ForDocumentsApi() =>
        Assert.Contains("/api/connectors/{ConnectorId}/documents",
            System.Text.Json.JsonSerializer.Serialize(IntegrationProblem.WrongType("/api/documents")));

    [Fact]
    public async Task Status_ReportsMissingOriginsAndDocuments_AndRejectsUnknownTenant()
    {
        _db.Context.Tenants.Add(new Tenant { Id = 10, Code = "a", Name = "A" });
        _db.Context.SaveChanges();
        var db = _db.New();
        var handler = new GetIntegrationStatusQueryHandler(new EfRepository<Tenant>(db), new EfRepository<TenantEmbedOrigin>(db),
            new EfRepository<Document>(db), new FakeTenantContext(isSystem: true));

        var ok = await handler.Handle(new GetIntegrationStatusQuery(10), default);
        Assert.True(ok.IsSuccess);
        Assert.Equal("a", ok.Value!.TenantCode);
        Assert.Equal(2, ok.Value.Problems.Count);

        Assert.False((await handler.Handle(new GetIntegrationStatusQuery(999), default)).IsSuccess);
    }
}
