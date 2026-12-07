using Jellyfin.Plugin.DirectStream.Startup;
using Xunit;

namespace Jellyfin.Plugin.DirectStream.Tests.Startup;

public sealed class IndexHtmlPatcherTests
{
    [Fact]
    public void ApplyPatch_IsIdempotentAndCoexistsWithSeerrFin()
    {
        const string seerrFinPatchedHtml =
            "<html><head><link rel=\"stylesheet\" href=\"../SeerrFin/seerrfin-modal.css\" /></head>" +
            "<body><script defer src=\"../SeerrFin/seerrfin-modal.js\"></script></body></html>";

        var once = IndexHtmlPatcher.ApplyPatch(seerrFinPatchedHtml, "v=1.0.0.0&c=0");
        var twice = IndexHtmlPatcher.ApplyPatch(once, "v=1.0.0.0&c=0");

        Assert.Equal(once, twice);
        Assert.Contains("seerrfin-modal.js", once);
        Assert.Contains("directstream-boot.js", once);
        Assert.Contains("directstream-hub.js", once);
        Assert.Contains("directstream-seerrfin-bridge.js", once);
        Assert.Contains("hls.min.js", once);
    }

    [Fact]
    public void WebConfigPatcher_AddsStreamingMenuLinkIdempotentlyAndPreservesSeerrFin()
    {
        const string webConfig = """{"menuLinks":[{"name":"Movies","icon":"movie","url":"#/home?seerrfinTab=movies"}]}""";
        var once = WebConfigPatcher.ApplyPatch(webConfig, enableSidebarLink: true);
        var twice = WebConfigPatcher.ApplyPatch(once, enableSidebarLink: true);

        Assert.Equal(once, twice);
        Assert.Contains("#/home?seerrfinTab=movies", once);
        Assert.Contains("#/directstream", once);
    }
}
