using ResoniteModLoader;

namespace Sledge2Resonite;

/// <summary>
/// Typed, read-only access to the mod configuration.
/// </summary>
internal static class ModSettings
{
    public static int TextureRows => Get(Sledge2Resonite.TextureRowsKey);
    public static bool TintSpecular => Get(Sledge2Resonite.TintSpecularKey);
    public static bool GenerateFrameAtlas => Get(Sledge2Resonite.GenerateFrameAtlasKey);
    public static bool AutoConvertSSBump => Get(Sledge2Resonite.AutoConvertSSBumpKey);
    public static bool InvertNormalMapGreen => Get(Sledge2Resonite.InvertNormalMapGreenKey);
    public static bool ImportLutAsLinear => Get(Sledge2Resonite.ImportLutAsLinearKey);

    public static bool FlipTransformVertical => Get(Sledge2Resonite.FlipTransformVerticalKey);

    private static T Get<T>(ModConfigurationKey<T> key) => Sledge2Resonite.ModConfig.GetValue(key);
}
