using CleanArch.Application.Security;
using CleanArch.UnitTests.Support;

namespace CleanArch.UnitTests.Security;

public class SignedIdentityVerifierTests
{
    private const string KeyId = "legacy1";
    private const string Secret = "bi-mat-hmac-cua-he-thong-cu";
    private static readonly DateTime Now = new(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);

    private static long Ts(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();

    private static SignedIdentityVerifier Verifier(DateTime? now = null) =>
        new(new Dictionary<string, string> { [KeyId] = Secret }, TimeSpan.FromMinutes(5), new FixedTime(now ?? Now));

    private static string Sig(long ts, string user, string principals, string secret = Secret) =>
        SignedIdentityVerifier.Sign(secret, ts, user, principals);

    [Fact]
    public void ValidSignature_ReturnsNormalizedIdentity_IncludingUserPrincipal()
    {
        var ts = Ts(Now);
        var r = Verifier().Verify(KeyId, ts.ToString(), "Nam", "Group:Ke-Toan, role:all-staff", Sig(ts, "Nam", "Group:Ke-Toan, role:all-staff"));

        Assert.True(r.IsSuccess);
        Assert.Equal("nam", r.Value!.UserKey);
        Assert.Equal(["user:nam", "group:ke-toan", "role:all-staff"], r.Value.Principals);
    }

    [Fact]
    public void T12_WrongSignature_IsRejected()
    {
        var ts = Ts(Now);
        var r = Verifier().Verify(KeyId, ts.ToString(), "nam", "group:ke-toan", Sig(ts, "nam", "group:ke-toan", secret: "sai-secret-sai-secret"));

        Assert.False(r.IsSuccess);
    }

    [Fact]
    public void TamperedPrincipals_AreRejected_SoClientCannotEscalate()
    {
        var ts = Ts(Now);
        var signedForKinhDoanh = Sig(ts, "nam", "group:kinh-doanh");

        Assert.False(Verifier().Verify(KeyId, ts.ToString(), "nam", "group:kinh-doanh,role:giam-doc", signedForKinhDoanh).IsSuccess);
        Assert.False(Verifier().Verify(KeyId, ts.ToString(), "admin", "group:kinh-doanh", signedForKinhDoanh).IsSuccess);
    }

    [Fact]
    public void ReplayedOldRequest_IsRejected()
    {
        var old = Ts(Now.AddMinutes(-10));

        Assert.False(Verifier().Verify(KeyId, old.ToString(), "nam", "", Sig(old, "nam", "")).IsSuccess);
        var future = Ts(Now.AddMinutes(10));
        Assert.False(Verifier().Verify(KeyId, future.ToString(), "nam", "", Sig(future, "nam", "")).IsSuccess);
    }

    [Theory]
    [InlineData(null, "1", "nam", "x")]
    [InlineData("khong-ton-tai", "1", "nam", "x")]
    [InlineData(KeyId, "khong-phai-so", "nam", "x")]
    [InlineData(KeyId, "1", null, "x")]
    [InlineData(KeyId, "1", "nam", null)]
    public void MissingOrUnknownFields_AreRejected(string? keyId, string? ts, string? user, string? sig) =>
        Assert.False(Verifier().Verify(keyId, ts, user, "", sig).IsSuccess);

    [Fact]
    public void InvalidPrincipalFormat_EvenWithValidSignature_IsRejected()
    {
        var ts = Ts(Now);
        Assert.False(Verifier().Verify(KeyId, ts.ToString(), "nam", "ke-toan", Sig(ts, "nam", "ke-toan")).IsSuccess);
    }

    [Fact]
    public void ErrorMessage_DoesNotRevealWhyItFailed()
    {
        var ts = Ts(Now);
        var wrongSig = Verifier().Verify(KeyId, ts.ToString(), "nam", "", "00").Error;
        var unknownKey = Verifier().Verify("x", ts.ToString(), "nam", "", "00").Error;

        Assert.Equal(wrongSig, unknownKey);
    }
}
