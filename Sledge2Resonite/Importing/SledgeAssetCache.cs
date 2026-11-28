using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using System;
using System.Collections.Generic;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Holds the VTF textures loaded during one import run, keyed by file name without extension (case-insensitive, like Source),
/// so material parsers can look up the textures a VMT references.
/// </summary>
internal static class SledgeAssetCache
{
    private static readonly Dictionary<string, VtfFile> LoadedTextures = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<TextureKey, Uri> SavedTextures = new();

    public static void Clear()
    {
        LoadedTextures.Clear();
        SavedTextures.Clear();
    }

    /// <summary>Converted textures that were already saved to the local database during this import.</summary>
    public static bool TryGetSavedTexture(TextureKey key, out Uri uri) => SavedTextures.TryGetValue(key, out uri);

    public static void AddSavedTexture(TextureKey key, Uri uri) => SavedTextures[key] = uri;

    public static void AddTexture(string name, VtfFile vtf) => LoadedTextures[name] = vtf;

    public static bool TryGetTexture(string name, out VtfFile vtf) => LoadedTextures.TryGetValue(name, out vtf);

    public static bool TryGetTextureByPath(string texturePath, out VtfFile vtf) =>
        LoadedTextures.TryGetValue(TexturePathResolver.GetTextureName(texturePath), out vtf);

    public static IEnumerable<string> TextureNames => LoadedTextures.Keys;
}
