using Elements.Core;
using FrooxEngine;
using FrooxEngine.PhotonDust;
using Renderite.Shared;
using Sledge2Resonite.Particles.Plan;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using CurvePoint = Sledge2Resonite.Particles.Plan.CurvePoint;

namespace Sledge2Resonite.Particles;

/// <summary>What <see cref="ParticleBuilder"/> made: the slot of the effect and what it could only approximate.</summary>
internal sealed class ParticleBuildResult
{
    public Slot Root { get; init; }

    /// <summary>One sentence for everything the builder approximated or left out, children included, parents first.</summary>
    public List<string> Notes { get; } = [];
}

/// <summary>
/// Builds the PhotonDust components of a <see cref="ParticlePlan"/> (design document, stage 17d). Nothing here has run in the
/// game: the component and field names are those of the supplied FrooxEngine.dll and compile against it, but what a few of
/// the values mean is not known and is listed in the "Unchecked" block below, each at one place so the first in-game look can
/// change it in one line.
/// </summary>
internal static class ParticleBuilder
{
    /// <summary>
    /// Source particles without a lifetime function never die. A system in Resonite has a limited particle count, so the
    /// plan's missing lifetime is replaced by this many seconds (a choice, not a Source value).
    /// </summary>
    public const float DefaultLifetimeCap = 5f;

    /// <summary>The share of a Box's side a sphere's inner radius may differ from the outer radius and still count as a shell.</summary>
    private const float ShellTolerance = 0.05f;

    // Unchecked, from the field names and types only (design document, question 24):
    // - Rotation and angular velocity initializers: degrees or radians. The plan is in degrees and is passed as it is.
    // - LinearForce.Force: an acceleration in metres a second squared, in the particle system's local space (wiki, unless OverrideForceSpace is set). Passed as it is.
    // - VelocityDrag.Drag: the plan's drag is Source's, and the formula is not known to be the same.
    // - UniformSizeOverLifetimeStartEnd and ColorOverLifetimeStartEnd: whether Start and End are multipliers of the start value
    //   or absolute values. The plan's curves are factors, so they are written as multipliers.
    // - TextureSheetAnimator.AnimationCycleCount: cycles over the life of a particle.
    // - A SyncLinear starts without keys after AttachComponent. If it does not, the defaults are cleared first (done below).

    /// <summary>
    /// Builds the effect below <paramref name="parent"/>. <paramref name="materialFor"/> turns the material path of a system
    /// into a material the renderer can use (null for the engine's own placeholder). <paramref name="sheetFor"/> gives the
    /// sprite sheet of a material, or null when it has none.
    /// </summary>
    public static ParticleBuildResult Build(Slot parent, ParticlePlan plan, Func<string, IAssetProvider<Material>> materialFor = null, Func<string, SpriteSheet> sheetFor = null)
    {
        Slot slot = parent.AddSlot(string.IsNullOrEmpty(plan.Name) ? "Particles" : plan.Name, true);
        var result = new ParticleBuildResult { Root = slot };
        Fill(slot, plan, materialFor, sheetFor, result.Notes);
        return result;
    }

    private static void Fill(Slot slot, ParticlePlan plan, Func<string, IAssetProvider<Material>> materialFor, Func<string, SpriteSheet> sheetFor, List<string> notes)
    {
        string who = plan.Name ?? "particle system";

        // The engine's own set up: system, style, billboard renderer, material, lifetime, colour, size and speed initializers,
        // position and rotation simulators. The emitter and gravity are added below, from the plan.
        var c = slot.SetupParticleSystem<UnlitMaterial>(true, false, true, false);
        if (plan.MaxParticles > 0)
        {
            c.System.MaxParticleCount.Value = plan.MaxParticles;
        }

        SetMaterial(c, plan, materialFor, who, notes);
        ParticleEmitter emitter = AddEmitter(slot, c.System, plan, who, notes);
        SetEmission(emitter, plan, who, notes);

        FloatRange lifetime = SetInitializers(c, slot, plan, who, notes);
        SetOverLifetime(c, slot, plan, who, notes);
        SetForces(c, slot, plan, who, notes);

        SetRenderer(c.Style, slot, plan, materialFor, sheetFor, lifetime, who, notes);
        if (plan.PositionOffset != null && plan.Shape.Kind == EmissionShapeKind.Sphere)
        {
            notes.Add($"{who}: the random start offset is replaced by its middle (the sphere is moved, not blurred).");
        }

        SetChildren(slot, plan, materialFor, sheetFor, notes);
    }

