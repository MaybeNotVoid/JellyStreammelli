using Jellyfin.Plugin.DirectStream.Configuration;

namespace Jellyfin.Plugin.DirectStream.Services;

/// <summary>
/// Abstraction over plugin configuration so services remain unit-testable without static plugin initialization.
/// </summary>
public interface IConfigurationProvider
{
    PluginConfiguration Current { get; }
}

public sealed class PluginConfigurationProvider : IConfigurationProvider
{
    public PluginConfiguration Current =>
        DirectStreamPlugin.Instance?.Configuration ?? new PluginConfiguration();
}
