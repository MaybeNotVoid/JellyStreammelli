using System.Runtime.Loader;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace Jellyfin.Plugin.DirectStream.Startup;

/// <summary>
/// Registers DirectStream's index.html injection via the Jellyfin File Transformation plugin at startup.
/// Uses reflection over AssemblyLoadContext so there is no hard binary dependency.
/// </summary>
public sealed class FileTransformationRegistrar : IScheduledTask
{
    private static readonly Guid IndexHtmlTransformationId =
        Guid.Parse("e9b2c4d6-1a3f-48c0-8d2e-7f5a9b1c3e40");

    private readonly ILogger<FileTransformationRegistrar> _logger;

    public FileTransformationRegistrar(ILogger<FileTransformationRegistrar> logger)
    {
        _logger = logger;
    }

    public string Name => "DirectStream UI Registration";

    public string Key => "Jellyfin.Plugin.DirectStream.Startup";

    public string Description => "Registers DirectStream client assets with the File Transformation plugin.";

    public string Category => "Startup Services";

    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        try
        {
            var assembly = AssemblyLoadContext.All
                .SelectMany(ctx => ctx.Assemblies)
                .FirstOrDefault(a => a.FullName?.Contains(".FileTransformation", StringComparison.Ordinal) == true);

            if (assembly is null)
            {
                _logger.LogWarning(
                    "DirectStream: File Transformation plugin not detected. Backend API remains active, but Web UI scripts were not injected.");
                return Task.CompletedTask;
            }

            var pluginInterface = assembly.GetType("Jellyfin.Plugin.FileTransformation.PluginInterface");
            var registerMethod = pluginInterface?.GetMethod("RegisterTransformation");
            if (registerMethod is null)
            {
                _logger.LogWarning(
                    "DirectStream: File Transformation PluginInterface.RegisterTransformation method was not found.");
                return Task.CompletedTask;
            }

            var payload = new JObject
            {
                ["id"] = IndexHtmlTransformationId,
                ["fileNamePattern"] = "index.html",
                ["callbackAssembly"] = GetType().Assembly.FullName,
                ["callbackClass"] = typeof(IndexHtmlPatcher).FullName,
                ["callbackMethod"] = nameof(IndexHtmlPatcher.PatchIndexHtml)
            };

            registerMethod.Invoke(null, [payload]);
            _logger.LogInformation("DirectStream: registered index.html UI transformation successfully.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DirectStream: failed to register File Transformation patch. Jellyfin startup unaffected.");
        }

        return Task.CompletedTask;
    }

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger };
    }
}