    private static FloatRange SetInitializers(ParticleSystemHelper.BaseParticleSystemComponents<UnlitMaterial> c, Slot slot, ParticlePlan plan, string who, List<string> notes)
    {
        FloatRange lifetime = plan.Lifetime ?? FloatRange.Constant(DefaultLifetimeCap);
        if (plan.Lifetime == null)
        {
            notes.Add($"{who}: no lifetime in the file, {DefaultLifetimeCap:0.#} s used.");
        }

        var lifetimeInitializer = c.Style.AddModule<LifetimeRangeInitializer>(slot);
        lifetimeInitializer.MinValue.Value = lifetime.Min;
        lifetimeInitializer.MaxValue.Value = lifetime.Max;
        var sizeInitializer = c.Style.AddModule<SizeRangeInitializer>(slot);
        sizeInitializer.MinValue.Value = new float3(plan.Size.Min, plan.Size.Min, plan.Size.Min);
        sizeInitializer.MaxValue.Value = new float3(plan.Size.Max, plan.Size.Max, plan.Size.Max);
        SetSpeed(c.Style.AddModule<SpeedRangeInitializer>(slot), plan, who, notes);
        var angularSpeed = c.Style.AddModule<AngularVelocityRangeInitializer>(slot);
        angularSpeed.MinValue.Value = plan.Spin.Min;
        angularSpeed.MaxValue.Value = plan.Spin.Max;
        if (plan.SpinFlipsDirection)
        {
            notes.Add($"{who}: the spin flips direction at random in Source, which PhotonDust cannot do; it always turns one way.");
        }

        if (plan.Roll.Min != 0f || plan.Roll.Max != 0f)
        {
            var roll = c.Style.AddModule<RotationRangeInitializer>(slot);
            roll.MinValue.Value = plan.Roll.Min;
            roll.MaxValue.Value = plan.Roll.Max;
        }

        SetColors(c.Style.AddModule<ColorRangeInitializer>(slot), plan);
        return lifetime;
    }

    private static void SetOverLifetime(ParticleSystemHelper.BaseParticleSystemComponents<UnlitMaterial> c, Slot slot, ParticlePlan plan, string who, List<string> notes)
    {
        if (plan.AlphaOverLife.Count > 0)
        {
            var alpha = c.Style.AddModule<AlphaOverLifetimeLinearGradient>(slot);
            alpha.AlphaOverLifetime.Clear();
            foreach (CurvePoint point in plan.AlphaOverLife)
            {
                alpha.AlphaOverLifetime.InsertKey(point.T, point.Value);
            }
        }

        if (plan.SizeOverLife.Count > 0)
        {
            var size = c.Style.AddModule<UniformSizeOverLifetimeStartEnd>(slot);
            size.StartSize.Value = plan.SizeOverLife[0].Value;
            size.EndSize.Value = plan.SizeOverLife[^1].Value;
            if (plan.SizeOverLife.Count > 2)
            {
                notes.Add($"{who}: the size curve has {plan.SizeOverLife.Count} points; only the first and the last are used.");
            }
        }

        if (plan.ColorFades.Count > 0)
        {
            ColorFade fade = plan.ColorFades[0];
            var module = c.Style.AddModule<ColorOverLifetimeStartEnd>(slot);
            module.StartColor.Value = Color(Vector3.One, 1f);
            module.EndColor.Value = Color(fade.Target, 1f);
            if (plan.ColorFades.Count > 1 || fade.Start != 0f || fade.End is not 1f)
            {
                notes.Add($"{who}: the colour fade runs over the whole life from white to its colour; the first of {plan.ColorFades.Count} fades is used, its times are not.");
            }
        }
    }

    private static void SetForces(ParticleSystemHelper.BaseParticleSystemComponents<UnlitMaterial> c, Slot slot, ParticlePlan plan, string who, List<string> notes)
    {
        if (plan.Gravity != Vector3.Zero)
        {
            var gravity = c.Style.AddModule<LinearForce>(slot);
            gravity.Force.Value = new float3(plan.Gravity.X, plan.Gravity.Y, plan.Gravity.Z);
            notes.Add($"{who}: gravity set as a LinearForce of ({plan.Gravity.X:0.##}, {plan.Gravity.Y:0.##}, {plan.Gravity.Z:0.##}) m/s2. It follows the effect's rotation.");
        }

        if (plan.Drag != 0f)
        {
            c.Style.AddModule<VelocityDrag>(slot).Drag.Value = plan.Drag;
        }
    }

    private static void SetChildren(Slot slot, ParticlePlan plan, Func<string, IAssetProvider<Material>> materialFor, Func<string, SpriteSheet> sheetFor, List<string> notes)
    {
        foreach (ChildPlan child in plan.Children)
        {
            Slot childSlot = slot.AddSlot(child.Plan.Name ?? "Child", true);
            if (child.Delay > 0f)
            {
                notes.Add($"{child.Plan.Name}: starts {child.Delay:0.##} s after its parent in Source; here it starts with it.");
            }

            Fill(childSlot, child.Plan, materialFor, sheetFor, notes);
        }
    }

