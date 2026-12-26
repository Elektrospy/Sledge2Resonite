using System.Collections.Generic;
using System;
using System.Numerics;

namespace Sledge2Resonite.Particles.Plan;

/// <summary>
/// Source units to Resonite units, in one place (design document, stage 17, "Units and scale"). A Source unit is
/// 0.75 inch. Everything in a <see cref="ParticlePlan"/> is already converted: metres, seconds, degrees, Resonite axes
/// (x right, y up, z forward) and colours as 0 to 1. The engine part only has to put the numbers into components.
/// </summary>
internal static class SourceSpace
{
    public const float MetersPerUnit = 0.01905f;

    /// <summary>
    /// Size of a sprite quad in radii. Source draws a sprite from -radius to +radius, so the quad is twice the radius.
    /// Not checked against a real effect yet (the doc asks for a check with the reference effects of stage 17d).
    /// </summary>
    public const float SpriteSizePerRadius = 2f;

    /// <summary>
    /// A direction or offset in Source axes (x forward, y left, z up, right handed) as Resonite axes (x right, y up, z
    /// forward, left handed), scaled to metres. Not checked in game yet.
    /// </summary>
    public static Vector3 ToResonite(Vector3 source) => new Vector3(-source.Y, source.Z, source.X) * MetersPerUnit;

    public static float RadiusToSize(float radius) => radius * SpriteSizePerRadius * MetersPerUnit;
}

internal enum ParticleRendererKind
{
    /// <summary>The system has no renderer function: it simulates but draws nothing.</summary>
    None,
    Billboard,
    Trail,
    Rope,

    /// <summary>render_models: models are not imported, so the engine part shows a placeholder mesh.</summary>
    ModelPlaceholder,
}

internal enum EmissionShapeKind
{
    Point,
    Sphere,
    Box,
}

internal readonly record struct FloatRange(float Min, float Max)
{
    public static FloatRange Constant(float value) => new(value, value);

    public bool IsConstant => Math.Abs(Min - Max) <= 1e-6f;
}

internal readonly record struct IntRange(int Min, int Max);

/// <summary>A point of a curve over the proportional life of a particle (T from 0 to 1).</summary>
internal readonly record struct CurvePoint(float T, float Value);

/// <summary>The particle colour moves from its own colour towards <see cref="Target"/> between two proportional times.</summary>
internal readonly record struct ColorFade(Vector3 Target, float Start, float End);

/// <summary>Emits <see cref="PerSecond"/> particles a second from <see cref="Start"/> for <see cref="Duration"/> seconds (0 is for ever).</summary>
internal readonly record struct EmissionRate(float PerSecond, float Start, float Duration);

/// <summary>Emits <see cref="Count"/> particles at <see cref="Time"/> seconds, or a random number from <see cref="MinCount"/> up to it (-1: no range).</summary>
internal readonly record struct Burst(int Count, float Time, int MinCount = -1);

/// <summary>Where particles start, around the effect origin. Sizes in metres, Resonite axes.</summary>
internal readonly record struct EmissionShape(EmissionShapeKind Kind, float RadiusMin, float RadiusMax, Vector3 BoxMin, Vector3 BoxMax);

internal sealed record UnsupportedFunction(string List, string Name, string Reason);

internal sealed record UnreadParameters(string List, string Function, IReadOnlyList<string> Names);

internal sealed record ChildPlan(ParticlePlan Plan, float Delay);

/// <summary>
/// What one Source particle system becomes in Resonite, without any engine type. <see cref="ParticlePlanner"/> fills it,
/// the engine part (stage 17d) builds components from it. A null range or list means the file said nothing about it.
/// </summary>
internal sealed class ParticlePlan
{
    public string Name { get; init; }

    /// <summary>Material path without extension, relative to the materials folder; null when the system has none.</summary>
    public string Material { get; set; }

    public int MaxParticles { get; set; }

    public ParticleRendererKind Renderer { get; set; } = ParticleRendererKind.None;

    public List<EmissionRate> Rates { get; } = [];

    public List<Burst> Bursts { get; } = [];

    /// <summary>Seconds. Null: Source particles without a lifetime function never die, so the engine part must pick a cap.</summary>
    public FloatRange? Lifetime { get; set; }

    public EmissionShape Shape { get; set; } = new(EmissionShapeKind.Point, 0, 0, Vector3.Zero, Vector3.Zero);

    /// <summary>Speed away from the emission point, metres a second.</summary>
    public FloatRange Speed { get; set; } = FloatRange.Constant(0);

    /// <summary>Extra start velocity in the effect's own axes, metres a second (null when none).</summary>
    public (Vector3 Min, Vector3 Max)? LocalVelocity { get; set; }

    /// <summary>Full sprite size in metres (twice the Source radius, scaled).</summary>
    public FloatRange Size { get; set; }

    /// <summary>Factor on the size over the proportional life; empty means 1 all the time.</summary>
    public List<CurvePoint> SizeOverLife { get; set; } = [];

    /// <summary>Start colour, 0 to 1 (the Source colour is in sRGB bytes and kept as it is).</summary>
    public Vector3 Color { get; set; } = Vector3.One;

    /// <summary>When set, each particle starts with a random colour between <see cref="Color"/> and this one.</summary>
    public Vector3? ColorRandomTo { get; set; }

