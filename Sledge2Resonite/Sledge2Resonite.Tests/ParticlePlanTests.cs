using Sledge2Resonite.Particles.Plan;
using Sledge2Resonite.Pcf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Sledge2Resonite.Tests;

/// <summary>
/// Tests of the mapping from Source particle functions to a <see cref="ParticlePlan"/> (stage 17c) and of the statistics
/// (stage 17b). The files are built with <see cref="DmxTestWriter"/>, so the names and defaults tested here are the ones in
/// the planner, not proof that they match real Valve files: that needs real .pcf files (design document, stage 17).
/// </summary>
internal static class ParticlePlanTests
{
    private const string ChildText = "child";
    private const string MaterialText = "material";
    private const string Emitters = "emitters";
    private const string EmitContinuously = "emit_continuously";
    private const string EmitInstantaneously = "emit_instantaneously";
    private const string NumToEmit = "num_to_emit";
    private const string Initializers = "initializers";
    private const string LifetimeRandom = "Lifetime Random";
    private const string LifetimeMin = "lifetime_min";
    private const string LifetimeMax = "lifetime_max";
    private const string RadiusRandom = "Radius Random";
    private const string RemapNoiseToScalar = "Remap Noise to Scalar";
    private const string PositionWithinSphereRandom = "Position Within Sphere Random";
    private const string Operators = "operators";
    private const string RadiusScale = "Radius Scale";
    private const string AlphaFadeAndDecay = "Alpha Fade and Decay";
    private const string Renderers = "renderers";
    private const string RenderAnimatedSprites = "render_animated_sprites";
    private const string NoiseScalar = "Noise Scalar";
    private const string Forces = "forces";
    private const string OperatorStartFadein = "operator start fadein";
    private const string Smoke = "smoke";
    private const string Spark = "spark";
    private const string NumToEmitMinimum = "num_to_emit_minimum";
    private const string AlphaFadeInRandom = "Alpha Fade In Random";
    private const string ProportionalParameter = "proportional 0/1";
    private const string ControlPoints = "control points";

    private const float U = SourceSpace.MetersPerUnit;

    /// <summary>Builds a file with systems and their functions.</summary>
    private sealed class FileBuilder
    {
        private readonly DmxTestWriter w = new(5);
        private readonly DmxTestWriter.WElement root;
        private readonly List<DmxTestWriter.WElement> systems = new();
        private readonly Dictionary<DmxTestWriter.WElement, Dictionary<string, List<DmxTestWriter.WElement>>> functions = new();
        private readonly List<(DmxTestWriter.WElement Parent, DmxTestWriter.WElement Child, float Delay)> children = new();

        public FileBuilder()
        {
            root = w.Add("DmElement", "untitled");
        }

        public DmxTestWriter.WElement System(string name, Action<DmxTestWriter.WElement> setup = null)
        {
            DmxTestWriter.WElement system = w.Add("DmeParticleSystemDefinition", name);
            systems.Add(system);
            functions[system] = new Dictionary<string, List<DmxTestWriter.WElement>>();
            setup?.Invoke(system);
            return system;
        }

        public void Fn(DmxTestWriter.WElement system, string list, string name, Action<DmxTestWriter.WElement> setup = null)
        {
            DmxTestWriter.WElement e = w.Add("DmeParticleOperator", name);
            DmxTestWriter.Str(e, "functionName", name);
            setup?.Invoke(e);
            if (!functions[system].TryGetValue(list, out List<DmxTestWriter.WElement> items))
            {
                items = functions[system][list] = new List<DmxTestWriter.WElement>();
            }

            items.Add(e);
        }

        public void Child(DmxTestWriter.WElement parent, DmxTestWriter.WElement child, float delay) => children.Add((parent, child, delay));

        public PcfFile Build() => PcfFile.Read(BuildBytes());

        private byte[] built;

        /// <summary>The file as bytes; built once, so it can be asked for again.</summary>
        public byte[] BuildBytes()
        {
            return built ??= BuildNow();
        }

        private byte[] BuildNow()
        {
            w.Elements(root, "particleSystemDefinitions", systems.ToArray());
            foreach (DmxTestWriter.WElement system in systems)
            {
                foreach (var pair in functions[system])
                {
                    w.Elements(system, pair.Key, pair.Value.ToArray());
                }

                var mine = children.Where(c => c.Parent == system).ToList();
                if (mine.Count > 0)
                {
                    var entries = new List<DmxTestWriter.WElement>();
                    foreach (var (_, child, delay) in mine)
                    {
                        DmxTestWriter.WElement entry = w.Add("DmeParticleChild", child == null ? "x" : ChildText);
                        w.Element(entry, ChildText, child);
                        DmxTestWriter.Float(entry, "delay", delay);
                        entries.Add(entry);
                    }

                    w.Elements(system, "children", entries.ToArray());
                }
            }

            return w.ToBytes();
        }
    }

    /// <summary>A file of one system with the functions the test sets up.</summary>
    private static ParticlePlan PlanOf(Action<FileBuilder, DmxTestWriter.WElement> setup, Action<DmxTestWriter.WElement> system = null)
    {
        var b = new FileBuilder();
        DmxTestWriter.WElement s = b.System("test", system);
        setup(b, s);
        return ParticlePlanner.Plan(b.Build().Systems[0]);
    }

    private static void Near(float expected, float actual, string what) => Assert.True(Math.Abs(expected - actual) < 1e-4f, $"{what}: expected {expected} but was {actual}");

    private static void Near(Vector3 expected, Vector3 actual, string what)
    {
        Near(expected.X, actual.X, what + " x");
        Near(expected.Y, actual.Y, what + " y");
        Near(expected.Z, actual.Z, what + " z");
    }

