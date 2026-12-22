using Elements.Core;
using FrooxEngine;

namespace Sledge2Resonite.Materials;

/// <summary>
/// The engine material a PBS specular conversion fills in. Resonite's <see cref="PBS_Specular"/> cannot turn off
/// back face culling, so a material with "$nocull" becomes a <see cref="PBS_DualSidedSpecular"/> instead. The two
/// share no base class and name their alpha fields differently, and only the single sided one has detail and height
/// slots, so this wraps the shared part and exposes the rest as <see cref="Lit"/> (null when double sided).
/// All setters here must run on the world thread.
/// </summary>
internal sealed class PbsTarget
{
    private readonly PBS_Specular _lit;
    private readonly PBS_DualSidedSpecular _dual;

    private PbsTarget(PBS_Specular lit, PBS_DualSidedSpecular dual)
    {
        _lit = lit;
        _dual = dual;
    }

    /// <summary>
    /// Creates the material on <paramref name="slot"/>, with a material orb unless <paramref name="createOrb"/> is false.
    /// Must be called on the world thread.
    /// </summary>
    public static PbsTarget Create(Slot slot, bool doubleSided, bool createOrb)
    {
        if (!doubleSided)
        {
            PBS_Specular lit = createOrb ? slot.CreateMaterialOrb<PBS_Specular>() : slot.AttachComponent<PBS_Specular>();
            return new PbsTarget(lit, null);
        }

        PBS_DualSidedSpecular dual = createOrb
            ? slot.CreateMaterialOrb<PBS_DualSidedSpecular>()
            : slot.AttachComponent<PBS_DualSidedSpecular>();
        dual.Culling.Value = Culling.Off;
        return new PbsTarget(null, dual);
    }

    public bool IsDoubleSided => _dual != null;

    /// <summary>The material component, for the animation, scroll and transform steps.</summary>
    public Component Component => _lit != null ? _lit : _dual;

    /// <summary>The single sided material, which has the detail and height slots. Null when double sided.</summary>
    public PBS_Specular Lit => _lit;

    public AssetRef<ITexture2D> AlbedoTexture => _lit != null ? _lit.AlbedoTexture : _dual.AlbedoTexture;

    public AssetRef<ITexture2D> NormalMap => _lit != null ? _lit.NormalMap : _dual.NormalMap;

    public AssetRef<ITexture2D> SpecularMap => _lit != null ? _lit.SpecularMap : _dual.SpecularMap;

    public AssetRef<ITexture2D> EmissiveMap => _lit != null ? _lit.EmissiveMap : _dual.EmissiveMap;

    public Sync<colorX> AlbedoColor => _lit != null ? _lit.AlbedoColor : _dual.AlbedoColor;

    public Sync<colorX> EmissiveColor => _lit != null ? _lit.EmissiveColor : _dual.EmissiveColor;

    public Sync<colorX> SpecularColor => _lit != null ? _lit.SpecularColor : _dual.SpecularColor;

    /// <summary>"$alphatest": pixels below the cutoff are not drawn.</summary>
    public void SetCutout()
    {
        if (_lit != null)
        {
            _lit.BlendMode.Value = BlendMode.Cutout;
        }
        else
        {
            _dual.AlphaHandling.Value = AlphaHandling.AlphaClip;
        }
    }

    /// <summary>"$alphatestreference".</summary>
    public void SetAlphaCutoff(float cutoff)
    {
        if (_lit != null)
        {
            _lit.AlphaCutoff.Value = cutoff;
        }
        else
        {
            _dual.AlphaClip.Value = cutoff;
        }
    }

    /// <summary>"$translucent": smooth alpha blending.</summary>
    public void SetAlphaBlend()
    {
        if (_lit != null)
        {
            _lit.BlendMode.Value = BlendMode.Alpha;
        }
        else
        {
            _dual.AlphaHandling.Value = AlphaHandling.AlphaBlend;
        }
    }
}
