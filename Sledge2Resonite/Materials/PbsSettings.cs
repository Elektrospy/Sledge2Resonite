using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Everything the PBS specular conversion reads from a VMT, resolved through the typed <see cref="Vmt"/>
/// getters so that <see cref="Vmt.UnreadKeys"/> only lists what the conversion really ignores. It combines
/// the groups every Source shader shares: opacity and specular masks (<see cref="Alpha"/>), the envmap or
/// phong specular color (<see cref="Specular"/>), and the detail, bump, emission, height and color
/// parameters below. Contains no engine types so it can be unit tested.
/// </summary>
internal sealed record PbsSettings
{
    /// <summary>Parameters that name a texture and become a map of the material.</summary>
    public static readonly string[] TextureKeys =
    {
        "$basetexture", "$detail", "$normalmap", "$bumpmap", "$normalmap2", "$heightmap", "$specmap_texture",
    };

    private static readonly HashSet<string> TextureKeySet = new(TextureKeys);

    public AlphaUsage Alpha { get; init; } = AlphaUsage.None;

    public SpecularSettings Specular { get; init; } = SpecularSettings.None;

    /// <summary>
    /// The texture parameters the VMT has, in file order (when two feed the same map the later one wins),
    /// with their trimmed paths. Parameters without a path are left out.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, string>> Textures { get; init; } = Array.Empty<KeyValuePair<string, string>>();

    /// <summary>"$basetexture", null when there is none.</summary>
    public string BaseTexture { get; init; }

    /// <summary>The specular mask texture: "$envmapmask", otherwise "$specmap_texture". Null when there is none.</summary>
    public string SpecularMask { get; init; }

    /// <summary>"$ssbump": the normal maps are self shadowed bump maps.</summary>
    public bool SsBump { get; init; }

    /// <summary>"$color" as RGB in the 0-1 range, null keeps the material default.</summary>
    public float[] AlbedoColor { get; init; }

    /// <summary>"$detailscale" for both axes (a single value is used for both), null keeps the default.</summary>
    public float[] DetailScale { get; init; }

    /// <summary>How the "$detail" texture is used (<see cref="DetailBlend"/>), null when the material has none.</summary>
    public DetailPlan Detail { get; init; }

    /// <summary>"$selfillum": the material glows.</summary>
    public bool Emission { get; init; }

    /// <summary>"$selfillumtint" as RGB, null when missing or unusable (the glow is then untinted white).</summary>
    public float[] EmissionTint { get; init; }

    /// <summary>"$pomscale", the height of the height map. Null when not given.</summary>
    public float? HeightScale { get; init; }

    /// <summary>"$nocull": both sides of the surface are drawn.</summary>
    public bool DoubleSided { get; init; }

    /// <summary>
    /// The material needs a detail texture, a detail normal map or a height map. Only the single sided PBS materials
    /// of the engine have those slots, the double sided ones do not.
    /// </summary>
    public bool NeedsDetailOrHeight
    {
        get
        {
            foreach (KeyValuePair<string, string> texture in Textures)
            {
                if (texture.Key is "$detail" or "$normalmap2" or "$heightmap")
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Whether the conversion uses the double sided PBS material: the VMT asks for it and nothing it needs is
    /// missing from that material (see <see cref="NeedsDetailOrHeight"/>). Resonite's PBS materials cannot turn off
    /// culling, only the DualSided variants draw both sides.
    /// </summary>
    public bool UseDualSided => DoubleSided && !NeedsDetailOrHeight;

    /// <summary>
    /// Whether to really use the double sided material: it is possible (<see cref="UseDualSided"/>) and either the material is
    /// alpha clipped, where the engine's dual sided material is known to render fine (7 December 2026), or the user turned
    /// on the setting for every <c>$nocull</c> material.
    /// </summary>
    public bool ChooseDualSided(bool forAllNoCull) => UseDualSided && (forAllNoCull || Alpha.AlphaTest);

    /// <summary>
    /// Reads the settings. The alpha and specular rules differ per shader (see <see cref="AlphaUsage"/> and
    /// <see cref="SpecularSettings"/>), so the converter resolves them and passes them in.
    /// </summary>
    public static PbsSettings FromVmt(Vmt material, AlphaUsage alpha, SpecularSettings specular)
    {
        var textures = new List<KeyValuePair<string, string>>();
        DetailPlan detail = null;
        foreach (KeyValuePair<string, string> parameter in material.Parameters)
        {
            if (!TextureKeySet.Contains(parameter.Key))
            {
                continue;
            }

            string path = material.GetString(parameter.Key);
            if (path != null && parameter.Key == "$detail")
            {
                // A mode the detail slot cannot express leaves the texture out: it is not loaded or saved either.
                detail = DetailBlend.Plan(
                    material.GetInt("$detailblendmode", 0),
                    material.GetFloat("$detailblendfactor", 1f),
                    material.GetUnitVector("$detailtint", 3));
                if (!detail.UsesSlot)
                {
                    continue;
                }
            }

            if (path != null)
            {
                textures.Add(new KeyValuePair<string, string>(parameter.Key, path));
            }
        }

        float height = material.GetFloat("$pomscale", float.NaN);

        return new PbsSettings
        {
            Alpha = alpha,
            Specular = specular,
            Textures = textures,
            BaseTexture = material.GetString("$basetexture"),
            SpecularMask = material.GetString("$envmapmask") ?? material.GetString("$specmap_texture"),
            SsBump = material.GetBool("$ssbump"),
            AlbedoColor = material.GetUnitVector("$color", 3),
            DetailScale = material.GetUnitVector("$detailscale", 2),
            Detail = detail,
            Emission = material.GetBool("$selfillum"),
            EmissionTint = material.GetUnitVector("$selfillumtint", 3),
            HeightScale = float.IsNaN(height) ? null : height,
            DoubleSided = material.GetBool("$nocull"),
        };
    }
}
