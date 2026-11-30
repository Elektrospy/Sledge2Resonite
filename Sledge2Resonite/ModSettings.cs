using ResoniteModLoader;

namespace Sledge2Resonite;

/// <summary>
/// Typed, read-only access to the mod configuration.
/// </summary>
internal static class ModSettings
{
    /// <summary>How many imported items are in a row of the grid a batch import is laid out in.</summary>
    public static int TextureRows => Get(Sledge2Resonite.TextureRowsKey);

    /// <summary>Distance in meters between the centres of two items of a batch grid.</summary>
    public static float ImportGridSpacing
    {
        get
        {
            float spacing = Get(Sledge2Resonite.ImportGridSpacingKey);
            return spacing > 0.01f ? spacing : 0.5f;
        }
    }

    public static bool TintSpecular => Get(Sledge2Resonite.TintSpecularKey);
    public static bool GenerateFrameAtlas => Get(Sledge2Resonite.GenerateFrameAtlasKey);
    public static bool AutoConvertSSBump => Get(Sledge2Resonite.AutoConvertSSBumpKey);
    public static bool InvertNormalMapGreen => Get(Sledge2Resonite.InvertNormalMapGreenKey);
    public static bool ImportLutAsLinear => Get(Sledge2Resonite.ImportLutAsLinearKey);

    public static bool FlipTransformVertical => Get(Sledge2Resonite.FlipTransformVerticalKey);

    /// <summary>The extension textures are saved with. Anything but "png" falls back to "webp", the engine default.</summary>
    public static string TextureSaveFormat =>
        string.Equals(Get(Sledge2Resonite.TextureSaveFormatKey)?.Trim(), "png", System.StringComparison.OrdinalIgnoreCase)
            ? "png"
            : "webp";

    private static T Get<T>(ModConfigurationKey<T> key) => Sledge2Resonite.ModConfig.GetValue(key);
}
