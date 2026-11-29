using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Holds the VTF textures loaded during one import run so material parsers can look up the textures a VMT references.
/// Textures read through the content manager are keyed by their path ("models/props/lamp"), so two textures with the same
/// file name in different folders stay apart. A texture dropped on its own has no folder, it is keyed by file name and
/// found by any reference that has no path match.
/// </summary>
internal static class SledgeAssetCache
{
    private static readonly Dictionary<string, VtfFile> LoadedTextures = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, VtfFile> LoadedByPath = new(StringComparer.Ordinal);

    // Saves are started in parallel, and a texture that two requests need is converted and saved once:
    // the second request waits for the task of the first. Lazy makes sure only one task is ever started per key.
    private static readonly ConcurrentDictionary<TextureKey, Lazy<Task<Uri>>> SavedTextures = new();

    public static void Clear()
    {
        LoadedTextures.Clear();
        LoadedByPath.Clear();
        SavedTextures.Clear();
    }

    /// <summary>
    /// The save of a converted texture: the one already started for <paramref name="key"/> during this import,
    /// or a new one from <paramref name="start"/>. Thread safe.
    /// </summary>
    public static Task<Uri> GetOrStartSave(TextureKey key, Func<Task<Uri>> start) =>
        SavedTextures.GetOrAdd(key, _ => new Lazy<Task<Uri>>(start)).Value;

    public static void AddTexture(string name, VtfFile vtf) => LoadedTextures[name] = vtf;

    public static bool TryGetTexture(string name, out VtfFile vtf) => LoadedTextures.TryGetValue(name, out vtf);

    /// <summary>Remembers a texture read from the game content under the path a VMT refers to it by.</summary>
    public static void AddTextureByPath(string texturePath, VtfFile vtf) =>
        LoadedByPath[TexturePathResolver.GetTextureKey(texturePath)] = vtf;

    /// <summary>Only textures read from the game content, not the ones dropped on their own.</summary>
    public static bool TryGetContentTexture(string texturePath, out VtfFile vtf) =>
        LoadedByPath.TryGetValue(TexturePathResolver.GetTextureKey(texturePath), out vtf);

    public static bool TryGetTextureByPath(string texturePath, out VtfFile vtf) =>
        TryGetContentTexture(texturePath, out vtf)
        || LoadedTextures.TryGetValue(TexturePathResolver.GetTextureName(texturePath), out vtf);

    public static IEnumerable<string> TextureNames => LoadedByPath.Keys.Concat(LoadedTextures.Keys);
}