    private static void SetMaterial(ParticleSystemHelper.BaseParticleSystemComponents<UnlitMaterial> c, ParticlePlan plan, Func<string, IAssetProvider<Material>> materialFor, string who, List<string> notes)
    {
        if (materialFor == null || string.IsNullOrEmpty(plan.Material))
        {
            if (!string.IsNullOrEmpty(plan.Material))
            {
                notes.Add($"{who}: material '{plan.Material}' not converted, the placeholder material is used.");
            }

            return;
        }

        IAssetProvider<Material> material = materialFor(plan.Material);
        if (material == null)
        {
            notes.Add($"{who}: material '{plan.Material}' not found, the placeholder material is used.");
            return;
        }

        c.Renderer.Material.Target = material;
    }

    private static ParticleEmitter AddEmitter(Slot slot, FrooxEngine.PhotonDust.ParticleSystem system, ParticlePlan plan, string who, List<string> notes)
    {
        EmissionShape shape = plan.Shape;
        (Vector3 min, Vector3 max)? offset = plan.PositionOffset;
        Vector3 centre = offset == null ? Vector3.Zero : (offset.Value.min + offset.Value.max) / 2f;
        Vector3 spread = offset == null ? Vector3.Zero : offset.Value.max - offset.Value.min;

        if (shape.Kind == EmissionShapeKind.Box)
        {
            Vector3 boxCentre = ((shape.BoxMin + shape.BoxMax) / 2f) + centre;
            Vector3 size = shape.BoxMax - shape.BoxMin + spread;
            Slot emitterSlot = OffsetSlot(slot, boxCentre);
            var box = system.AddEmitter<BoxEmitter>(emitterSlot);
            box.Size.Value = new float3(size.X, size.Y, size.Z);
            return box;
        }

        if (shape.Kind == EmissionShapeKind.Sphere && shape.RadiusMax > 0f)
        {
            Slot emitterSlot = OffsetSlot(slot, centre);
            var sphere = system.AddEmitter<SphereEmitter>(emitterSlot);
            sphere.Radius.Value = shape.RadiusMax;
            bool isShell = shape.RadiusMin > 0f && shape.RadiusMax - shape.RadiusMin <= shape.RadiusMax * ShellTolerance;
            sphere.EmitFromShell.Value = isShell;
            if (shape.RadiusMin > 0f && !isShell)
            {
                notes.Add($"{who}: Source starts particles between {shape.RadiusMin:0.###} m and {shape.RadiusMax:0.###} m from the centre, which a sphere emitter cannot do; they start anywhere inside {shape.RadiusMax:0.###} m.");
            }

            return sphere;
        }

        if (spread != Vector3.Zero)
        {
            // A point with a random offset is a box of the size of the offset.
            Slot emitterSlot = OffsetSlot(slot, centre);
            var box = system.AddEmitter<BoxEmitter>(emitterSlot);
            box.Size.Value = new float3(spread.X, spread.Y, spread.Z);
            return box;
        }

        Slot pointSlot = OffsetSlot(slot, centre);
        return system.AddEmitter<PointEmitter>(pointSlot);
    }

    /// <summary>Every emitter gets a slot of its own below the system, so it can be moved by itself.</summary>
    private static Slot OffsetSlot(Slot slot, Vector3 position)
    {
        Slot emitterSlot = slot.AddSlot("Emitter", true);
        emitterSlot.LocalPosition = new float3(position.X, position.Y, position.Z);
        return emitterSlot;
    }

    private static void SetEmission(ParticleEmitter emitter, ParticlePlan plan, string who, List<string> notes)
    {
        emitter.Rate.Value = plan.Rates.Sum(r => r.PerSecond);
        if (plan.Rates.Any(r => r.Start > 0f || r.Duration > 0f))
        {
            notes.Add($"{who}: an emission rate starts later or stops in Source; here it runs all the time.");
        }

        if (plan.Bursts.Count > 0)
        {
            emitter.BurstOnStart.Value = true;
            emitter.BurstOnActivatedMax.Value = plan.Bursts.Sum(b => b.Count);
            emitter.BurstOnActivatedMin.Value = plan.Bursts.Sum(b => b.MinCount >= 0 ? b.MinCount : b.Count);
            if (plan.Bursts.Any(b => b.Time > 0f))
            {
                notes.Add($"{who}: a burst comes later in Source; here every burst is at the start.");
            }
        }
    }

