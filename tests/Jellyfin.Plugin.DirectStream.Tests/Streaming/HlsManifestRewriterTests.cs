using Jellyfin.Plugin.DirectStream.Streaming;
using Xunit;

namespace Jellyfin.Plugin.DirectStream.Tests.Streaming;

public sealed class HlsManifestRewriterTests
{
    [Fact]
    public void Rewrite_TransformsVariantsAudioSubtitlesKeysAndSegmentsIntoSignedUrls()
    {
        var signer = new HmacUrlSigner();
        var rewriter = new HlsManifestRewriter(signer);
        var baseUri = new Uri("https://cdn.example.com/hls/movie/master.m3u8");

        const string manifest = """
            #EXTM3U
            #EXT-X-KEY:METHOD=AES-128,URI="keys/enc.key"
            #EXT-X-MAP:URI="init.mp4"
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="aud",NAME="Italiano",URI="audio/ita.m3u8"
            #EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="sub",NAME="Italiano",URI="https://subs.example.com/it.m3u8"
            #EXT-X-STREAM-INF:BANDWIDTH=3500000,RESOLUTION=1920x1080
            video/1080p.m3u8
            """;

        var output = rewriter.Rewrite(manifest, baseUri, "sess-42", "asset", TimeSpan.FromMinutes(30));

        Assert.DoesNotContain("keys/enc.key", output);
        Assert.DoesNotContain("video/1080p.m3u8", output);
        Assert.DoesNotContain("https://subs.example.com/it.m3u8", output);
        Assert.Contains("URI=\"asset?t=", output);
        Assert.Contains("asset?t=", output);

        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var lastLine = lines[^1];
        Assert.StartsWith("asset?t=", lastLine);

        var token = Uri.UnescapeDataString(lastLine["asset?t=".Length..]);
        Assert.True(signer.TryVerifyUrl(token, "sess-42", out var resolved));
        Assert.Equal("https://cdn.example.com/hls/movie/video/1080p.m3u8", resolved);
    }
}
