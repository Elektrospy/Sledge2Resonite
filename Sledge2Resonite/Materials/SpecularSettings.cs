using Sledge2Resonite.Valve;
using System;

namespace Sledge2Resonite.Materials;

/// <summary>
/// The scalar specular parameters of a material (the specular maps are decided by <see cref="AlphaUsage"/>).
/// Source shaders disagree on which parameters feed the specular color, so every converter decides it from
/// the VMT and the importing code only follows the result. Contains no engine types so it can be unit tested.
/// </summary>
/// <remarks>
/// "$phongexponent" and "$phongexponenttexture" are not converted: the Resonite material has no
/// smoothness value besides the alpha channel of its specular map.
/// </remarks>
internal sealed record SpecularSettings
{
    /// <summary>No specular parameters, the material keeps its default.</summary>
    public static readonly SpecularSettings None = new();

    /// <summary>The specular color as RGB, null keeps the material default.</summary>
    public (float R, float G, float B)? Tint { get; init; }

    /// <summary>The rules of the envmap based shaders: "$envmaptint" is the specular color.</summary>
    public static SpecularSettings FromEnvmapRules(Vmt material) =>
        new() { Tint = ReadColor(material, "$envmaptint") };

    /// <summary>
    /// The rules of shaders with phong lighting. Without "$phong 1" they are the envmap rules. With it,
    /// "$phongtint" replaces "$envmaptint" as the specular color and "$phongboost" scales it.
    /// </summary>
    public static SpecularSettings FromPhongRules(Vmt material)
    {
        SpecularSettings envmap = FromEnvmapRules(material);
        if (!material.GetBool("$phong"))
        {
            return envmap;
        }

        (float R, float G, float B)? tint = ReadColor(material, "$phongtint") ?? envmap.Tint;
        float boost = Math.Max(0f, material.GetFloat("$phongboost", 1f));
        if (boost != 1f)
        {
            (float r, float g, float b) = tint ?? (1f, 1f, 1f);
            tint = (r * boost, g * boost, b * boost);
        }

        return new SpecularSettings { Tint = tint };
    }

    private static (float R, float G, float B)? ReadColor(Vmt material, string key)
    {
        float[] color = material.GetUnitVector(key, 3);
        return color == null ? null : (color[0], color[1], color[2]);
    }
}
