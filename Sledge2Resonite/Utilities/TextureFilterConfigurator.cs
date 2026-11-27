using Renderite.Shared;
using FrooxEngine;
using Sledge.Formats.Texture.Vtf;

namespace Sledge2Resonite.Utilities;

internal static class TextureFilterConfigurator
{
    private const int DefaultAnisotropicLevel = 8;

    /// <summary>
    /// Picks the filter mode that matches the sampling flags stored in the VTF header.
    /// </summary>
    public static void Apply(StaticTexture2D texture, VtfFile vtf)
    {
        if (vtf.HasImageFlag(VtfImageFlag.PointSample))
        {
            texture.FilterMode.Value = TextureFilterMode.Point;
        }
        else if (vtf.HasImageFlag(VtfImageFlag.Trilinear))
        {
            texture.FilterMode.Value = TextureFilterMode.Trilinear;
        }
        else
        {
            texture.FilterMode.Value = TextureFilterMode.Anisotropic;
            texture.AnisotropicLevel.Value = DefaultAnisotropicLevel;
        }
    }
}
