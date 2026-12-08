using System.Collections.Generic;

namespace Sledge2Resonite.Materials;

/// <summary>How well Resonite's native detail slot reproduces a Source detail blend mode.</summary>
internal enum DetailSupport
{
    /// <summary>The slot does what the mode does.</summary>
    Native,

    /// <summary>The slot is used, but the result differs from Source in a way that is logged.</summary>
    Approximated,

    /// <summary>The slot cannot express the mode. The detail texture is neither loaded nor assigned.</summary>
    Unsupported,
}

/// <summary>
/// What to do with a "$detail" texture of one material. Detail layers are only ever put in the native detail slot
/// of <c>PBS_Specular</c> (one shared texture, no baking into the albedo), so a mode that slot cannot express leaves
/// the detail out and says so.
/// </summary>
internal sealed class DetailPlan
{
    public DetailPlan(int mode, DetailSupport support, IReadOnlyList<string> notes)
    {
        Mode = mode;
        Support = support;
        Notes = notes;
    }

    /// <summary>"$detailblendmode" as read.</summary>
    public int Mode { get; }

    public DetailSupport Support { get; }

    /// <summary>The detail texture goes into the detail slot.</summary>
    public bool UsesSlot => Support != DetailSupport.Unsupported;

    /// <summary>What differs from Source, one line each, for the log. Empty when the slot matches.</summary>
    public IReadOnlyList<string> Notes { get; }
}

/// <summary>
/// Rules for "$detailblendmode", "$detailblendfactor" and "$detailtint" (the TCOMBINE modes of Source's
/// <c>common_ps_fxc.h</c>). The detail slot of <c>PBS_Specular</c> has a texture, a scale and an offset and no
/// strength, tint or mode; it is assumed to modulate the albedo like mode 0 (a mid grey leaves it unchanged, lighter
/// brightens, darker darkens). That assumption is checked in game (smoke test F1).
/// </summary>
internal static class DetailBlend
{
    private const float Epsilon = 0.001f;

    /// <summary>Number of modes Source defines, 0 to 11.</summary>
    public const int ModeCount = 12;

    /// <param name="mode">"$detailblendmode", 0 when absent.</param>
    /// <param name="factor">"$detailblendfactor", 1 when absent.</param>
    /// <param name="tint">"$detailtint" as three components, or null when absent.</param>
    public static DetailPlan Plan(int mode, float factor, float[] tint)
    {
        var notes = new List<string>();

        string unsupported = Unsupported(mode);
        if (unsupported != null)
        {
            notes.Add($"$detail is not used: $detailblendmode {mode} ({unsupported}) cannot be done with the detail slot");
            return new DetailPlan(mode, DetailSupport.Unsupported, notes);
        }

        if (factor <= Epsilon)
        {
            notes.Add("$detail is not used: $detailblendfactor is 0, so the detail has no effect");
            return new DetailPlan(mode, DetailSupport.Unsupported, notes);
        }

        DetailSupport support = DetailSupport.Native;
        if (mode == 7)
        {
            support = DetailSupport.Approximated;
            notes.Add("$detailblendmode 7: the detail slot uses the colour of the detail, Source uses only its red and alpha channels");
        }

        if (factor < 1f - Epsilon)
        {
            support = DetailSupport.Approximated;
            notes.Add($"$detailblendfactor {factor}: the detail slot has no strength, the detail is applied in full");
        }

        if (HasTint(tint))
        {
            support = DetailSupport.Approximated;
            notes.Add("$detailtint: the detail slot has no tint, the detail is applied untinted");
        }

        return new DetailPlan(mode, support, notes);
    }

    /// <summary>The reason a mode is out of reach of the slot, or null when it can be used.</summary>
    private static string Unsupported(int mode) => mode switch
    {
        0 or 7 => null,
        1 => "additive",
        2 => "translucent detail",
        3 => "blend factor fade",
        4 => "translucent base",
        5 => "unlit additive",
        6 => "unlit additive threshold fade",
        8 => "multiply, the slot would double it",
        9 => "base mask via detail alpha",
        10 => "self-shadowed bump map",
        11 => "SSBump albedo",
        _ => "not a Source detail blend mode",
    };

    private static bool HasTint(float[] tint)
    {
        if (tint == null)
        {
            return false;
        }

        foreach (float component in tint)
        {
            if (component < 1f - Epsilon || component > 1f + Epsilon)
            {
                return true;
            }
        }

        return false;
    }
}
