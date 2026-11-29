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
    public async Task ConvertAsync(Vmt material, string materialName, IImportProgress progress)
    {
        await ConvertCoreAsync(material, materialName, progress ?? NoImportProgress.Instance);

        // Only after a finished conversion: when it fails halfway, everything after that point is unread.
        ReportUnreadParameters(material, materialName);
    }

    /// <summary>
    /// Creates the Resonite material for <paramref name="material"/>, see <see cref="IMaterialConverter.ConvertAsync"/>.
    /// </summary>
    protected abstract Task ConvertCoreAsync(Vmt material, string materialName, IImportProgress progress);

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
