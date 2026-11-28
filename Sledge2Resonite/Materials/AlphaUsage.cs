using Sledge2Resonite.Valve;

namespace Sledge2Resonite.Materials;

/// <summary>
/// What a material uses alpha for: its own opacity ($alphatest, $translucent) and whether the alpha channel
/// of the base texture or the normal map carries a specular mask. Source shaders disagree on which
/// parameters switch this on, so every converter decides it from the VMT and the importing code only
/// follows the result. Contains no engine types so it can be unit tested.
/// </summary>
internal sealed record AlphaUsage
{
    /// <summary>No alpha handling at all, an opaque material.</summary>
    public static readonly AlphaUsage None = new();

    /// <summary>"$alphatest": pixels below the reference are cut out.</summary>
    public bool AlphaTest { get; init; }

    /// <summary>"$alphatestreference": the cutoff, null when the VMT does not give a usable one.</summary>
    public float? AlphaTestReference { get; init; }

    /// <summary>"$translucent": the alpha channel blends the material with what is behind it.</summary>
    public bool Translucent { get; init; }

    /// <summary>The alpha channel of the base texture is the specular mask.</summary>
    public bool BaseAlphaIsSpecularMask { get; init; }

    /// <summary>The alpha channel of the normal map is the specular mask.</summary>
    public bool NormalAlphaIsSpecularMask { get; init; }

    /// <summary>
    /// The rules of the envmap based shaders: "$basealphaenvmapmask" and "$normalmapalphaenvmapmask"
    /// (plus its common typo "$normalalphaenvmapmask") select the specular mask channel.
    /// </summary>
    public static AlphaUsage FromEnvmapMaskRules(Vmt material) =>
        ReadOpacity(material) with
        {
            BaseAlphaIsSpecularMask = material.GetBool("$basealphaenvmapmask"),
            // Non short-circuiting on purpose, so both keys count as read.
            NormalAlphaIsSpecularMask = material.GetBool("$normalmapalphaenvmapmask")
                                        | material.GetBool("$normalalphaenvmapmask"),
        };

    /// <summary>
    /// The rules of shaders with phong lighting: the envmap rules, plus the phong mask. With "$phong 1" the
    /// base texture alpha is the mask when "$basemapalphaphongmask" says so, and otherwise the alpha of the
    /// normal map is, which is the Source default for a bump mapped material.
    /// </summary>
    public static AlphaUsage FromPhongRules(Vmt material)
    {
        AlphaUsage envmap = FromEnvmapMaskRules(material);
        if (!material.GetBool("$phong"))
        {
            return envmap;
        }

        bool baseAlphaMask = material.GetBool("$basemapalphaphongmask");
        bool hasNormalMap = material.Has("$bumpmap") || material.Has("$normalmap");
        bool baseAlphaTaken = baseAlphaMask || envmap.BaseAlphaIsSpecularMask;

        return envmap with
        {
            BaseAlphaIsSpecularMask = baseAlphaTaken,
            NormalAlphaIsSpecularMask = envmap.NormalAlphaIsSpecularMask || (!baseAlphaTaken && hasNormalMap),
        };
    }

    /// <summary>Reads the opacity parameters shared by all shaders, leaving the specular mask flags off.</summary>
    public static AlphaUsage ReadOpacity(Vmt material)
    {
        bool alphaTest = material.GetBool("$alphatest");

        // Only meaningful with $alphatest, and NaN marks "not given or unparsable".
        float reference = alphaTest ? material.GetFloat("$alphatestreference", float.NaN) : float.NaN;

        return new AlphaUsage
        {
            AlphaTest = alphaTest,
            AlphaTestReference = float.IsNaN(reference) ? null : reference,
            Translucent = material.GetBool("$translucent"),
        };
    }
}
