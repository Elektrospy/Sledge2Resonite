using Sledge2Resonite.Valve;

namespace Sledge2Resonite.Materials;

/// <summary>How an unlit material is blended with what is behind it.</summary>
internal enum UnlitBlend
{
    Opaque,
    Cutout,
    Alpha,
    Additive,
    Multiply,
}

/// <summary>
/// What an unlit Source shader (UnlitGeneric, Modulate, Sprite ...) asks for, resolved from its VMT.
/// Contains no engine types so it can be unit tested.
/// </summary>
internal sealed record UnlitSettings
{
    public UnlitBlend Blend { get; init; }

    /// <summary>Alpha test cutoff, null when the material has none or does not give one.</summary>
    public float? AlphaCutoff { get; init; }

    /// <summary>"$color" (red, green, blue) in the 0-1 range, white when not given.</summary>
    public float[] TintRgb { get; init; } = { 1f, 1f, 1f };

    /// <summary>"$alpha", only used while the material blends, since Source ignores it otherwise.</summary>
    public float TintAlpha { get; init; } = 1f;

    /// <summary>"$nocull": both sides are drawn.</summary>
    public bool DoubleSided { get; init; }

    /// <summary>"$vertexcolor": the color of the mesh vertices tints the material.</summary>
    public bool UseVertexColors { get; init; }

    /// <summary>
    /// Reads the settings. <paramref name="forcedBlend"/> is for shaders that always blend one way regardless of
    /// the parameters (Modulate always multiplies). Otherwise "$additive" wins over "$translucent", which wins
    /// over "$alphatest", as in the Source shaders.
    /// </summary>
    public static UnlitSettings FromVmt(Vmt material, UnlitBlend? forcedBlend = null)
    {
        AlphaUsage opacity = AlphaUsage.ReadOpacity(material);
        bool additive = material.GetBool("$additive");

        // SpriteCard, the particle shader, always blends and always takes the colour of the particle, with or without the flags.
        bool spriteCard = material.Shader == "spritecard";

        UnlitBlend blend;
        if (forcedBlend.HasValue)
        {
            blend = forcedBlend.Value;
        }
        else if (additive)
        {
            blend = UnlitBlend.Additive;
        }
        else if (opacity.Translucent)
        {
            blend = UnlitBlend.Alpha;
        }
        else if (opacity.AlphaTest)
        {
            blend = UnlitBlend.Cutout;
        }
        else if (spriteCard)
        {
            blend = UnlitBlend.Alpha;
        }
        else
        {
            blend = UnlitBlend.Opaque;
        }

        float[] tint = material.GetUnitVector("$color", 3) ?? new[] { 1f, 1f, 1f };
        bool blends = blend is UnlitBlend.Alpha or UnlitBlend.Additive or UnlitBlend.Multiply;
        float alpha = blends ? System.Math.Clamp(material.GetFloat("$alpha", 1f), 0f, 1f) : 1f;

        return new UnlitSettings
        {
            Blend = blend,
            AlphaCutoff = blend == UnlitBlend.Cutout ? opacity.AlphaTestReference : null,
            TintRgb = tint,
            TintAlpha = alpha,
            DoubleSided = material.GetBool("$nocull"),
            UseVertexColors = spriteCard || material.GetBool("$vertexcolor"),
        };
    }
}
