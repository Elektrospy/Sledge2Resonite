using System.Collections.Generic;
using System.Globalization;

namespace Sledge2Resonite.Valve;

/// <summary>
/// Reads the proxies that play the frames of an animated texture, and which texture each one animates.
/// Contains no engine types so it can be unit tested.
/// </summary>
/// <remarks>
/// <c>AnimatedTexture</c> and <c>MaterialModifyAnimated</c> use the same parameters: the texture variable
/// (<c>animatedTextureVar</c>, e.g. "$basetexture"), the variable that receives the frame number
/// (<c>animatedTextureFrameNumVar</c>, e.g. "$frame") and the speed (<c>animatedTextureFrameRate</c>, in
/// frames per second). Only the texture and the speed matter for an import: the frame number is what the
/// created animation drives.
/// </remarks>
internal static class AnimatedTextureProxies
{
    public const float DefaultFramerate = 30f;

    private static readonly HashSet<string> ProxyNames = new() { "animatedtexture", "materialmodifyanimated" };

    /// <summary>
    /// Returns the frame rate of every texture parameter an animation proxy plays, keyed by the lower case
    /// parameter name ("$basetexture"). Proxies without a texture variable are skipped.
    /// </summary>
    public static Dictionary<string, float> ParseFramerates(Vmt material)
    {
        var framerates = new Dictionary<string, float>();

        Kv1Block proxies = material.Data.GetBlock("proxies");
        if (proxies == null)
        {
            return framerates;
        }

        foreach (Kv1Entry proxy in proxies.Entries)
        {
            if (!proxy.IsBlock || !ProxyNames.Contains(proxy.Key))
            {
                continue;
            }

            proxy.Block.TryGetValue("animatedtexturevar", out string variable);
            proxy.Block.TryGetValue("animatedtextureframerate", out string framerateText);
            if (string.IsNullOrWhiteSpace(variable))
            {
                continue;
            }

            framerates[variable.Trim().ToLowerInvariant()] = ParseFramerate(framerateText);
        }

        return framerates;
    }

    private static float ParseFramerate(string text) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float framerate)
            ? framerate
            : DefaultFramerate;
}
