using Sledge2Resonite.Dmx;
using Sledge2Resonite.Pcf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Sledge2Resonite.Particles.Plan;

/// <summary>Reads the parameters of one function and remembers which ones were asked for, for the unread report.</summary>
internal sealed class FunctionReader(PcfFunction function)
{
    private readonly HashSet<string> read = [];

    public PcfFunction Function { get; } = function;

    public float Float(string name, float fallback = 0f)
    {
        read.Add(name);
        return Function.Element.GetFloat(name, fallback);
    }

    public int Int(string name, int fallback = 0)
    {
        read.Add(name);
        return Function.Element.GetInt(name, fallback);
    }

    public bool Bool(string name, bool fallback = false)
    {
        read.Add(name);
        return Function.Element.GetBool(name, fallback);
    }

    public Vector3 Vector(string name, Vector3 fallback)
    {
        read.Add(name);
        float[] v = Function.Element.GetVector(name);
        return v is { Length: >= 3 } ? new Vector3(v[0], v[1], v[2]) : fallback;
    }

    /// <summary>A colour as 0 to 1 (rgb) with its alpha.</summary>
    public (Vector3 Rgb, float Alpha) Color(string name, DmxColor fallback)
    {
        read.Add(name);
        DmxColor c = Function.Element.GetColor(name) ?? fallback;
        return (new Vector3(c.R, c.G, c.B) / 255f, c.A / 255f);
    }

    /// <summary>The parameters of the function nothing asked for and that do something, in file order.</summary>
    public IReadOnlyList<string> GetUnread() => Function.ParameterNames.Where(n => !read.Contains(n) && !IsInert(n)).ToList();

    /// <summary>
    /// Source writes every attribute of a function whether it is used or not. The generic fade modifiers every function has
    /// ("operator start fadein" and so on) are all 0 in real files, which switches them off, so only a non-zero value is worth
    /// a report. The "Visibility ..." settings of renderers fade sprites by camera distance and are not mapped at all.
    /// "max constraint passes" only matters to constraints, which are not supported either.
    /// </summary>
    private bool IsInert(string name) =>
        name.StartsWith("Visibility ", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "max constraint passes", StringComparison.OrdinalIgnoreCase)
        || (name.StartsWith("operator ", StringComparison.OrdinalIgnoreCase) && Function.Element.GetFloat(name, 1f) == 0f);
}

/// <summary>
/// The mapping from a Source particle system to a <see cref="ParticlePlan"/>: the Source arithmetic lives here, engine
/// free and tested (design document, stage 17c). Parameter names and defaults are from the Source SDK as remembered and
/// from the Valve Developer Community pages; they are checked only against synthetic files so far. A function without a
/// rule is listed in <see cref="ParticlePlan.Unsupported"/>, never dropped silently.
/// </summary>
internal static class ParticlePlanner
{
    /// <summary>Deepest chain of children followed, a guard against a file that nests without end.</summary>
    public const int MaxDepth = 16;

    private const string Initializers = PcfLists.Initializers;
    private const string Operators = PcfLists.Operators;
    private const string Emitters = PcfLists.Emitters;
    private const string Renderers = PcfLists.Renderers;
    private const string Forces = PcfLists.Forces;
    private const string Constraints = PcfLists.Constraints;

    private static readonly DmxColor White = new(255, 255, 255, 255);

    private delegate void Rule(ParticlePlan plan, FunctionReader f);

    private static readonly Dictionary<(string List, string Name), Rule> Rules = BuildRules();

    /// <summary>Whether a rule exists for a function of a list, for the coverage figure of <see cref="PcfStatistics"/>.</summary>
    public static bool IsSupported(string list, string name) => Rules.ContainsKey((list, name));

