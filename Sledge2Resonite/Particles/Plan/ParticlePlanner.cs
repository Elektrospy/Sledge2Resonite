using Sledge2Resonite.Dmx;
using Sledge2Resonite.Pcf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Sledge2Resonite.Particles.Plan;

/// <summary>Reads the parameters of one function and remembers which ones were asked for, for the unread report.</summary>
internal sealed class FunctionReader
{
    private readonly HashSet<string> read = new(StringComparer.OrdinalIgnoreCase);

    public FunctionReader(PcfFunction function)
    {
        Function = function;
    }

    public PcfFunction Function { get; }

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

    /// <summary>The parameters of the function nothing asked for, in file order.</summary>
    public IReadOnlyList<string> Unread => Function.ParameterNames.Where(n => !read.Contains(n)).ToList();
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
    public static ParticlePlan PlanEffect(PcfFile file, PcfSystem root) => PlanTree(file, root, new HashSet<PcfSystem>(), 0);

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
                    Constraints => "Source traces constraints against the world, Resonite has no such data",
                    Forces => "forces are not mapped yet (stage 17e)",
                    _ => "no mapping rule yet",
                };
                plan.Unsupported.Add(new UnsupportedFunction(list, function.Name, reason));
                continue;
            }

            var reader = new FunctionReader(function);
            rule(plan, reader);
            IReadOnlyList<string> unread = reader.Unread;
            if (unread.Count > 0)
            {
                plan.Unread.Add(new UnreadParameters(list, function.Name, unread));
            }
        }
    }

    private static Dictionary<(string, string), Rule> BuildRules()
    {
        var rules = new Dictionary<(string, string), Rule>(new ListNameComparer());

        // Emitters
        rules[(Emitters, "emit_continuously")] = (p, f) =>
            p.Rates.Add(new EmissionRate(f.Float("emission_rate", 100f), f.Float("emission_start_time"), f.Float("emission_duration")));
        rules[(Emitters, "emit_instantaneously")] = (p, f) =>
            p.Bursts.Add(new Burst(f.Int("num_to_emit", 100), f.Float("emission_start_time")));

        // Initializers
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
            p.Alpha = new FloatRange(MathF.Min(min, max), MathF.Max(min, max));
        };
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
        rules[(Initializers, "Position Within Sphere Random")] = (p, f) =>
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
        };
        rules[(Initializers, "Position Within Box Random")] = (p, f) =>
        {
            if (p.Shape.Kind != EmissionShapeKind.Point)
            {
                p.Notes.Add("A second emission shape was found; the last one is used.");
            }

            Vector3 a = SourceSpace.ToResonite(f.Vector("min", Vector3.Zero)), b = SourceSpace.ToResonite(f.Vector("max", Vector3.Zero));
            p.Shape = new EmissionShape(EmissionShapeKind.Box, 0, 0, Vector3.Min(a, b), Vector3.Max(a, b));
        };

        // Operators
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

        // Functions that need no rule of their own: the plan already covers what they do.
        rules[(Operators, "Lifespan Decay")] = (_, _) => { };
        rules[(Operators, "Rotation Basic")] = (_, _) => { };

        // Renderers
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
        rules[(Renderers, "render_sprite_trail")] = (p, _) => p.Renderer = ParticleRendererKind.Trail;
        rules[(Renderers, "render_rope")] = (p, _) => p.Renderer = ParticleRendererKind.Rope;
        rules[(Renderers, "render_models")] = (p, _) => p.Renderer = ParticleRendererKind.ModelPlaceholder;

        return rules;
    }

    private static List<CurvePoint> RampCurve(float start, float from, float end, float to)
    {
        var points = new List<CurvePoint>();
        if (start > 0f)
        {
            points.Add(new CurvePoint(0f, from));
        }

        points.Add(new CurvePoint(start, from));
        points.Add(new CurvePoint(end, to));
        if (end < 1f)
        {
            points.Add(new CurvePoint(1f, to));
        }

        return CurveMath.Normalize(points);
    }

    private static void NoteExponent(ParticlePlan plan, FunctionReader f, string parameter, string function)
    {
        float exponent = f.Float(parameter, 1f);
        if (exponent != 1f)
        {
            plan.Notes.Add($"{function} has a random exponent of {exponent:0.##}; the values are spread evenly instead.");
        }
    }

    /// <summary>Function names compare without regard to case, as Source looks them up.</summary>
    private sealed class ListNameComparer : IEqualityComparer<(string List, string Name)>
    {
        public bool Equals((string List, string Name) x, (string List, string Name) y) =>
            string.Equals(x.List, y.List, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string List, string Name) value) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(value.List), StringComparer.OrdinalIgnoreCase.GetHashCode(value.Name ?? string.Empty));
    }
}

/// <summary>One log line per system about what the plan could not convert, in the style of <c>UnreadParameterReport</c>.</summary>
internal static class ParticleReport
{
    public const int MaxListed = 20;

    /// <summary>The line for one system (children not included), or null when everything was converted.</summary>
    public static string Describe(ParticlePlan plan)
    {
        var parts = new List<string>();
        if (plan.Unsupported.Count > 0)
        {
            string listed = string.Join(", ", plan.Unsupported.Take(MaxListed).Select(u => $"{u.Name} ({u.List})"));
            string more = plan.Unsupported.Count > MaxListed ? $" and {plan.Unsupported.Count - MaxListed} more" : string.Empty;
            string noun = plan.Unsupported.Count == 1 ? "function" : "functions";
            parts.Add($"{plan.Unsupported.Count} {noun} not converted: {listed}{more}");
        }

        if (plan.Unread.Count > 0)
        {
            string listed = string.Join("; ", plan.Unread.Take(MaxListed).Select(u => $"{u.Function}: {string.Join(", ", u.Names)}"));
            string more = plan.Unread.Count > MaxListed ? $" and {plan.Unread.Count - MaxListed} more functions" : string.Empty;
            parts.Add($"parameters not read: {listed}{more}");
        }

        return parts.Count == 0 ? null : $"Particle system '{plan.Name}': {string.Join(". ", parts)}";
    }

    /// <summary>The lines for a system and all its children, parents first.</summary>
    public static IReadOnlyList<string> DescribeAll(ParticlePlan plan)
    {
        var lines = new List<string>();
        Collect(plan, lines);
        return lines;
    }

    private static void Collect(ParticlePlan plan, List<string> lines)
    {
        string line = Describe(plan);
        if (line != null)
        {
            lines.Add(line);
        }

        foreach (ChildPlan child in plan.Children)
        {
            Collect(child.Plan, lines);
        }
    }
}
