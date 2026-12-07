using System.Runtime.Loader;
using System.Text.Json;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DirectStream.Startup;

/// <summary>
/// Registers DirectStream's index.html and config.json injections via the Jellyfin File Transformation plugin.
/// Builds JObject payloads using File Transformation's own JObject type via reflection to avoid ALC conflicts.
/// </summary>
public sealed class FileTransformationRegistrar : IScheduledTask
{
    private static readonly Guid IndexHtmlTransformationId =
        Guid.Parse("e9b2c4d6-1a3f-48c0-8d2e-7f5a9b1c3e40");

    private static readonly Guid WebConfigTransformationId =
        Guid.Parse("f1c3d5e7-2b4a-49d1-9e3f-8a6b0c2d4f51");

    private readonly ILogger<FileTransformationRegistrar> _logger;

    public FileTransformationRegistrar(ILogger<FileTransformationRegistrar> logger)
    {
        _logger = logger;
    }

    public static bool IsRegistered { get; private set; }

    public static string LastStatus { get; private set; } = "Not yet executed";

    public string Name => "DirectStream UI Registration";

    public string Key => "Jellyfin.Plugin.DirectStream.Startup";

    public string Description => "Registers DirectStream client assets and sidebar menu link with File Transformation.";

    public string Category => "Startup Services";

    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        TryRegister(_logger);
        return Task.CompletedTask;
    }

    public static bool TryRegister(ILogger logger)
    {
        try
        {
            var assembly = AssemblyLoadContext.All
                .SelectMany(ctx => ctx.Assemblies)
                .FirstOrDefault(a => a.FullName?.Contains(".FileTransformation", StringComparison.Ordinal) == true);

            if (assembly is null)
            {
                IsRegistered = false;
                LastStatus = "File Transformation plugin not found";
                logger.LogWarning("DirectStream: {Status}", LastStatus);
                return false;
            }

            var pluginInterface = assembly.GetType("Jellyfin.Plugin.FileTransformation.PluginInterface");
            var registerMethod = pluginInterface?.GetMethod("RegisterTransformation");
            if (registerMethod is null)
            {
                IsRegistered = false;
                LastStatus = "File Transformation RegisterTransformation method not found";
                logger.LogWarning("DirectStream: {Status}", LastStatus);
                return false;
            }

            var parameters = registerMethod.GetParameters();
            if (parameters.Length != 1)
            {
                IsRegistered = false;
                LastStatus = $"Unexpected RegisterTransformation signature ({parameters.Length} params)";
                logger.LogWarning("DirectStream: {Status}", LastStatus);
                return false;
            }

            var paramType = parameters[0].ParameterType;
            var parseMethod = paramType.GetMethod("Parse", [typeof(string)]);
            if (parseMethod is null)
            {
                IsRegistered = false;
                LastStatus = $"Cannot parse payload into {paramType.FullName}";
                logger.LogWarning("DirectStream: {Status}", LastStatus);
                return false;
            }

            void RegisterOne(Guid id, string filePattern, Type callbackType, string methodName)
            {
                var payloadJson = JsonSerializer.Serialize(new
                {
                    id,
                    fileNamePattern = filePattern,
                    callbackAssembly = callbackType.Assembly.FullName,
                    callbackClass = callbackType.FullName,
                    callbackMethod = methodName
                });

                var payloadArg = parseMethod.Invoke(null, [payloadJson]);
                registerMethod.Invoke(null, [payloadArg]);
            }

            RegisterOne(IndexHtmlTransformationId, "index.html", typeof(IndexHtmlPatcher), nameof(IndexHtmlPatcher.PatchIndexHtml));
            RegisterOne(WebConfigTransformationId, "config.json", typeof(WebConfigPatcher), nameof(WebConfigPatcher.PatchWebConfig));

            IsRegistered = true;
            LastStatus = "Registered (index.html + config.json)";
            logger.LogInformation("DirectStream: registered index.html and config.json UI transformations successfully.");
            return true;
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException ?? ex;
            IsRegistered = false;
            LastStatus = $"{inner.GetType().Name}: {inner.Message}";
            logger.LogError(inner, "DirectStream: failed to register File Transformation patch. Jellyfin startup unaffected.");
            return false;
        }
    }

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger };
    }
}