    /// <summary>The plan of one system, without its children.</summary>
    public static ParticlePlan Plan(PcfSystem system)
    {
        var plan = new ParticlePlan { Name = system.Name, Material = system.Material, MaxParticles = system.MaxParticles };

        DmxColor color = system.Color;
        plan.Color = new Vector3(color.R, color.G, color.B) / 255f;
        plan.Alpha = FloatRange.Constant(color.A / 255f);
        plan.Size = FloatRange.Constant(SourceSpace.RadiusToSize(system.Radius));
        plan.Roll = FloatRange.Constant(system.Rotation);
        plan.Spin = FloatRange.Constant(system.RotationSpeed);
        int sequence = system.Element.GetInt("sequence_number");
        plan.Sequence = new IntRange(sequence, sequence);
        if (system.InitialParticles > 0)
        {
            plan.Bursts.Add(new Burst(system.InitialParticles, 0f));
        }

        Apply(plan, system.Initializers, Initializers);
        Apply(plan, system.Operators, Operators);
        Apply(plan, system.Emitters, Emitters);
        Apply(plan, system.Renderers, Renderers);
        Apply(plan, system.Forces, Forces);
        Apply(plan, system.Constraints, Constraints);

        plan.SizeOverLife = CurveMath.Normalize(plan.SizeOverLife);
        plan.AlphaOverLife = CurveMath.Normalize(plan.AlphaOverLife);

        if (plan.Rates.Count == 0 && plan.Bursts.Count == 0)
        {
            plan.Notes.Add("The system has no emitter and no initial particles, so it never emits anything.");
        }

        if (plan.Renderer == ParticleRendererKind.None)
        {
            plan.Notes.Add("The system has no renderer, so nothing is drawn.");
        }

        if (plan.Lifetime == null)
        {
            plan.Notes.Add("The system has no lifetime function: in Source its particles never die, so a lifetime cap has to be chosen.");
        }

        return plan;
    }

    /// <summary>The plan of an effect: the system and, below it, its children with their delays. Cycles and absurd depth are cut with a note.</summary>
    public static ParticlePlan PlanEffect(PcfFile file, PcfSystem root) => PlanTree(file, root, [], 0);

    private static ParticlePlan PlanTree(PcfFile file, PcfSystem system, HashSet<PcfSystem> path, int depth)
    {
        ParticlePlan plan = Plan(system);
        path.Add(system);
        foreach (PcfChild child in file.ChildrenOf(system))
        {
            if (path.Contains(child.System))
            {
                plan.Notes.Add($"The child '{child.System.Name}' is an ancestor of the system and was skipped.");
                continue;
            }

            if (depth + 1 >= MaxDepth)
            {
                plan.Notes.Add($"The child '{child.System.Name}' is nested more than {MaxDepth} levels deep and was skipped.");
                continue;
            }

            plan.Children.Add(new ChildPlan(PlanTree(file, child.System, path, depth + 1), child.Delay));
        }

        path.Remove(system);
        return plan;
    }

    private static void Apply(ParticlePlan plan, IReadOnlyList<PcfFunction> functions, string list)
    {
        foreach (PcfFunction function in functions)
        {
            if (!Rules.TryGetValue((list, function.Name), out Rule rule))
            {
                string reason = list switch
                {
                    Constraints => "collision against the world needs the engine's raycaster in PositionSimulatorModule, not mapped yet",
                    _ when ControlPointDriven(function.Name) => "driven by control points, which the game sets at run time",
                    Forces => "forces are not mapped yet (stage 17e)",
                    _ => "no mapping rule yet",
                };
                plan.Unsupported.Add(new UnsupportedFunction(list, function.Name, reason));
                continue;
            }

            var reader = new FunctionReader(function);
            rule(plan, reader);
            IReadOnlyList<string> unread = reader.GetUnread();
            if (unread.Count > 0)
            {
                plan.Unread.Add(new UnreadParameters(list, function.Name, unread));
            }
        }
    }

