using System;

namespace Sledge2Resonite.Materials;

/// <summary>How the frames of an animated texture are played.</summary>
internal enum AnimationMode
{
    /// <summary>Frames for surfaces (lit materials, water, refract), the sprite sheet for unlit sprites.</summary>
    Auto,

    /// <summary>One sprite sheet; the animator shifts the scale and offset of the material to show one cell.</summary>
    Atlas,

    /// <summary>One texture per frame; a multiplexer swaps the texture of the material.</summary>
    Frames,
}

/// <summary>
/// Chooses between the two ways to play an animated texture. The sprite sheet shows one cell by shrinking the
/// texture scale, so a surface that tiles (UVs past 0 to 1, a big water plane) runs into the neighbouring cells and
/// shows other frames and the empty cells. Separate textures per frame tile like any texture, so surfaces use them.
/// Sprites and particles do not tile and keep the cheaper sprite sheet. Contains no engine types so it can be tested.
/// </summary>
internal static class AnimationModes
{
    /// <summary>Reads the setting ("auto", "atlas" or "frames", any case). Anything else is <see cref="AnimationMode.Auto"/>.</summary>
    public static AnimationMode Parse(string setting) =>
        Enum.TryParse(setting?.Trim(), ignoreCase: true, out AnimationMode mode) && Enum.IsDefined(mode)
            ? mode
            : AnimationMode.Auto;

    /// <summary>
    /// Whether a material plays its animation as one texture per frame. <paramref name="isSurface"/> is true for the
    /// shaders that cover geometry (lit, water, refract) and false for the unlit family (sprites, particles).
    /// </summary>
    public static bool UseFrames(AnimationMode mode, bool isSurface) => mode switch
    {
        AnimationMode.Frames => true,
        AnimationMode.Atlas => false,
        _ => isSurface,
    };
}
