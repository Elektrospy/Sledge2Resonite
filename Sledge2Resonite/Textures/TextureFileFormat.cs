namespace Sledge2Resonite.Textures;

/// <summary>The file format imported textures are saved in. Shown as a drop down in the mod settings.</summary>
internal enum TextureFileFormat
{
    /// <summary>Lossless, small files, slower to write. The engine default.</summary>
    Webp,

    /// <summary>Lossless, larger files, faster to write.</summary>
    Png,
}

internal static class TextureFileFormats
{
    /// <summary>The extension handed to the asset database. Undefined values fall back to the default, "webp".</summary>
    public static string Extension(TextureFileFormat format) => format == TextureFileFormat.Png ? "png" : "webp";
}