    /// <summary>
    /// Functions whose input is a control point or something the game computes from one (remaps from a control point or a
    /// distance to it, paths between two points, locking to a point). In real files they carry colours, sizes and paths that
    /// the game sets per shot, so there is nothing to convert statically.
    /// </summary>
    private static bool ControlPointDriven(string name) =>
        name.StartsWith("Remap Control Point", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Remap Distance to Control Point", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Movement Maintain Position Along Path", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Position Along Path", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Movement Lock to Control Point", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Set Control Point", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("remap dot product", StringComparison.OrdinalIgnoreCase)
        || name.Contains("towards control point", StringComparison.OrdinalIgnoreCase);

    private sealed class ListNameComparer : IEqualityComparer<(string List, string Name)>
    {
        public bool Equals((string List, string Name) x, (string List, string Name) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.List, y.List)
            && StringComparer.OrdinalIgnoreCase.Equals(x.Name, y.Name);

        public int GetHashCode((string List, string Name) value)
        {
            unchecked
            {
                return (StringComparer.OrdinalIgnoreCase.GetHashCode(value.List) * 397)
                    ^ StringComparer.OrdinalIgnoreCase.GetHashCode(value.Name);
            }
        }
    }

    private static Dictionary<(string, string), Rule> BuildRules()
    {
        var rules = new Dictionary<(string, string), Rule>(new ListNameComparer());

        AddEmitterRules(rules);
        AddInitializerRules(rules);
        AddOperatorRules(rules);
        AddRendererRules(rules);

        return rules;
    }

    /// <summary>A random value with an exponent is not spread evenly in Source; the plan only has a range, so say so.</summary>
    private static void NoteExponent(ParticlePlan p, FunctionReader f, string parameter, string function)
    {
        float exponent = f.Float(parameter, 1f);
        if (exponent != 1f)
        {
            p.Notes.Add($"{function} has a random exponent of {exponent:0.##}, which is not applied (the values are spread evenly).");
        }
    }

    /// <summary>Records the control point of an emission shape or offset. Only control point 0, the effect root, exists.</summary>
    private static void NoteControlPoint(ParticlePlan p, FunctionReader f)
    {
        int controlPoint = f.Int("control_point_number");
        if (controlPoint != 0)
        {
            p.EmissionControlPoint = controlPoint;
            p.Notes.Add($"{f.Function.Name} is relative to control point {controlPoint}; it is placed at the effect root.");
        }
    }

    /// <summary>A factor that goes in a straight line from one value to another and holds before and after.</summary>
    private static List<CurvePoint> RampCurve(float start, float from, float end, float to) =>
        CurveMath.Normalize(new[] { new CurvePoint(start, from), new CurvePoint(end, to) });

    /// <summary>
    /// The fade time of "Alpha Fade In/Out Random" as a share of the life: the middle of its random range. Without
    /// "proportional 0/1" the file gives seconds, which are divided by the mean lifetime.
    /// </summary>
    private static float FadeTime(ParticlePlan p, FunctionReader f, string minName, string maxName, string exponentName)
    {
        float time = (f.Float(minName, 0.25f) + f.Float(maxName, 0.25f)) / 2f;
        NoteExponent(p, f, exponentName, f.Function.Name);
        if (!f.Bool("proportional 0/1", true))
        {
            float lifetime = p.Lifetime is { } range ? (range.Min + range.Max) / 2f : 0f;
            if (lifetime > 0f)
            {
                time /= lifetime;
            }
            else
            {
                p.Notes.Add($"{f.Function.Name} gives its time in seconds, but the system has no lifetime; a life of 1 s is assumed.");
            }
        }

        return Math.Clamp(time, 0f, 1f);
    }

    private static void AddEmitterRules(Dictionary<(string, string), Rule> rules)
    {
        rules[(Emitters, "emit_continuously")] = (p, f) =>
            p.Rates.Add(new EmissionRate(f.Float("emission_rate", 100f), f.Float("emission_start_time"), f.Float("emission_duration")));
        rules[(Emitters, "emit_instantaneously")] = (p, f) =>
        {
            // num_to_emit_minimum is -1 when there is no range; otherwise the count is random between the two.
            int count = f.Int("num_to_emit", 100), min = f.Int("num_to_emit_minimum", -1);
            p.Bursts.Add(new Burst(count, f.Float("emission_start_time"), min >= 0 && min < count ? min : -1));
        };
    }

    private static void AddInitializerRules(Dictionary<(string, string), Rule> rules)
    {
        rules[(Initializers, "Lifetime Random")] = (p, f) =>
        {
            float min = f.Float("lifetime_min"), max = f.Float("lifetime_max");
            NoteExponent(p, f, "lifetime_random_exponent", f.Function.Name);
            p.Lifetime = new FloatRange(MathF.Min(min, max), MathF.Max(min, max));
        };
        rules[(Initializers, "Radius Random")] = (p, f) =>
        {
            float min = f.Float("radius_min", 1f), max = f.Float("radius_max", 20f);
            NoteExponent(p, f, "radius_random_exponent", f.Function.Name);
            p.Size = new FloatRange(SourceSpace.RadiusToSize(MathF.Min(min, max)), SourceSpace.RadiusToSize(MathF.Max(min, max)));
        };
        rules[(Initializers, "Alpha Random")] = (p, f) =>
        {
            float min = f.Float("alpha_min", 255f) / 255f, max = f.Float("alpha_max", 255f) / 255f;
            NoteExponent(p, f, "alpha_random_exponent", f.Function.Name);
            if (p.AlphaInitialized)
            {
                p.Notes.Add("Alpha Random is skipped, as an earlier initializer has set the alpha already.");
                return;
            }

            p.Alpha = new FloatRange(MathF.Min(min, max), MathF.Max(min, max));
            p.AlphaInitialized = true;
        };
        rules[(Initializers, "Remap Noise to Scalar")] = ApplyRemapNoiseToScalar;
        rules[(Initializers, "Color Random")] = (p, f) =>
        {
            Vector3 c1 = f.Color("color1", White).Rgb, c2 = f.Color("color2", White).Rgb;
            p.Color = c1;
            p.ColorRandomTo = c1 == c2 ? null : c2;
        };
        rules[(Initializers, "Rotation Random")] = (p, f) =>
        {
            float initial = f.Float("rotation_initial"), min = f.Float("rotation_offset_min"), max = f.Float("rotation_offset_max", 360f);
            NoteExponent(p, f, "rotation_random_exponent", f.Function.Name);
            p.Roll = new FloatRange(initial + MathF.Min(min, max), initial + MathF.Max(min, max));
        };
        rules[(Initializers, "Rotation Speed Random")] = (p, f) =>
        {
            float constant = f.Float("rotation_speed_constant"), min = f.Float("rotation_speed_random_min"), max = f.Float("rotation_speed_random_max");
            p.Spin = new FloatRange(constant + MathF.Min(min, max), constant + MathF.Max(min, max));
            p.SpinFlipsDirection = f.Bool("randomly_flip_direction", true);
        };
        rules[(Initializers, "Sequence Random")] = (p, f) =>
        {
            int min = f.Int("sequence_min"), max = f.Int("sequence_max");
            p.Sequence = new IntRange(Math.Min(min, max), Math.Max(min, max));
        };
        rules[(Initializers, "Position Within Sphere Random")] = ApplyPositionWithinSphereRandom;
        rules[(Initializers, "Position Along Path Sequential")] = (p, f) =>
        {
            p.AlongPath = true;
            p.PathPoints = Math.Clamp((int)f.Float("particles to map from start to end", 10f), 2, 32);
        };
        rules[(Initializers, "Remap Initial Distance to Control Point to Scalar")] = (p, f) =>
        {
            // Field 3 is the radius. Nothing moves the particles away from the point here, so the range is the output.
            if (f.Int("output field", 3) == 3)
            {
                float a = f.Float("output minimum"), b = f.Float("output maximum", 1f);
                p.Size = new FloatRange(SourceSpace.RadiusToSize(MathF.Min(a, b)), SourceSpace.RadiusToSize(MathF.Max(a, b)));
            }
        };
        rules[(Initializers, "Position Along Path Random")] = (p, _) => p.AlongPath = true;
        rules[(Initializers, "Position Within Box Random")] = (p, f) =>
        {
            if (p.Shape.Kind != EmissionShapeKind.Point)
            {
                p.Notes.Add("A second emission shape was found; the last one is used.");
            }

            NoteControlPoint(p, f);
            Vector3 a = SourceSpace.ToResonite(f.Vector("min", Vector3.Zero)), b = SourceSpace.ToResonite(f.Vector("max", Vector3.Zero));
            p.Shape = new EmissionShape(EmissionShapeKind.Box, 0, 0, Vector3.Min(a, b), Vector3.Max(a, b));
        };
        rules[(Initializers, "Position Modify Offset Random")] = (p, f) =>
        {
            NoteControlPoint(p, f);
            Vector3 a = SourceSpace.ToResonite(f.Vector("offset min", Vector3.Zero)), b = SourceSpace.ToResonite(f.Vector("offset max", Vector3.Zero));
            if (f.Bool("offset proportional to radius 0/1"))
            {
                p.Notes.Add("Position Modify Offset Random is proportional to the radius, which is not applied (the offset is in fixed units).");
            }

            // "offset in local space" turns the offset with the control point; here the effect root is the only one, so both agree.
            f.Bool("offset in local space 0/1");
            p.PositionOffset = (Vector3.Min(a, b), Vector3.Max(a, b));
        };
        rules[(Initializers, "Trail Length Random")] = (p, f) =>
        {
            float min = f.Float("length_min"), max = f.Float("length_max");
            NoteExponent(p, f, "length_random_exponent", f.Function.Name);
            p.TrailLength = new FloatRange(MathF.Min(min, max), MathF.Max(min, max));
        };
    }

    private static void ApplyRemapNoiseToScalar(ParticlePlan p, FunctionReader f)
    {
        const int alphaField = 7; // PARTICLE_ATTRIBUTE_ALPHA; the function's default, 3, is the radius.
        float min = f.Float("output minimum"), max = f.Float("output maximum", 1f);
        if (f.Int("output field", 3) != alphaField)
        {
            p.Unsupported.Add(new UnsupportedFunction(Initializers, f.Function.Name, "only noise written to the alpha is mapped"));
            return;
        }

        if (p.AlphaInitialized)
        {
            return;
        }

        // The noise is mostly near the middle of its range, so the middle half is used, then cut to what alpha can be.
        float quarter = (max - min) / 4f;
        float a = Math.Clamp(min + quarter, 0f, 1f), b = Math.Clamp(max - quarter, 0f, 1f);
        p.Alpha = new FloatRange(MathF.Min(a, b), MathF.Max(a, b));
        p.AlphaInitialized = true;
        p.Notes.Add("Remap Noise to Scalar sets the alpha from noise; here it is a random value in the middle half of its range.");
    }

    private static void ApplyPositionWithinSphereRandom(ParticlePlan p, FunctionReader f)
    {
        if (p.Shape.Kind != EmissionShapeKind.Point)
        {
            p.Notes.Add("A second emission shape was found; the last one is used.");
        }

        float min = f.Float("distance_min"), max = f.Float("distance_max");
        Vector3 bias = f.Vector("distance_bias", Vector3.One);
        if (bias != Vector3.One)
        {
            p.Notes.Add("The sphere has a distance bias, which is not applied (the sphere stays round).");
        }

        NoteControlPoint(p, f);
        p.Shape = new EmissionShape(EmissionShapeKind.Sphere, MathF.Min(min, max) * SourceSpace.MetersPerUnit,
            MathF.Max(min, max) * SourceSpace.MetersPerUnit, Vector3.Zero, Vector3.Zero);
        p.Speed = new FloatRange(f.Float("speed_min") * SourceSpace.MetersPerUnit, f.Float("speed_max") * SourceSpace.MetersPerUnit);
        Vector3 localMin = f.Vector("speed_in_local_coordinate_system_min", Vector3.Zero);
        Vector3 localMax = f.Vector("speed_in_local_coordinate_system_max", Vector3.Zero);
        if (localMin != Vector3.Zero || localMax != Vector3.Zero)
        {
            Vector3 a = SourceSpace.ToResonite(localMin), b = SourceSpace.ToResonite(localMax);
            p.LocalVelocity = (Vector3.Min(a, b), Vector3.Max(a, b));
        }
    }

    private static void AddOperatorRules(Dictionary<(string, string), Rule> rules)
    {
        rules[(Operators, "Movement Basic")] = (p, f) =>
        {
            p.Gravity = SourceSpace.ToResonite(f.Vector("gravity", Vector3.Zero));
            p.Drag = f.Float("drag");
        };
        rules[(Operators, "Radius Scale")] = (p, f) =>
        {
            float start = f.Float("start_time"), end = f.Float("end_time", 1f);
            float from = f.Float("radius_start_scale", 1f), to = f.Float("radius_end_scale", 1f);
            if (f.Bool("ease_in_and_out"))
            {
                p.Notes.Add("Radius Scale eases in and out, which is approximated by a straight line.");
            }

            // 0.5 is the neutral bias in real files; anything else bends the ramp, which a straight line does not show.
            if (f.Float("scale_bias", 0.5f) != 0.5f)
            {
                p.Notes.Add("Radius Scale has a scale bias other than 0.5, which is not applied (the ramp stays straight).");
            }

            p.SizeOverLife = CurveMath.Multiply(p.SizeOverLife, RampCurve(start, from, end, to));
        };
        rules[(Operators, "Alpha Fade and Decay")] = (p, f) =>
        {
            float startAlpha = f.Float("start_alpha", 1f), endAlpha = f.Float("end_alpha");
            float inStart = f.Float("start_fade_in_time"), inEnd = f.Float("end_fade_in_time", 0.5f);
            float outStart = f.Float("start_fade_out_time", 0.5f), outEnd = f.Float("end_fade_out_time", 1f);
            var curve = new List<CurvePoint> { new(inStart, startAlpha), new(inEnd, 1f), new(outStart, 1f), new(outEnd, endAlpha) };
            p.AlphaOverLife = CurveMath.Multiply(p.AlphaOverLife, CurveMath.Normalize(curve));
            if (outEnd < 1f)
            {
                p.Notes.Add($"Alpha Fade and Decay kills particles at {outEnd:0.##} of their life; the plan keeps the full lifetime and the alpha at {endAlpha:0.##}.");
            }
        };
        rules[(Operators, "Color Fade")] = (p, f) =>
        {
            Vector3 target = f.Color("color_fade", White).Rgb;
            float start = f.Float("fade_start_time"), end = f.Float("fade_end_time", 1f);
            if (f.Bool("ease_in_and_out", true))
            {
                p.Notes.Add("Color Fade eases in and out, which is approximated by a straight line.");
            }

            p.ColorFades.Add(new ColorFade(target, start, end));
        };
        rules[(Operators, "Alpha Fade In Random")] = (p, f) =>
        {
            float t = FadeTime(p, f, "fade in time min", "fade in time max", "fade in time exponent");
            p.AlphaOverLife = CurveMath.Multiply(p.AlphaOverLife, CurveMath.Normalize(new[] { new CurvePoint(0f, 0f), new CurvePoint(t, 1f) }));
        };
        rules[(Operators, "Alpha Fade Out Random")] = (p, f) =>
        {
            float t = FadeTime(p, f, "fade out time min", "fade out time max", "fade out time exponent");
            f.Bool("ease in and out", true);
            f.Float("fade bias", 0.5f);
            p.AlphaOverLife = CurveMath.Multiply(p.AlphaOverLife, CurveMath.Normalize(new[] { new CurvePoint(1f - t, 1f), new CurvePoint(1f, 0f) }));
            p.Notes.Add("Alpha Fade Out Random fades along a straight line; its easing and bias are not applied.");
        };
        rules[(Operators, "Rotation Spin Roll")] = (p, f) =>
        {
            float rate = f.Float("spin_rate_degrees");
            p.Spin = new FloatRange(p.Spin.Min + rate, p.Spin.Max + rate);
            if (f.Float("spin_rate_min") != 0f || f.Float("spin_stop_time") != 0f)
            {
                p.Notes.Add("Rotation Spin Roll has a minimum rate or a stop time, which are not applied (the spin keeps its full rate).");
            }
        };

        rules[(Operators, "Lifespan Decay")] = (_, _) => { };
        rules[(Operators, "Rotation Basic")] = (_, _) => { };
    }

    private static void AddRendererRules(Dictionary<(string, string), Rule> rules)
    {
        rules[(Renderers, "render_animated_sprites")] = (p, f) =>
        {
            p.Renderer = ParticleRendererKind.Billboard;
            p.SheetRate = f.Float("animation rate", 0.1f);
            p.SheetRateIsFps = f.Bool("use animation rate as FPS");
            p.SheetFitsLifetime = f.Bool("animation_fit_lifetime");
            if (f.Int("orientation_type") != 0)
            {
                p.Notes.Add("The sprites are not screen aligned in Source (orientation_type); the alignment is not mapped yet.");
            }
        };
        rules[(Renderers, "render_sprite_trail")] = (p, f) =>
        {
            p.Renderer = ParticleRendererKind.Trail;
            p.TrailLimits = (f.Float("min length") * SourceSpace.MetersPerUnit, f.Float("max length") * SourceSpace.MetersPerUnit);
            f.Float("animation rate", 0.1f);
            f.Float("length fade in time");
        };
        rules[(Renderers, "render_rope")] = (p, _) => p.Renderer = ParticleRendererKind.Rope;
        rules[(Renderers, "render_models")] = (p, _) => p.Renderer = ParticleRendererKind.ModelPlaceholder;
    }
}

/// <summary>The log lines about what a plan could not take over from the file. Engine free.</summary>
internal static class ParticleReport
{
    /// <summary>One line for the functions not converted and the parameters not read of a system, or null when there are none.</summary>
    public static string Describe(ParticlePlan plan)
    {
        var parts = new List<string>();
        if (plan.Unsupported.Count > 0)
        {
            string noun = plan.Unsupported.Count == 1 ? "function" : "functions";
            string names = string.Join(", ", plan.Unsupported.Select(u => $"{u.Name} ({u.List})"));
            parts.Add($"{plan.Unsupported.Count} {noun} not converted: {names}");
        }

        if (plan.Unread.Count > 0)
        {
            parts.Add("parameters not read: " + string.Join("; ", plan.Unread.Select(u => $"{u.Function}: {string.Join(", ", u.Names)}")));
        }

        return parts.Count == 0 ? null : $"Particle system '{plan.Name}': {string.Join("; ", parts)}";
    }

    /// <summary>The lines of a system and of all its children, parents first; systems with nothing to report are left out.</summary>
    public static IReadOnlyList<string> DescribeAll(ParticlePlan plan)
    {
        var lines = new List<string>();
        Add(plan, lines);
        return lines;
    }

    /// <summary>One line for every note of a system and of all its children, parents first.</summary>
    public static IReadOnlyList<string> DescribeNotes(ParticlePlan plan) =>
        plan.Notes.Select(note => $"Particle system '{plan.Name}': {note}")
            .Concat(plan.Children.SelectMany(child => DescribeNotes(child.Plan)))
            .ToList();

    private static void Add(ParticlePlan plan, List<string> lines)
    {
        if (Describe(plan) is { } line)
        {
            lines.Add(line);
        }

        foreach (ChildPlan child in plan.Children)
        {
            Add(child.Plan, lines);
        }
    }
}