    public List<ColorFade> ColorFades { get; } = [];

    /// <summary>Random offset added to the start position, in metres and Resonite axes (null when none).</summary>
    public (Vector3 Min, Vector3 Max)? PositionOffset { get; set; }

    /// <summary>The control point (Source's attachment point of an effect) the emission shape and offset are relative to. 0 is the effect root.</summary>
    public int EmissionControlPoint { get; set; }

    /// <summary>The particles start along a path between two control points ("Position Along Path ...").</summary>
    public bool AlongPath { get; set; }

    /// <summary>The start positions along the path ("particles to map from start to end").</summary>
    public int PathPoints { get; set; } = 10;

    /// <summary>
    /// The width of a sprite trail. Source draws it one radius wide (half the width of the sprite), and never wider than
    /// it is long, which is speed times trail seconds. The speed changes with gravity, so the limit is applied to the
    /// width at birth and at death, and the size goes in a straight line between the two.
    /// </summary>
    /// <param name="lifetime">The mean life of a particle in seconds.</param>
    /// <returns>The size range in metres and the factors on it at birth and at death.</returns>
    public (float Min, float Max, float Start, float End) TrailWidths(float lifetime)
    {
        float min = Size.Min / 2f, max = Size.Max / 2f, mean = (min + max) / 2f;
        float start = SizeOverLife.Count > 0 ? SizeOverLife[0].Value : 1f;
        float end = SizeOverLife.Count > 0 ? SizeOverLife[^1].Value : 1f;

        float local = LocalVelocity is { } v ? (v.Min.Length() + v.Max.Length()) / 2f : 0f;
        float speed = MathF.Max((MathF.Abs(Speed.Min) + MathF.Abs(Speed.Max)) / 2f, local);
        float fall = Gravity.Length() * lifetime;
        if (mean > 0f && (speed > 0f || fall > 0f))
        {
            float seconds = (TrailSeconds.Min + TrailSeconds.Max) / 2f;
            start = MathF.Min(start, speed * seconds / mean);
            end = MathF.Min(end, MathF.Sqrt((speed * speed) + (fall * fall)) * seconds / mean);
        }

        return (min, max, start, end);
    }

    /// <summary>The path's length in metres: the file has no position for the second control point.</summary>
    public const float DefaultPathLength = 1f;

    /// <summary>Per particle trail length in seconds ("Trail Length Random"), null when not set. Not checked against real effects.</summary>
    public FloatRange? TrailLength { get; set; }

    /// <summary>The trail length Source gives a particle without "Trail Length Random", in seconds.</summary>
    public const float DefaultTrailSeconds = 0.1f;

    /// <summary>
    /// How long a trail lasts. Source draws speed times trail length behind a particle, which is what a trail that keeps
    /// the last so many seconds of the path covers.
    /// </summary>
    public FloatRange TrailSeconds => TrailLength ?? new FloatRange(DefaultTrailSeconds, DefaultTrailSeconds);

    /// <summary>Longest and shortest trail the renderer draws, in metres (null when the renderer is no trail).</summary>
    public (float Min, float Max)? TrailLimits { get; set; }

    public FloatRange Alpha { get; set; } = FloatRange.Constant(1);

    /// <summary>Whether an initializer has written the alpha. Source skips later initializers of the same attribute.</summary>
    public bool AlphaInitialized { get; set; }

    /// <summary>Factor on the alpha over the proportional life; empty means 1 all the time.</summary>
    public List<CurvePoint> AlphaOverLife { get; set; } = [];

    /// <summary>Metres a second squared, Resonite axes.</summary>
    public Vector3 Gravity { get; set; }

    /// <summary>Source's drag: the share of the velocity lost a second.</summary>
    public float Drag { get; set; }

    /// <summary>Start roll in degrees.</summary>
    public FloatRange Roll { get; set; } = FloatRange.Constant(0);

    /// <summary>Roll speed in degrees a second.</summary>
    public FloatRange Spin { get; set; } = FloatRange.Constant(0);

    public bool SpinFlipsDirection { get; set; }

    /// <summary>Sprite sheet frame (Source calls it a sequence) a particle starts with.</summary>
    public IntRange Sequence { get; set; }

    /// <summary>
    /// The renderer's sprite sheet animation rate as the file has it. With <see cref="SheetRateIsFps"/> it is frames a second,
    /// otherwise animation cycles a second, which needs the frame count of the sheet (the material knows it, the plan does not).
    /// Null when the renderer has no animation rate.
    /// </summary>
    public float? SheetRate { get; set; }

    public bool SheetRateIsFps { get; set; }

    /// <summary>The sprite sheet plays once over the life of the particle instead of at a fixed rate.</summary>
    public bool SheetFitsLifetime { get; set; }

    public List<ChildPlan> Children { get; } = [];

    public List<UnsupportedFunction> Unsupported { get; } = [];

    public List<UnreadParameters> Unread { get; } = [];

    /// <summary>Things the mapping assumed or approximated, one sentence each.</summary>
    public List<string> Notes { get; } = [];

    public override string ToString() => $"{Name}: {Renderer}, {Rates.Count} rates, {Bursts.Count} bursts, {Unsupported.Count} unsupported";
}
