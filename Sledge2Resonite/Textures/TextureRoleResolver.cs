using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Utilities;

namespace Sledge2Resonite.Textures;

/// <summary>
/// Decides which <see cref="TextureRole"/> a texture has when the VMT does not say it directly.
/// </summary>
internal static class TextureRoleResolver
{
    /// <summary>
    /// Role of a texture referenced as normal map ($normalmap, $bumpmap). It is an SSBump when the VMT says
    /// so ($ssbump 1), or when the VTF is flagged as one and named like one. Conversion can be switched off
    /// in the settings, in which case it is treated as a plain normal map.
    /// </summary>
    public static TextureRole ForNormalMap(string textureName, VtfFile vtf, bool vmtMarksSsBump)
    {
        bool isSsBump = vmtMarksSsBump || LooksLikeSsBump(textureName, vtf);
        return isSsBump && ModSettings.AutoConvertSSBump ? TextureRole.SsBump : TextureRole.Normal;
    }

    /// <summary>
    /// Role of a texture imported on its own, where no material tells what it is for. Only textures that
    /// are clearly normal maps get the data treatment, everything else is color.
    /// </summary>
    public static TextureRole ForStandaloneTexture(string textureName, VtfFile vtf)
    {
        if (ModSettings.AutoConvertSSBump && LooksLikeSsBump(textureName, vtf))
        {
            return TextureRole.SsBump;
        }

        string lowerName = textureName.ToLowerInvariant();
        bool looksLikeNormalMap = vtf.HasImageFlag(VtfImageFlag.Normal)
            && (lowerName.Contains("_normal") || lowerName.Contains("_bump"));

        return looksLikeNormalMap ? TextureRole.Normal : TextureRole.Albedo;
    }

    private static bool LooksLikeSsBump(string textureName, VtfFile vtf)
    {
        string lowerName = textureName.ToLowerInvariant();
        return vtf.HasImageFlag(VtfImageFlag.SsBump)
            && (lowerName.Contains("_ssbump") || lowerName.Contains("_bump"));
    }
}