    private static void SetSpeed(SpeedRangeInitializer speed, ParticlePlan plan, string who, List<string> notes)
    {
        speed.MinValue.Value = plan.Speed.Min;
        speed.MaxValue.Value = plan.Speed.Max;
        if (plan.LocalVelocity is { } local)
        {
            // PhotonDust has speed along one direction per emitter. The middle of the local velocity gives the direction and
            // its length the speed, replacing the radial speed.
            Vector3 middle = (local.Min + local.Max) / 2f;
            float low = MathF.Min(local.Min.Length(), local.Max.Length()), high = MathF.Max(local.Min.Length(), local.Max.Length());
            speed.MinValue.Value = low;
            speed.MaxValue.Value = MathF.Max(high, middle.Length());
            notes.Add($"{who}: the start velocity is a range per axis in Source; the emitter uses one direction ({middle.X:0.##}, {middle.Y:0.##}, {middle.Z:0.##} m/s middle) and its length.");
        }
    }

    private static void SetColors(ColorRangeInitializer colors, ParticlePlan plan)
    {
        Vector3 from = plan.Color, to = plan.ColorRandomTo ?? plan.Color;
        colors.MinValue.Value = Color(from, plan.Alpha.Min);
        colors.MaxValue.Value = Color(to, plan.Alpha.Max);
    }

    /// <summary>A Source colour (sRGB, 0 to 1) in the profile the particle system works in.</summary>
    private static colorX Color(Vector3 rgb, float alpha) =>
        new colorX(rgb.X, rgb.Y, rgb.Z, alpha, ColorProfile.sRGB).ConvertProfile(FrooxEngine.PhotonDust.ParticleSystem.COLOR_PROFILE);

    private static void SetRenderer(ParticleStyle style, Slot slot, ParticlePlan plan, Func<string, IAssetProvider<Material>> materialFor, Func<string, SpriteSheet> sheetFor, FloatRange lifetime, string who, List<string> notes)
    {
        switch (plan.Renderer)
        {
            case ParticleRendererKind.Trail:
            case ParticleRendererKind.Rope:
                {
                    // The trail module draws the trails; the billboards of the system stay, as Source particles with a trail
                    // renderer draw no sprite and the plan cannot tell the two apart yet.
                    TrailRendererModuleMaterial(style, slot, plan, materialFor, plan.Renderer == ParticleRendererKind.Rope);
                    notes.Add($"{who}: drawn as {(plan.Renderer == ParticleRendererKind.Rope ? "ribbons" : "trails")} with the default trail settings; Source's length and width limits are not applied, and the sprites are drawn as well.");
                    break;
                }

            case ParticleRendererKind.ModelPlaceholder:
                notes.Add($"{who}: Source draws models here, which are not imported; sprites are drawn instead.");
                break;
            case ParticleRendererKind.None:
                notes.Add($"{who}: no renderer in the file; sprites are drawn anyway.");
                break;
        }

        SpriteSheet sheet = string.IsNullOrEmpty(plan.Material) ? null : sheetFor?.Invoke(plan.Material);
        if (sheet == null || sheet.Columns * sheet.Rows <= 1)
        {
            return;
        }

        // Added even without an animation rate: without the animator every particle would show the whole sheet.
        var sheetNotes = new List<string>();
        SheetPlayback playback = SheetPlayback.For(sheet, plan, (lifetime.Min + lifetime.Max) / 2f, sheetNotes);
        notes.AddRange(sheetNotes.Select(note => $"{who}: {note}"));

        var animator = style.AddModule<TextureSheetAnimator>(slot);
        animator.TileGridSize.Value = new int2(sheet.Columns, sheet.Rows);
        animator.AnimationType.Value = playback.SingleRow
            ? global::PhotonDust.TextureSheetAnimationType.SingleRow
            : global::PhotonDust.TextureSheetAnimationType.WholeSheet;
        animator.RowIndex.Value = playback.Row;
        animator.UseRandomRow.Value = playback.RandomRow;
        animator.StartWithRandomOffset.Value = playback.RandomStart;
        animator.AnimationCycleCount.Value = playback.CycleCount;
    }

    private static void TrailRendererModuleMaterial(ParticleStyle style, Slot slot, ParticlePlan plan, Func<string, IAssetProvider<Material>> materialFor, bool ribbons)
    {
        IAssetProvider<Material> material = materialFor != null && !string.IsNullOrEmpty(plan.Material) ? materialFor(plan.Material) : null;
        if (ribbons)
        {
            var module = style.AddModule<ParticleRibbonsModule>(slot);
            if (material != null)
            {
                module.Material.Target = material;
            }
        }
        else
        {
            var module = style.AddModule<ParticleTrailsModule>(slot);
            if (material != null)
            {
                module.Material.Target = material;
            }
        }
    }
}
