using ResoniteModLoader;

namespace Sledge2Resonite;

/// <summary>
/// Typed, read-only access to the mod configuration.
/// </summary>
internal static class ModSettings
{
    /// <summary>How many imported items are in a row of the grid a batch import is laid out in.</summary>
    public static int TextureRows => Get(Sledge2Resonite.TextureRowsKey);

    /// <summary>Smallest distance in meters between the centres of two items of a batch grid; an item bigger than that gets a bigger cell.</summary>
    public static float ImportGridSpacing
    {
        get
        {
            float spacing = Get(Sledge2Resonite.ImportGridSpacingKey);
            return spacing > 0.01f ? spacing : 0.25f;
        }
    }

    /// <summary>Ask which effects to import when a .pcf file has several.</summary>
    public static bool PcfImportDialog => Get(Sledge2Resonite.PcfImportDialogKey);

    /// <summary>The most particle effects imported from one .pcf file (0 or less: all of them).</summary>
    public static int PcfSystemLimit => Get(Sledge2Resonite.PcfSystemLimitKey);

    /// <summary>Names or parts of names (comma separated) of the particle systems to import; empty imports every effect.</summary>
    public static string PcfNameFilter => Get(Sledge2Resonite.PcfNameFilterKey) ?? string.Empty;

    /// <summary>Extra folders and archives to search for textures, see <see cref="Content.GameInfo.SplitLocations"/>.</summary>
    public static string ContentSearchPaths => Get(Sledge2Resonite.ContentSearchPathsKey) ?? string.Empty;

    /// <summary>"$nocull" gives the double sided PBS material for every material, not only alpha clipped ones (those always get it). Off by default: other kinds have not been checked.</summary>
    public static bool DoubleSidedMaterials => Get(Sledge2Resonite.DoubleSidedMaterialsKey);

    /// <summary>Look in the Steam games as the last place for textures.</summary>
    public static bool SearchSteamLibraries => Get(Sledge2Resonite.SearchSteamLibrariesKey);

    public static string SteamPath => Get(Sledge2Resonite.SteamPathKey) ?? string.Empty;

    public static bool TintSpecular => Get(Sledge2Resonite.TintSpecularKey);
    public static bool GenerateFrameAtlas => Get(Sledge2Resonite.GenerateFrameAtlasKey);
    public static bool AutoConvertSSBump => Get(Sledge2Resonite.AutoConvertSSBumpKey);
    public static bool InvertNormalMapGreen => Get(Sledge2Resonite.InvertNormalMapGreenKey);
    public static bool ImportLutAsLinear => Get(Sledge2Resonite.ImportLutAsLinearKey);

    /// <summary>Auto, Atlas or Frames (a drop down in the settings), see <see cref="Materials.AnimationModes"/>.</summary>
    public static Materials.AnimationMode AnimatedTextureMode => Get(Sledge2Resonite.AnimatedTextureModeKey);

    public static bool FlipTransformVertical => Get(Sledge2Resonite.FlipTransformVerticalKey);

    /// <summary>Clockwise quarter turns of the top image of an imported sky.</summary>
    public static int SkyUpQuarterTurns => Get(Sledge2Resonite.SkyUpQuarterTurnsKey);

    /// <summary>Clockwise quarter turns of the bottom image of an imported sky.</summary>
    public static int SkyDownQuarterTurns => Get(Sledge2Resonite.SkyDownQuarterTurnsKey);

    /// <summary>Multiplies the tint of an imported sky.</summary>
    public static float SkyBrightness => Get(Sledge2Resonite.SkyBrightnessKey);

    /// <summary>Skies are built from their HDR textures when every face has one.</summary>
    public static bool SkyPreferHdr => Get(Sledge2Resonite.SkyPreferHdrKey);

    /// <summary>An 8 bit sky is stored as an 8 bit sRGB cubemap (like the engine's own cubemap import) instead of half floats.</summary>
    public static bool SkyLdrAs8Bit => Get(Sledge2Resonite.SkyLdrAs8BitKey);

    /// <summary>An imported sky becomes the skybox of the world at once.</summary>
    public static bool ActivateImportedSky => Get(Sledge2Resonite.ActivateImportedSkyKey);

    /// <summary>The extension textures are saved with, "webp" or "png".</summary>
    public static string TextureSaveFormat =>
        Textures.TextureFileFormats.Extension(Get(Sledge2Resonite.TextureSaveFormatKey));

    /// <summary>
    /// How many previous days of log files are kept besides today's (default 7, 0 keeps only today, a negative number never deletes).
    /// 7 while the configuration is not available yet.
    /// </summary>
    public static int LogKeepDays => Sledge2Resonite.ModConfig == null ? 7 : Get(Sledge2Resonite.LogKeepDaysKey);

    private static T Get<T>(ModConfigurationKey<T> key) => Sledge2Resonite.ModConfig.GetValue(key);
}
