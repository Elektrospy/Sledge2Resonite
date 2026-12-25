using FrooxEngine;
using HarmonyLib;
using ResoniteModLoader;
using Sledge2Resonite.Importing;
using Sledge2Resonite.Patches;

namespace Sledge2Resonite;

public class Sledge2Resonite : ResoniteMod
{
    private const string ModVersion = "0.6.0";
    private const string HarmonyId = "net.Elektrospy.Sledge2Resonite";

    public override string Name => "Sledge2Resonite";
    public override string Author => "Elektrospy";
    public override string Version => ModVersion;
    public override string Link => "https://github.com/Elektrospy/Sledge2Resonite";

    internal static ModConfiguration ModConfig { get; private set; }

    // The key ids below are persisted in users' config files, so they must not be renamed,
    // even where they look odd (trailing spaces, inconsistent casing).

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<int> TextureRowsKey =
        new("textureRows", "Imported items per row in a batch import grid (0 for a square grid)", () => 5);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<float> ImportGridSpacingKey =
        new("importGridSpacing", "Smallest distance in meters between the centres of the items of a batch import grid (bigger items get the room they need)", () => 0.25f);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<int> PcfSystemLimitKey =
        new("pcfSystemLimit", "Most particle effects imported from one .pcf file (0 imports all of them)", () => 30);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> PcfImportDialogKey =
        new("pcfImportDialog", "Ask which effects to import when a .pcf file has several", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<string> PcfNameFilterKey =
        new("pcfNameFilter", "Import only particle systems whose name contains one of these words (separated by commas), empty imports every effect", () => string.Empty);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> TintSpecularKey =
        new("tintSpecular", "Tint Specular Textures on Import", () => false);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> DoubleSidedMaterialsKey =
        new("doubleSidedMaterials", "Use the double sided PBS material for every '$nocull' material. Alpha clipped ones always get it; for the others it is off because it was not checked for them", () => false);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> SearchSteamLibrariesKey =
        new("searchSteamLibraries", "When a texture is not found next to the dropped material, look in the Source games installed through Steam (all libraries)", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<string> SteamPathKey =
        new("steamPath", "A Steam folder or library folder to search besides the usual places (for a Steam installed somewhere else)", () => string.Empty);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<string> ContentSearchPathsKey =
        new("contentSearchPaths",
            "Extra folders and .vpk files to search for textures, separated by ';'. For exported materials that have no game folder " +
            "(with a gameinfo.txt) around them. A folder also adds the .vpk archives in it, a relative path starts at the dropped game folder",
            () => string.Empty);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> GenerateFrameAtlasKey =
        new("Generate frame atlas", "Auto generate atlas of multiframe textures", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> AutoConvertSSBumpKey =
        new("SSBump auto convert", "Auto convert SSBump to NormalMap", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> InvertNormalMapGreenKey =
        new("Invert normal map G ", "Invert the green color channel of normal maps", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ImportLutAsLinearKey =
        new("Import lUT as linear ", "Import *.raw LUTs with a linear color profile", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> FlipTransformVerticalKey =
        new("flipTransformVertical", "Mirror the vertical centre and translate of static texture transforms (Resonite V runs up)", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<Textures.TextureFileFormat> TextureSaveFormatKey =
        new("textureSaveFormat", "File format imported textures are saved in: Webp (lossless, small, slower) or Png", () => Textures.TextureFileFormat.Webp);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<Materials.AnimationMode> AnimatedTextureModeKey =
        new("animatedTextureMode", "How animated textures play: Auto (one texture per frame for surfaces, sprite sheet for unlit sprites), Atlas (always one sprite sheet, tiling surfaces then show neighbouring frames) or Frames (always one texture per frame)", () => Materials.AnimationMode.Auto);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<int> SkyUpQuarterTurnsKey =
        new("skyUpQuarterTurns", "Clockwise quarter turns of the top image when six sky files are imported as a cubemap (unconfirmed in game, fix here if the sky looks wrong)", () => Materials.SkyFaces.DefaultUpQuarterTurns);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<int> SkyDownQuarterTurnsKey =
        new("skyDownQuarterTurns", "Clockwise quarter turns of the bottom image when six sky files are imported as a cubemap", () => Materials.SkyFaces.DefaultDownQuarterTurns);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<float> SkyBrightnessKey =
        new("skyBrightness", "Multiplies the brightness of every imported sky (1 = as imported). Values above 1 are overdriven and show as bloom", () => 1f);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> SkyPreferHdrKey =
        new("skyPreferHdr", "Build a sky from its HDR textures (\"$hdrcompressedtexture\", \"$hdrbasetexture\") when all six faces have one, as a floating point cubemap. Otherwise the 8 bit textures are used", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> SkyLdrAs8BitKey =
        new("skyLdrAs8Bit", "Store a sky made from 8 bit textures as an 8 bit sRGB cubemap, like the engine's own cubemap import, instead of a half float one. Turn it off if the sky looks wrong", () => true);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<bool> ActivateImportedSkyKey =
        new("activateImportedSky", "Make an imported sky the skybox of the world right away", () => false);

    [AutoRegisterConfigKey]
    internal static readonly ModConfigurationKey<int> LogKeepDaysKey =
        new("logKeepDays", "How many previous days of log files (Sledge2Resonite-yyyy-MM-dd.log in the folder Sledge2Resonite_logs next to the mod DLL) are kept besides today's; older files are deleted when the mod starts. 0 keeps only today, a negative number never deletes", () => 7);

    public override void DefineConfiguration(ModConfigurationDefinitionBuilder builder)
    {
        builder
            .Version(new System.Version(ModVersion))
            .AutoSave(true);
    }

    public override void OnEngineInit()
    {
        ModConfig = GetConfiguration();
        ModLog.CleanUpOldFiles();

        // Register the extensions first, so they still work if patching fails below.
        Engine.Current.RunPostInit(() => ImportExtensionRegistrar.Register());

        try
        {
            UniversalImporterPatch.Apply(new Harmony(HarmonyId));
        }
        catch (System.Exception ex)
        {
            Error($"Failed to apply Harmony patches: {ex}");
        }
    }
}