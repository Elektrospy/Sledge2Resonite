using System.Linq;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// Resolves texture references found in VMT files.
/// </summary>
internal static class TexturePathResolver
{
    private const string MaterialsFolder = "\\materials\\";

    /// <summary>
    /// "models/props/lamp" -> "lamp". VTF files are cached by file name only.
    /// </summary>
    public static string GetTextureName(string texturePath) => texturePath.Split('/').Last();

    /// <summary>
    /// Builds the absolute .vtf path of a texture from the path of the VMT that references it.
    /// <code>
    /// texture (from vmt): models\props_blackmesa\lamppost03_grey_on
    /// material path:      C:\Steam\...\bms\materials\models\props_blackmesa\lamppost.vmt
    /// result:             C:\Steam\...\bms\materials\models\props_blackmesa\lamppost03_grey_on.vtf
    /// </code>
    /// Returns an empty string when the path cannot be resolved.
    /// </summary>
    public static string Resolve(string textureName, string materialPath)
    {
        if (string.IsNullOrEmpty(textureName) || string.IsNullOrEmpty(materialPath))
        {
            return string.Empty;
        }

        int materialsFolderIndex = materialPath.LastIndexOf(MaterialsFolder);
        if (materialsFolderIndex < 0)
        {
            ModLog.Error($"Material path does not contain '{MaterialsFolder}': {materialPath}");
            return string.Empty;
        }

        string materialsRoot = materialPath.Substring(0, materialsFolderIndex);
        string relativeTexturePath = textureName.Replace("/", "\\");
        return materialsRoot + MaterialsFolder + relativeTexturePath + ".vtf";
    }
}