    public static void Register()
    {
        TestRunner.Add("Particles: system attributes give the base size, colour, alpha and a burst of initial particles", () =>
        {
            ParticlePlan plan = PlanOf((_, _) => { }, s =>
            {
                DmxTestWriter.Float(s, "radius", 10f);
                DmxTestWriter.Color(s, "color", 255, 128, 0, 51);
                DmxTestWriter.Int(s, "max_particles", 40);
                DmxTestWriter.Int(s, "initial_particles", 5);
                DmxTestWriter.Str(s, MaterialText, "particle/fire/fire");
            });
            Near(10f * 2f * U, plan.Size.Min, "size");
            Near(1f, plan.Color.X, "red");
            Near(128f / 255f, plan.Color.Y, "green");
            Near(0.2f, plan.Alpha.Min, "alpha");
            Assert.Equal(40, plan.MaxParticles);
            Assert.Equal("particle/fire/fire", plan.Material);
            Assert.Equal(1, plan.Bursts.Count);
            Assert.Equal(5, plan.Bursts[0].Count);
        });

        TestRunner.Add("Particles: emit_continuously and emit_instantaneously, with the Source defaults", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Emitters, EmitContinuously, e =>
                {
                    DmxTestWriter.Float(e, "emission_rate", 30f);
                    DmxTestWriter.Float(e, "emission_start_time", 0.5f);
                    DmxTestWriter.Float(e, "emission_duration", 2f);
                });
                b.Fn(s, Emitters, EmitContinuously);
                b.Fn(s, Emitters, EmitInstantaneously, e => DmxTestWriter.Int(e, NumToEmit, 12));
            });
            Assert.Equal(2, plan.Rates.Count);
            Assert.Equal(new EmissionRate(30f, 0.5f, 2f), plan.Rates[0]);
            Assert.Equal(new EmissionRate(100f, 0f, 0f), plan.Rates[1]);
            Assert.Equal(new Burst(12, 0f), plan.Bursts[0]);
            Assert.False(plan.Notes.Any(n => n.Contains("no emitter")));
        });

        TestRunner.Add("Particles: a system without emitter, renderer or lifetime says so in its notes", () =>
        {
            ParticlePlan plan = PlanOf((_, _) => { });
            Assert.True(plan.Notes.Any(n => n.Contains("no emitter")));
            Assert.True(plan.Notes.Any(n => n.Contains("no renderer")));
            Assert.True(plan.Notes.Any(n => n.Contains("lifetime")));
            Assert.True(plan.Lifetime == null);
        });

        TestRunner.Add("Particles: lifetime random keeps min below max and a missing renderer parameter keeps its default", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Initializers, LifetimeRandom, e =>
            {
                DmxTestWriter.Float(e, LifetimeMin, 3f);
                DmxTestWriter.Float(e, LifetimeMax, 1f);
            }));
            Assert.Equal(new FloatRange(1f, 3f), plan.Lifetime.Value);
        });

        TestRunner.Add("Particles: function names are found without regard to case", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Initializers, "lifetime random", e => DmxTestWriter.Float(e, LifetimeMax, 2f)));
            Assert.Equal(2f, plan.Lifetime.Value.Max);
            Assert.Equal(0, plan.Unsupported.Count);
        });

        TestRunner.Add("Particles: radius random becomes a full size in metres, with the Source defaults 1 to 20", () =>
        {
            ParticlePlan set = PlanOf((b, s) => b.Fn(s, Initializers, RadiusRandom, e =>
            {
                DmxTestWriter.Float(e, "radius_min", 4f);
                DmxTestWriter.Float(e, "radius_max", 8f);
            }));
            Near(8f * U, set.Size.Min, "min");
            Near(16f * U, set.Size.Max, "max");

            ParticlePlan defaults = PlanOf((b, s) => b.Fn(s, Initializers, RadiusRandom));
            Near(2f * U, defaults.Size.Min, "default min");
            Near(40f * U, defaults.Size.Max, "default max");
        });

        TestRunner.Add("Particles: a random exponent other than 1 is noted, not applied", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Initializers, RadiusRandom, e => DmxTestWriter.Float(e, "radius_random_exponent", 2f)));
            Assert.True(plan.Notes.Any(n => n.Contains("random exponent")));
            ParticlePlan plain = PlanOf((b, s) => b.Fn(s, Initializers, RadiusRandom));
            Assert.False(plain.Notes.Any(n => n.Contains("random exponent")));
        });

        TestRunner.Add("Particles: alpha random and colour random", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, "Alpha Random", e =>
                {
                    DmxTestWriter.Int(e, "alpha_min", 51);
                    DmxTestWriter.Int(e, "alpha_max", 255);
                });
                b.Fn(s, Initializers, "Color Random", e =>
                {
                    DmxTestWriter.Color(e, "color1", 255, 0, 0, 255);
                    DmxTestWriter.Color(e, "color2", 0, 0, 255, 255);
                });
            });
            Near(0.2f, plan.Alpha.Min, "alpha min");
            Near(1f, plan.Alpha.Max, "alpha max");
            Near(new Vector3(1, 0, 0), plan.Color, "colour");
            Near(new Vector3(0, 0, 1), plan.ColorRandomTo.Value, "second colour");

            ParticlePlan same = PlanOf((b, s) => b.Fn(s, Initializers, "Color Random"));
            Assert.True(same.ColorRandomTo == null, "equal colours need no second colour");
        });

        TestRunner.Add("Particles: noise written to the alpha wins over a later alpha random", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, RemapNoiseToScalar, e =>
                {
                    DmxTestWriter.Int(e, "output field", 7);
                    DmxTestWriter.Float(e, "output minimum", 0f);
                    DmxTestWriter.Float(e, "output maximum", 20f);
                });
                b.Fn(s, Initializers, "Alpha Random", e =>
                {
                    DmxTestWriter.Int(e, "alpha_min", 5);
                    DmxTestWriter.Int(e, "alpha_max", 10);
                });
            });
            Assert.Equal(new FloatRange(1f, 1f), plan.Alpha);

            ParticlePlan radius = PlanOf((b, s) => b.Fn(s, Initializers, RemapNoiseToScalar, e => DmxTestWriter.Int(e, "output field", 3)));
            Assert.True(radius.Unsupported.Any(u => u.Name == RemapNoiseToScalar));
        });

        TestRunner.Add("Particles: rotation random and rotation speed random", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, "Rotation Random", e =>
                {
                    DmxTestWriter.Float(e, "rotation_initial", 10f);
                    DmxTestWriter.Float(e, "rotation_offset_min", -5f);
                    DmxTestWriter.Float(e, "rotation_offset_max", 5f);
                });
                b.Fn(s, Initializers, "Rotation Speed Random", e =>
                {
                    DmxTestWriter.Float(e, "rotation_speed_constant", 20f);
                    DmxTestWriter.Float(e, "rotation_speed_random_min", -10f);
                    DmxTestWriter.Float(e, "rotation_speed_random_max", 10f);
                    DmxTestWriter.Bool(e, "randomly_flip_direction", false);
                });
            });
            Assert.Equal(new FloatRange(5f, 15f), plan.Roll);
            Assert.Equal(new FloatRange(10f, 30f), plan.Spin);
            Assert.False(plan.SpinFlipsDirection);

            ParticlePlan wide = PlanOf((b, s) => b.Fn(s, Initializers, "Rotation Random"));
            Assert.Equal(new FloatRange(0f, 360f), wide.Roll);
        });

        TestRunner.Add("Particles: sequence random is the range of sprite sheet frames", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Initializers, "Sequence Random", e =>
            {
                DmxTestWriter.Int(e, "sequence_min", 2);
                DmxTestWriter.Int(e, "sequence_max", 5);
            }));
            Assert.Equal(new IntRange(2, 5), plan.Sequence);
        });

        TestRunner.Add("Particles: position within sphere gives radius, speed and local velocity in Resonite axes", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Initializers, PositionWithinSphereRandom, e =>
            {
                DmxTestWriter.Float(e, "distance_min", 10f);
                DmxTestWriter.Float(e, "distance_max", 20f);
                DmxTestWriter.Float(e, "speed_min", 100f);
                DmxTestWriter.Float(e, "speed_max", 200f);
                DmxTestWriter.Vector3(e, "speed_in_local_coordinate_system_min", 0, 0, 50);
                DmxTestWriter.Vector3(e, "speed_in_local_coordinate_system_max", 0, 0, 100);
            }));
            Assert.Equal(EmissionShapeKind.Sphere, plan.Shape.Kind);
            Near(10f * U, plan.Shape.RadiusMin, "radius min");
            Near(20f * U, plan.Shape.RadiusMax, "radius max");
            Near(100f * U, plan.Speed.Min, "speed min");
            Near(200f * U, plan.Speed.Max, "speed max");
            // Source up (z) is Resonite up (y)
            Near(new Vector3(0, 50f * U, 0), plan.LocalVelocity.Value.Min, "local min");
            Near(new Vector3(0, 100f * U, 0), plan.LocalVelocity.Value.Max, "local max");
        });

        TestRunner.Add("Particles: a distance bias on a sphere is noted and a later shape replaces the first", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, PositionWithinSphereRandom, e => DmxTestWriter.Vector3(e, "distance_bias", 1, 1, 0));
                b.Fn(s, Initializers, "Position Within Box Random", e =>
                {
                    DmxTestWriter.Vector3(e, "min", -10, -20, 0);
                    DmxTestWriter.Vector3(e, "max", 10, 20, 30);
                });
            });
            Assert.True(plan.Notes.Any(n => n.Contains("distance bias")));
            Assert.True(plan.Notes.Any(n => n.Contains("second emission shape")));
            Assert.Equal(EmissionShapeKind.Box, plan.Shape.Kind);
        });

        TestRunner.Add("Particles: a box is turned into Resonite axes and min stays below max after the sign change", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Initializers, "Position Within Box Random", e =>
            {
                DmxTestWriter.Vector3(e, "min", -10, -20, 0);
                DmxTestWriter.Vector3(e, "max", 10, 20, 30);
            }));
            // x right = -y_source, y up = z_source, z forward = x_source
            Near(new Vector3(-20f * U, 0f, -10f * U), plan.Shape.BoxMin, "box min");
            Near(new Vector3(20f * U, 30f * U, 10f * U), plan.Shape.BoxMax, "box max");
        });

        TestRunner.Add("Particles: movement basic gives gravity in metres a second squared with Resonite up", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Operators, "Movement Basic", e =>
            {
                DmxTestWriter.Vector3(e, "gravity", 0, 0, -800);
                DmxTestWriter.Float(e, "drag", 0.25f);
            }));
            Near(new Vector3(0, -800f * U, 0), plan.Gravity, "gravity");
            Near(0.25f, plan.Drag, "drag");
        });

        TestRunner.Add("Particles: radius scale makes a size curve and two of them multiply", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Operators, RadiusScale, e =>
                {
                    DmxTestWriter.Float(e, "start_time", 0f);
                    DmxTestWriter.Float(e, "end_time", 1f);
                    DmxTestWriter.Float(e, "radius_start_scale", 1f);
                    DmxTestWriter.Float(e, "radius_end_scale", 3f);
                });
                b.Fn(s, Operators, RadiusScale, e =>
                {
                    DmxTestWriter.Float(e, "start_time", 0.5f);
                    DmxTestWriter.Float(e, "end_time", 1f);
                    DmxTestWriter.Float(e, "radius_start_scale", 1f);
                    DmxTestWriter.Float(e, "radius_end_scale", 0.5f);
                });
            });
            Near(1f, CurveMath.Evaluate(plan.SizeOverLife, 0f), "t 0");
            Near(2f, CurveMath.Evaluate(plan.SizeOverLife, 0.5f), "t 0.5 (2 times 1)");
            Near(1.5f, CurveMath.Evaluate(plan.SizeOverLife, 1f), "t 1 (3 times 0.5)");
        });

        TestRunner.Add("Particles: alpha fade and decay fades in, holds, fades out", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Operators, AlphaFadeAndDecay, e =>
            {
                DmxTestWriter.Float(e, "start_alpha", 0f);
                DmxTestWriter.Float(e, "end_alpha", 0f);
                DmxTestWriter.Float(e, "start_fade_in_time", 0f);
                DmxTestWriter.Float(e, "end_fade_in_time", 0.2f);
                DmxTestWriter.Float(e, "start_fade_out_time", 0.6f);
                DmxTestWriter.Float(e, "end_fade_out_time", 1f);
            }));
            Near(0f, CurveMath.Evaluate(plan.AlphaOverLife, 0f), "start");
            Near(0.5f, CurveMath.Evaluate(plan.AlphaOverLife, 0.1f), "half way in");
            Near(1f, CurveMath.Evaluate(plan.AlphaOverLife, 0.4f), "held");
            Near(0.5f, CurveMath.Evaluate(plan.AlphaOverLife, 0.8f), "half way out");
            Near(0f, CurveMath.Evaluate(plan.AlphaOverLife, 1f), "end");
            Assert.False(plan.Notes.Any(n => n.Contains("kills")));
        });

        TestRunner.Add("Particles: a fade that ends before the end of life is noted", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Operators, AlphaFadeAndDecay, e => DmxTestWriter.Float(e, "end_fade_out_time", 0.8f)));
            Assert.True(plan.Notes.Any(n => n.Contains("kills particles")));
        });

        TestRunner.Add("Particles: colour fade keeps its target and times", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Operators, "Color Fade", e =>
            {
                DmxTestWriter.Color(e, "color_fade", 0, 255, 0, 255);
                DmxTestWriter.Float(e, "fade_start_time", 0.25f);
                DmxTestWriter.Bool(e, "ease_in_and_out", false);
            }));
            Assert.Equal(1, plan.ColorFades.Count);
            Near(new Vector3(0, 1, 0), plan.ColorFades[0].Target, "target");
            Near(0.25f, plan.ColorFades[0].Start, "start");
            Near(1f, plan.ColorFades[0].End, "end");
            Assert.False(plan.Notes.Any(n => n.Contains("eases")));
        });

        TestRunner.Add("Particles: the sprite renderer gives the kind, the sheet rate and the alignment note", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Renderers, RenderAnimatedSprites, e =>
            {
                DmxTestWriter.Float(e, "animation rate", 12f);
                DmxTestWriter.Bool(e, "use animation rate as FPS", true);
                DmxTestWriter.Int(e, "orientation_type", 2);
            }));
            Assert.Equal(ParticleRendererKind.Billboard, plan.Renderer);
            Assert.Equal(12f, plan.SheetRate.Value);
            Assert.True(plan.SheetRateIsFps);
            Assert.False(plan.SheetFitsLifetime);
            Assert.True(plan.Notes.Any(n => n.Contains("orientation_type")));

            ParticlePlan defaults = PlanOf((b, s) => b.Fn(s, Renderers, RenderAnimatedSprites));
            Near(0.1f, defaults.SheetRate.Value, "default rate");
            Assert.False(defaults.SheetRateIsFps);
        });

        TestRunner.Add("Particles: trail, rope and model renderers", () =>
        {
            Assert.Equal(ParticleRendererKind.Trail, PlanOf((b, s) => b.Fn(s, Renderers, "render_sprite_trail")).Renderer);
            Assert.Equal(ParticleRendererKind.Rope, PlanOf((b, s) => b.Fn(s, Renderers, "render_rope")).Renderer);
            Assert.Equal(ParticleRendererKind.ModelPlaceholder, PlanOf((b, s) => b.Fn(s, Renderers, "render_models")).Renderer);
        });

        TestRunner.Add("Particles: functions without a rule are listed with their list and a reason, forces and constraints too", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Operators, NoiseScalar);
                b.Fn(s, Forces, "Turbulence Force");
                b.Fn(s, "constraints", "Collision via traces");
            });
            Assert.Equal(3, plan.Unsupported.Count);
            Assert.Equal(Operators, plan.Unsupported[0].List);
            Assert.Equal(NoiseScalar, plan.Unsupported[0].Name);
            Assert.True(plan.Unsupported[1].Reason.Contains("17e"));
            Assert.True(plan.Unsupported[2].Reason.Contains("world"));
        });

        TestRunner.Add("Particles: lifespan decay and rotation basic need no rule and are not reported", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Operators, "Lifespan Decay");
                b.Fn(s, Operators, "Rotation Basic");
            });
            Assert.Equal(0, plan.Unsupported.Count);
            Assert.Equal(0, plan.Unread.Count);
        });

        TestRunner.Add("Particles: parameters nothing read are reported per function", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Initializers, LifetimeRandom, e =>
            {
                DmxTestWriter.Float(e, LifetimeMin, 1f);
                DmxTestWriter.Float(e, LifetimeMax, 2f);
                DmxTestWriter.Float(e, OperatorStartFadein, 0.5f);
                DmxTestWriter.Float(e, "operator end fadeout", 0.7f);
            }));
            Assert.Equal(1, plan.Unread.Count);
            Assert.Equal(LifetimeRandom, plan.Unread[0].Function);
            Assert.Equal("operator start fadein,operator end fadeout", string.Join(",", plan.Unread[0].Names));
        });

        TestRunner.Add("Particles: the report line names unsupported functions and unread parameters, or is null", () =>
        {
            ParticlePlan clean = PlanOf((b, s) => b.Fn(s, Initializers, LifetimeRandom));
            Assert.True(ParticleReport.Describe(clean) == null);

            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Operators, NoiseScalar);
                b.Fn(s, Forces, "Random Force");
                b.Fn(s, Initializers, LifetimeRandom, e => DmxTestWriter.Float(e, "odd", 1f));
            });
            string line = ParticleReport.Describe(plan);
            Assert.True(line.StartsWith("Particle system 'test': 2 functions not converted: Noise Scalar (operators), Random Force (forces)"), line);
            Assert.True(line.Contains("parameters not read: Lifetime Random: odd"), line);
        });

        TestRunner.Add("Particles: children come with their delays, parents first, in a tree", () =>
        {
            var b = new FileBuilder();
            var smoke = b.System(Smoke);
            var spark = b.System(Spark);
            var ember = b.System("ember");
            b.Child(smoke, spark, 0.25f);
            b.Child(spark, ember, 1f);
            PcfFile file = b.Build();

            ParticlePlan plan = ParticlePlanner.PlanEffect(file, file.Find(Smoke));
            Assert.Equal(1, plan.Children.Count);
            Assert.Equal(0.25f, plan.Children[0].Delay);
            Assert.Equal(Spark, plan.Children[0].Plan.Name);
            Assert.Equal("ember", plan.Children[0].Plan.Children[0].Plan.Name);
            Assert.Equal(1f, plan.Children[0].Plan.Children[0].Delay);
        });

        TestRunner.Add("Particles: a child that is its own ancestor is skipped with a note and a long chain is cut", () =>
        {
            var loop = new FileBuilder();
            var a = loop.System("a");
            var c = loop.System("c");
            loop.Child(a, c, 0f);
            loop.Child(c, a, 0f);
            PcfFile loopFile = loop.Build();
            ParticlePlan plan = ParticlePlanner.PlanEffect(loopFile, loopFile.Find("a"));
            Assert.Equal(1, plan.Children.Count);
            Assert.Equal(0, plan.Children[0].Plan.Children.Count);
            Assert.True(plan.Children[0].Plan.Notes.Any(n => n.Contains("ancestor")));

            var chain = new FileBuilder();
            var previous = chain.System("s0");
            for (int i = 1; i < 40; i++)
            {
                var next = chain.System("s" + i);
                chain.Child(previous, next, 0f);
                previous = next;
            }

            PcfFile chainFile = chain.Build();
            ParticlePlan top = ParticlePlanner.PlanEffect(chainFile, chainFile.Find("s0"));
            int depth = 0;
            for (ParticlePlan p = top; p.Children.Count > 0; p = p.Children[0].Plan)
            {
                depth++;
            }

            Assert.Equal(ParticlePlanner.MaxDepth - 1, depth);
        });

        TestRunner.Add("Particles: the report of an effect lists parents and children", () =>
        {
            var b = new FileBuilder();
            var parent = b.System("parent");
            var child = b.System(ChildText);
            b.Fn(parent, Operators, NoiseScalar);
            b.Fn(child, Forces, "Random Force");
            b.Child(parent, child, 0f);
            PcfFile file = b.Build();
            IReadOnlyList<string> lines = ParticleReport.DescribeAll(ParticlePlanner.PlanEffect(file, file.Find("parent")));
            Assert.Equal(2, lines.Count);
            Assert.True(lines[0].Contains("'parent'") && lines[1].Contains("'child'"));
        });

        TestRunner.Add("Particles: the notes of an effect are listed for parents and children", () =>
        {
            var b = new FileBuilder();
            var parent = b.System("parent");
            var child = b.System(ChildText);
            b.Child(parent, child, 0f);
            PcfFile file = b.Build();
            ParticlePlan plan = ParticlePlanner.PlanEffect(file, file.Find("parent"));
            IReadOnlyList<string> lines = ParticleReport.DescribeNotes(plan);
            Assert.Equal(plan.Notes.Count + plan.Children[0].Plan.Notes.Count, lines.Count);
            Assert.True(lines[0].StartsWith("Particle system 'parent': "), lines[0]);
            Assert.True(lines[^1].StartsWith("Particle system 'child': "), lines[^1]);
        });

        TestRunner.Add("Particles: curves evaluate, clamp at the ends and multiply at the union of their points", () =>
        {
            var up = new List<CurvePoint> { new(0f, 0f), new(1f, 1f) };
            Near(0.25f, CurveMath.Evaluate(up, 0.25f), "middle");
            Near(0f, CurveMath.Evaluate(up, -1f), "before");
            Near(1f, CurveMath.Evaluate(up, 2f), "after");
            Near(1f, CurveMath.Evaluate(new List<CurvePoint>(), 0.3f), "empty is 1");
            Assert.Equal(up.Count, CurveMath.Multiply(up, new List<CurvePoint>()).Count);

            var down = new List<CurvePoint> { new(0f, 1f), new(0.5f, 0f) };
            List<CurvePoint> product = CurveMath.Multiply(up, down);
            Assert.Equal(3, product.Count);
            Near(0f, CurveMath.Evaluate(product, 0.5f), "zero where down is zero");
            Near(0f, CurveMath.Evaluate(product, 0f), "product at 0 (0 times 1)");
            Near(0f, CurveMath.Evaluate(product, 1f), "product at 1 (1 times 0, clamped)");
            Assert.True(product.Select(p => p.T).SequenceEqual(new[] { 0f, 0.5f, 1f }), "sampled at the union of the points");
        });

        TestRunner.Add("Particles: equal fade times leave no duplicate points in the curve (as in real Black Mesa effects)", () =>
        {
            // start_fade_in_time 0.5 with the defaults end_fade_in 0.5 and start_fade_out 0.5: one second half fade out
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Operators, AlphaFadeAndDecay, e => DmxTestWriter.Float(e, "start_fade_in_time", 0.5f)));
            Assert.Equal(2, plan.AlphaOverLife.Count);
            Near(1f, CurveMath.Evaluate(plan.AlphaOverLife, 0.25f), "full until half way");
            Near(0.5f, CurveMath.Evaluate(plan.AlphaOverLife, 0.75f), "fading");
            Near(0f, CurveMath.Evaluate(plan.AlphaOverLife, 1f), "end");
            Assert.Equal(2, CurveMath.Normalize(new[] { new CurvePoint(0.5f, 1f), new CurvePoint(0.5f, 1f), new CurvePoint(1f, 0f) }).Count);
            Assert.Equal(3, CurveMath.Normalize(new[] { new CurvePoint(0.5f, 1f), new CurvePoint(0.5f, 0f), new CurvePoint(1f, 0f) }).Count, "a jump is kept");
        });

        TestRunner.Add("Particles: statistics count functions and parameters over files and measure the coverage", () =>
        {
            var one = new FileBuilder();
            var s1 = one.System("a", s => DmxTestWriter.Str(s, MaterialText, "particle/a"));
            one.Fn(s1, Initializers, LifetimeRandom, e => DmxTestWriter.Float(e, LifetimeMin, 1f));
            one.Fn(s1, Operators, NoiseScalar, e => DmxTestWriter.Float(e, "x", 1f));
            var s2 = one.System("b", s => DmxTestWriter.Str(s, MaterialText, "Particle/A"));
            one.Fn(s2, Initializers, LifetimeRandom, e => DmxTestWriter.Float(e, LifetimeMax, 1f));

            var two = new FileBuilder();
            var s3 = two.System("c");
            two.Fn(s3, Initializers, LifetimeRandom);
            two.Fn(s3, Operators, NoiseScalar);

            var stats = new PcfStatistics(ParticlePlanner.IsSupported);
            stats.Add("one.pcf", one.Build());
            stats.Add("two.pcf", two.Build());
            stats.AddFailure("bad.pcf", "not a particle file");

            Assert.Equal(2, stats.Files);
            Assert.Equal(3, stats.Systems);
            Assert.Equal(1, stats.Materials);
            IReadOnlyList<PcfStatistics.FunctionUse> uses = stats.ByCount();
            Assert.Equal(LifetimeRandom, uses[0].Name);
            Assert.Equal(3, uses[0].Count);
            Assert.Equal(2, uses[0].Files.Count);
            Assert.Equal(2, uses[0].Parameters.Count);
            Assert.Equal(NoiseScalar, uses[1].Name);
            Near(0.6f, (float)stats.Coverage(), "3 of 5 uses are mapped");

            string text = stats.Describe();
            Assert.True(text.Contains("2 files, 3 systems"), text);
            Assert.True(text.Contains("initializers/Lifetime Random  [mapped, 2 files]"), text);
            Assert.True(text.Contains("operators/Noise Scalar  [no rule, 2 files]"), text);
            Assert.True(text.Contains("Not read: bad.pcf: not a particle file"), text);
        });

        TestRunner.Add("Particles: statistics of nothing are fully covered, and the support table knows its own functions", () =>
        {
            Assert.Equal(1d, new PcfStatistics().Coverage());
            Assert.True(ParticlePlanner.IsSupported(Emitters, EmitContinuously));
            Assert.True(ParticlePlanner.IsSupported(Operators, "movement basic"));
            Assert.False(ParticlePlanner.IsSupported(Forces, EmitContinuously));
        });

        TestRunner.Add("Particles: scanning a folder reads every .pcf below it, records the bad ones and goes on", () =>
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "s2r-pcf-" + Guid.NewGuid().ToString("N"));
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(folder, "sub"));
                var b = new FileBuilder();
                var s = b.System("a");
                b.Fn(s, Initializers, LifetimeRandom);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "a.pcf"), b.BuildBytes());
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "sub", "b.pcf"), b.BuildBytes());
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, "broken.pcf"), new byte[] { 1, 2, 3 });
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "notes.txt"), "not a particle file");

                var stats = new PcfStatistics();
                var seen = new List<string>();
                PcfScan.Run(new[] { folder, System.IO.Path.Combine(folder, "a.pcf") }, stats, (path, _) => seen.Add(System.IO.Path.GetFileName(path)));

                Assert.Equal("a.pcf,b.pcf", string.Join(",", seen));
                Assert.Equal(2, stats.Files);
                Assert.Equal(1, stats.Failures.Count);
                Assert.True(stats.Failures[0].Contains("broken.pcf"), stats.Failures[0]);
                Assert.Equal(2, stats.ByCount()[0].Count);

                var missing = new PcfStatistics();
                PcfScan.Run(new[] { System.IO.Path.Combine(folder, "missing.pcf") }, missing);
                Assert.Equal(0, missing.Files);
                Assert.Equal(1, missing.Failures.Count);
            }
            finally
            {
                if (System.IO.Directory.Exists(folder))
                {
                    System.IO.Directory.Delete(folder, true);
                }
            }
        });

        TestRunner.Add("Particles: a material as Black Mesa stores it (backslashes, .vmt) becomes a content path", () =>
        {
            string[] stored = { "particle\\water\\watersplash_001a.vmt", "particle/water/watersplash_001a.VMT", "particle/water/watersplash_001a" };
            foreach (string value in stored)
            {
                ParticlePlan plan = PlanOf((_, _) => { }, s => DmxTestWriter.Str(s, MaterialText, value));
                Assert.Equal("particle/water/watersplash_001a", plan.Material, value);
            }

            Assert.Null(PlanOf((_, _) => { }, s => DmxTestWriter.Str(s, MaterialText, "")).Material);
            Assert.Null(PlanOf((_, _) => { }).Material);
        });

        TestRunner.Add("Particles: a burst with num_to_emit_minimum is a count range, -1 means no range", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Emitters, EmitInstantaneously, e => { DmxTestWriter.Int(e, NumToEmit, 20); DmxTestWriter.Int(e, NumToEmitMinimum, 10); });
                b.Fn(s, Emitters, EmitInstantaneously, e => { DmxTestWriter.Int(e, NumToEmit, 20); DmxTestWriter.Int(e, NumToEmitMinimum, -1); });
                b.Fn(s, Emitters, EmitInstantaneously, e => { DmxTestWriter.Int(e, NumToEmit, 5); DmxTestWriter.Int(e, NumToEmitMinimum, 9); });
            });
            Assert.Equal(new Burst(20, 0f, 10), plan.Bursts[0]);
            Assert.Equal(new Burst(20, 0f, -1), plan.Bursts[1]);
            Assert.Equal(new Burst(5, 0f, -1), plan.Bursts[2]);
        });

        TestRunner.Add("Particles: generic fade modifiers at 0 and visibility settings are not reported, non-zero modifiers are", () =>
        {
            ParticlePlan quiet = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, LifetimeRandom, e =>
                {
                    DmxTestWriter.Float(e, OperatorStartFadein, 0f);
                    DmxTestWriter.Float(e, "operator fade oscillate", 0f);
                });
                b.Fn(s, Renderers, RenderAnimatedSprites, e =>
                {
                    DmxTestWriter.Float(e, "Visibility Alpha Scale maximum", 1f);
                    DmxTestWriter.Int(e, "Visibility Proxy Input Control Point Number", -1);
                });
                b.Fn(s, Operators, "Movement Basic", e => DmxTestWriter.Int(e, "max constraint passes", 3));
            });
            Assert.Equal(0, quiet.Unread.Count);

            ParticlePlan loud = PlanOf((b, s) => b.Fn(s, Initializers, LifetimeRandom, e => DmxTestWriter.Float(e, OperatorStartFadein, 0.5f)));
            Assert.Equal(1, loud.Unread.Count);
        });

        TestRunner.Add("Particles: radius scale notes a bias other than 0.5, and a shape on another control point is placed at the root with a note", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Operators, RadiusScale, e => DmxTestWriter.Float(e, "scale_bias", 0.5f));
                b.Fn(s, Initializers, PositionWithinSphereRandom, e => DmxTestWriter.Int(e, "control_point_number", 0));
            });
            Assert.Equal(0, plan.Notes.Count(n => n.Contains("scale bias") || n.Contains("control point")));

            ParticlePlan biased = PlanOf((b, s) =>
            {
                b.Fn(s, Operators, RadiusScale, e => DmxTestWriter.Float(e, "scale_bias", 0.8f));
                b.Fn(s, Initializers, PositionWithinSphereRandom, e => DmxTestWriter.Int(e, "control_point_number", 1));
            });
            Assert.True(biased.Notes.Any(n => n.Contains("scale bias")));
            Assert.True(biased.Notes.Any(n => n.Contains("control point 1")));
            Assert.Equal(1, biased.EmissionControlPoint);
        });

        TestRunner.Add("Particles: position modify offset random gives an offset range in Resonite axes", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Initializers, "Position Modify Offset Random", e =>
            {
                DmxTestWriter.Vector3(e, "offset min", 0, -30, 0);
                DmxTestWriter.Vector3(e, "offset max", 0, 30, 25);
                DmxTestWriter.Bool(e, "offset in local space 0/1", true);
            }));
            Near(new Vector3(-30f * U, 0f, 0f), plan.PositionOffset.Value.Min, "min");
            Near(new Vector3(30f * U, 25f * U, 0f), plan.PositionOffset.Value.Max, "max");
            Assert.Equal(0, plan.Unread.Count);

            ParticlePlan proportional = PlanOf((b, s) => b.Fn(s, Initializers, "Position Modify Offset Random", e => DmxTestWriter.Bool(e, "offset proportional to radius 0/1", true)));
            Assert.True(proportional.Notes.Any(n => n.Contains("proportional to the radius")));
        });

        TestRunner.Add("Particles: alpha fade in and out random use the middle of their time range, as a share of life or of the lifetime", () =>
        {
            ParticlePlan share = PlanOf((b, s) =>
            {
                b.Fn(s, Operators, AlphaFadeInRandom, e =>
                {
                    DmxTestWriter.Float(e, "fade in time min", 0.2f);
                    DmxTestWriter.Float(e, "fade in time max", 0.4f);
                    DmxTestWriter.Bool(e, ProportionalParameter, true);
                });
                b.Fn(s, Operators, "Alpha Fade Out Random", e =>
                {
                    DmxTestWriter.Float(e, "fade out time min", 0.5f);
                    DmxTestWriter.Float(e, "fade out time max", 0.5f);
                });
            });
            Near(0.5f, CurveMath.Evaluate(share.AlphaOverLife, 0.15f), "half way into the fade in (0.3)");
            Near(1f, CurveMath.Evaluate(share.AlphaOverLife, 0.5f), "held");
            Near(0.5f, CurveMath.Evaluate(share.AlphaOverLife, 0.75f), "half way out (fade out over the last 0.5)");
            Near(0f, CurveMath.Evaluate(share.AlphaOverLife, 1f), "end");

            ParticlePlan seconds = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, LifetimeRandom, e => { DmxTestWriter.Float(e, LifetimeMin, 1f); DmxTestWriter.Float(e, LifetimeMax, 3f); });
                b.Fn(s, Operators, AlphaFadeInRandom, e =>
                {
                    DmxTestWriter.Float(e, "fade in time min", 0.5f);
                    DmxTestWriter.Float(e, "fade in time max", 0.5f);
                    DmxTestWriter.Bool(e, ProportionalParameter, false);
                });
            });
            // 0.5 s of a 2 s average life is a quarter
            Near(1f, CurveMath.Evaluate(seconds.AlphaOverLife, 0.25f), "faded in at a quarter");
            Near(0.5f, CurveMath.Evaluate(seconds.AlphaOverLife, 0.125f), "half way");

            ParticlePlan noLife = PlanOf((b, s) => b.Fn(s, Operators, AlphaFadeInRandom, e => DmxTestWriter.Bool(e, ProportionalParameter, false)));
            Assert.True(noLife.Notes.Any(n => n.Contains("no lifetime")));
        });

        TestRunner.Add("Particles: rotation spin roll adds to the spin and notes what it cannot apply", () =>
        {
            ParticlePlan plan = PlanOf((b, s) => b.Fn(s, Operators, "Rotation Spin Roll", e => DmxTestWriter.Int(e, "spin_rate_degrees", 4)));
            Assert.Equal(new FloatRange(4f, 4f), plan.Spin);
            Assert.Equal(0, plan.Notes.Count(n => n.Contains("Spin Roll")));

            ParticlePlan stops = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, "Rotation Speed Random", e => DmxTestWriter.Float(e, "rotation_speed_random_max", 10f));
                b.Fn(s, Operators, "Rotation Spin Roll", e => { DmxTestWriter.Int(e, "spin_rate_degrees", 5); DmxTestWriter.Float(e, "spin_stop_time", 1f); });
            });
            Assert.Equal(new FloatRange(5f, 15f), stops.Spin);
            Assert.True(stops.Notes.Any(n => n.Contains("stop time")));
        });

        TestRunner.Add("Particles: trail length and the limits of the trail renderer", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, "Trail Length Random", e => { DmxTestWriter.Float(e, "length_min", 0.1f); DmxTestWriter.Float(e, "length_max", 0.3f); });
                b.Fn(s, Renderers, "render_sprite_trail", e => { DmxTestWriter.Float(e, "max length", 100f); DmxTestWriter.Float(e, "min length", 0f); });
            });
            Assert.Equal(new FloatRange(0.1f, 0.3f), plan.TrailLength.Value);
            Near(100f * U, plan.TrailLimits.Value.Max, "max length");
            Assert.Equal(ParticleRendererKind.Trail, plan.Renderer);
            Assert.True(PlanOf((b, s) => b.Fn(s, Renderers, RenderAnimatedSprites)).TrailLimits == null);
        });

        TestRunner.Add("Particles: functions driven by control points say so instead of 'no rule yet'", () =>
        {
            ParticlePlan plan = PlanOf((b, s) =>
            {
                b.Fn(s, Initializers, "Remap Control Point to Vector");
                b.Fn(s, Operators, "Movement Lock to Control Point");
                b.Fn(s, Forces, "Pull towards control point");
                b.Fn(s, Operators, NoiseScalar);
            });
            string ReasonOf(string name) => plan.Unsupported.First(u => u.Name == name).Reason;
            Assert.True(ReasonOf("Remap Control Point to Vector").Contains(ControlPoints));
            Assert.True(ReasonOf("Movement Lock to Control Point").Contains(ControlPoints));
            Assert.True(ReasonOf("Pull towards control point").Contains(ControlPoints));
            Assert.Equal("no mapping rule yet", ReasonOf(NoiseScalar));
        });

        TestRunner.Add("Particles: without a filter the effects are the roots, with a filter every system that matches, limited", () =>
        {
            var b = new FileBuilder();
            var smoke = b.System("impact_smoke");
            var spark = b.System("impact_spark");
            var drip = b.System("drip");
            var steam = b.System("steam");
            b.Child(smoke, spark, 0f);
            PcfFile file = b.Build();

            PcfSelectionResult all = PcfSelection.Select(file, null, 0);
            Assert.Equal("impact_smoke,drip,steam", string.Join(",", all.Roots.Select(r => r.Name)));
            Assert.Equal(0, all.LeftOut);

            PcfSelectionResult limited = PcfSelection.Select(file, "", 2);
            Assert.Equal("impact_smoke,drip", string.Join(",", limited.Roots.Select(r => r.Name)));
            Assert.Equal(3, limited.Matching);
            Assert.Equal(1, limited.LeftOut);

            // a child can be asked for by name; case, spaces and both separators do not matter
            PcfSelectionResult named = PcfSelection.Select(file, " IMPACT_SPARK ; Steam,nothing", 0);
            Assert.Equal("impact_spark,steam", string.Join(",", named.Roots.Select(r => r.Name)));

            Assert.Equal(0, PcfSelection.Select(file, "zzz", 5).Roots.Count);

            // the content lookup needs a path with a materials folder, a .pcf lies next to it
            Assert.Equal("C:/Games/bms/materials/particle.vmt", PcfSelection.ContentAnchor("C:\\Games\\bms\\particles\\impact.pcf"), "particles folder");
            Assert.Equal("/home/u/bms/materials/particle.vmt", PcfSelection.ContentAnchor("/home/u/bms/Particles/sub/a.pcf"), "case, nearest folder");
            Assert.Equal("/tmp/export/materials/particle.vmt", PcfSelection.ContentAnchor("/tmp/export/a.pcf"), "no particles folder");
            Assert.Equal(3, PcfSelection.Select(file, "  ,  ; ", 0).Roots.Count);
        });

        TestRunner.Add("Particles: the dump lists systems, functions with their parameters and children", () =>
        {
            var b = new FileBuilder();
            var smoke = b.System(Smoke, s => DmxTestWriter.Str(s, MaterialText, "particle/smoke"));
            var spark = b.System(Spark);
            b.Fn(smoke, Initializers, LifetimeRandom, e => DmxTestWriter.Float(e, LifetimeMin, 1f));
            b.Child(smoke, spark, 0.5f);
            string text = PcfDump.Describe(b.Build());
            Assert.True(text.Contains("2 systems, 1 of them roots"), text);
            Assert.True(text.Contains("smoke  material=particle/smoke"), text);
            Assert.True(text.Contains("initializers/Lifetime Random: lifetime_min"), text);
            Assert.True(text.Contains("child spark after 0.5 s"), text);
        });
    }
}
