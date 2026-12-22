using Sledge2Resonite.Importing;
using Sledge2Resonite.Valve;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Base of the converters. It runs the conversion and then logs the parameters nothing consumed
/// (see <see cref="UnreadParameterReport"/>), so every shader gets the report without repeating it.
/// What a shader reads is described by the engine-free settings groups (<see cref="AlphaUsage"/>,
/// <see cref="SpecularSettings"/>, <see cref="PbsSettings"/>, <see cref="UnlitSettings"/>), which a converter
/// composes in <see cref="ConvertCoreAsync"/> and which only read the VMT through its typed getters.
/// </summary>
internal abstract class SourceMaterialConverter : IMaterialConverter
{
    public async Task ConvertAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination = null)
    {
        ApplyProxies(material, materialName);
        await ConvertCoreAsync(material, materialName, progress ?? NoImportProgress.Instance, destination);

        // Only after a finished conversion: when it fails halfway, everything after that point is unread.
        ReportUnreadParameters(material, materialName);
    }

    /// <summary>
    /// Creates the Resonite material for <paramref name="material"/>, see <see cref="IMaterialConverter.ConvertAsync"/>.
    /// </summary>
    protected abstract Task ConvertCoreAsync(Vmt material, string materialName, IImportProgress progress, IMaterialDestination destination);

    /// <summary>
    /// Folds the proxies that give a constant into the parameters before the conversion reads them, and logs the
    /// ones that cannot be applied (see <see cref="ProxyFolder"/>).
    /// </summary>
    private static void ApplyProxies(Vmt material, string materialName)
    {
        ProxyReport report = ProxyFolder.Apply(material);
        foreach (string line in report.Folded)
        {
            ModLog.Debug($"Material '{materialName}': {line}");
        }

        foreach (string line in report.Unsupported)
        {
            ModLog.Info($"Material '{materialName}': {line}");
        }
    }

    /// <summary>Logs the unread parameters. Overridable so tests can observe it.</summary>
    protected virtual void ReportUnreadParameters(Vmt material, string materialName)
    {
        string report = UnreadParameterReport.Describe(material, materialName);
        if (report != null)
        {
            ModLog.Info(report);
        }
    }
}
