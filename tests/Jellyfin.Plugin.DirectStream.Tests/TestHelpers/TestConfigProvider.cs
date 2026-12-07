using Jellyfin.Plugin.DirectStream.Configuration;
using Jellyfin.Plugin.DirectStream.Services;

namespace Jellyfin.Plugin.DirectStream.Tests.TestHelpers;

internal sealed class TestConfigProvider : IConfigurationProvider
{
    public TestConfigProvider(PluginConfiguration? config = null)
    {
        Current = config ?? new PluginConfiguration();
        Current.Normalize();
    }

    public PluginConfiguration Current { get; }
}
