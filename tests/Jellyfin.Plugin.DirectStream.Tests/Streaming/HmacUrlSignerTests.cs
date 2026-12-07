using Jellyfin.Plugin.DirectStream.Streaming;
using Xunit;

namespace Jellyfin.Plugin.DirectStream.Tests.Streaming;

public sealed class HmacUrlSignerTests
{
    [Fact]
    public void SignAndVerify_ValidToken_Succeeds()
    {
        var now = DateTimeOffset.UtcNow;
        var signer = new HmacUrlSigner(clock: () => now);

        var token = signer.SignUrl("sess-1", "https://cdn.example.com/seg01.ts", TimeSpan.FromMinutes(10));
        var ok = signer.TryVerifyUrl(token, "sess-1", out var target);

        Assert.True(ok);
        Assert.Equal("https://cdn.example.com/seg01.ts", target);
    }

    [Fact]
    public void TryVerifyUrl_WrongSessionOrTamperedOrExpired_Fails()
    {
        var now = DateTimeOffset.UtcNow;
        var signer = new HmacUrlSigner(clock: () => now);

        var token = signer.SignUrl("sess-1", "https://cdn.example.com/seg01.ts", TimeSpan.FromSeconds(30));

        Assert.False(signer.TryVerifyUrl(token, "sess-other", out _));
        Assert.False(signer.TryVerifyUrl(token + "x", "sess-1", out _));

        now = now.AddSeconds(60);
        Assert.False(signer.TryVerifyUrl(token, "sess-1", out _));
    }

    [Theory]
    [InlineData("http://127.0.0.1:8096/System/Info", false)]
    [InlineData("http://localhost:8786/api/remote/health/", false)]
    [InlineData("http://169.254.169.254/latest/meta-data/", false)]
    [InlineData("http://192.168.1.10/secret", false)]
    [InlineData("http://10.0.0.5/internal", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("https://vixcloud.co/playlist/123.m3u8", true)]
    public void SsrfGuard_RejectsPrivateAndLocalAddresses(string rawUrl, bool expectedSafe)
    {
        var uri = new Uri(rawUrl);
        Assert.Equal(expectedSafe, SsrfGuard.IsSafePublicHttpUri(uri));
    }
}
