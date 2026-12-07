using Jellyfin.Plugin.DirectStream.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.DirectStream;

/// <summary>
/// Main entry point for the DirectStream Jellyfin 12.4 plugin.
/// </summary>
public class DirectStreamPlugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static readonly Guid PluginId = Guid.Parse("d3f1a8c4-5e2b-4a91-9c7e-2b8a4f6d1e90");

    public DirectStreamPlugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        Configuration.Normalize();
    }

    public static DirectStreamPlugin? Instance { get; private set; }

    public override Guid Id => PluginId;

    public override string Name => "DirectStream";

    public override string Description =>
        "Stream movies and TV series in Jellyfin Web using VibraVid Remote API with SeerrFin modal and search row integration.";

    public IEnumerable<PluginPageInfo> GetPages()
    {
        var ns = GetType().Namespace;
        yield return new PluginPageInfo
        {
            Name = Name,
            DisplayName = "DirectStream",
            EmbeddedResourcePath = $"{ns}.Configuration.config.html",
            EnableInMainMenu = true,
            MenuIcon = "play_circle"
        };
        yield return new PluginPageInfo
        {
            Name = $"{Name}ConfigJs",
            EmbeddedResourcePath = $"{ns}.Configuration.config.js"
        };
    }

    public override void UpdateConfiguration(BasePluginConfiguration configuration)
    {
        if (configuration is PluginConfiguration typed)
        {
            typed.Normalize();
            typed.CacheBustCounter++;
        }

        base.UpdateConfiguration(configuration);
    }
}
