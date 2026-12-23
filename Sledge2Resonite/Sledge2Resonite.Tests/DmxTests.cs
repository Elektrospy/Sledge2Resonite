using Sledge2Resonite.Dmx;
using Sledge2Resonite.Pcf;
using static Sledge2Resonite.Tests.TestRunner;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Sledge2Resonite.Tests;

/// <summary>
/// Builds binary DMX files for the tests, with the same version rules as <see cref="DmxEncoding"/>. These tests prove that the
/// reader and this writer agree and that bad input is refused cleanly. They cannot prove that the rules match Valve's files:
/// that needs a real .pcf (see the design document, stage 17).
/// </summary>
internal sealed class DmxTestWriter
{
    private readonly DmxEncoding encoding;
    private readonly string format;
    private readonly List<string> strings = new();
    private readonly List<WElement> elements = new();

    public DmxTestWriter(int version, string format = "pcf")
    {
        encoding = DmxEncoding.For(version);
        this.format = format;
    }

    public sealed class WElement
    {
        public string Type;
        public string Name;
        public Guid Id = Guid.NewGuid();
        public List<(string Name, int RawType, Action<DmxTestWriter, BinaryWriter> Write)> Attributes = new();
    }

    public WElement Add(string type, string name)
    {
        var element = new WElement { Type = type, Name = name };
        elements.Add(element);
        return element;
    }

    public int IndexOf(WElement element) => elements.IndexOf(element);

    public static void Int(WElement e, string name, int value) =>
        e.Attributes.Add((name, 2, (_, w) => w.Write(value)));

    public static void Float(WElement e, string name, float value) =>
        e.Attributes.Add((name, 3, (_, w) => w.Write(value)));

    public static void Bool(WElement e, string name, bool value) =>
        e.Attributes.Add((name, 4, (_, w) => w.Write((byte)(value ? 1 : 0))));

    public static void Str(WElement e, string name, string value) =>
        e.Attributes.Add((name, 5, (self, w) =>
        {
            if (self.encoding.StringValuesInTable)
            {
                self.WriteStringIndex(w, value);
            }
            else
            {
                WriteCString(w, value);
            }
        }));

    public static void Color(WElement e, string name, byte r, byte g, byte b, byte a) =>
        e.Attributes.Add((name, 8, (_, w) => w.Write(new[] { r, g, b, a })));

    public static void Vector3(WElement e, string name, float x, float y, float z) =>
        e.Attributes.Add((name, 10, (_, w) => { w.Write(x); w.Write(y); w.Write(z); }));

    public void Element(WElement e, string name, WElement target) =>
        e.Attributes.Add((name, 1, (self, w) => w.Write(target == null ? -1 : self.IndexOf(target))));

    /// <summary>An element array (type 15).</summary>
    public void Elements(WElement e, string name, params WElement[] targets) =>
        e.Attributes.Add((name, 1 + DmxAttributeTypes.ArrayOffset, (self, w) =>
        {
            w.Write(targets.Length);
            foreach (WElement target in targets)
            {
                w.Write(self.IndexOf(target));
            }
        }));

    /// <summary>A string array (type 19), the items are inline in every version.</summary>
    public static void Strings(WElement e, string name, params string[] values) =>
        e.Attributes.Add((name, 5 + DmxAttributeTypes.ArrayOffset, (_, w) =>
        {
            w.Write(values.Length);
            foreach (string value in values)
            {
                WriteCString(w, value);
            }
        }));

    public byte[] ToBytes(string headerOverride = null)
    {
        BuildStringTable();

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        WriteHeader(writer, headerOverride);
        WriteStringTable(writer);
        WriteElements(writer);
        WriteAttributes(writer);

        writer.Flush();
        return stream.ToArray();
    }

    private void BuildStringTable()
    {
        strings.Clear();
        if (!encoding.HasStringTable)
        {
            return;
        }

        foreach (WElement element in elements)
        {
            Intern(element.Type);
            if (encoding.ElementNamesInTable)
            {
                Intern(element.Name);
            }

            foreach (var attribute in element.Attributes)
            {
                Intern(attribute.Name);
            }
        }

        CaptureStringValues();
    }

    private void CaptureStringValues()
    {
        if (!encoding.StringValuesInTable)
        {
            return;
        }

        foreach (WElement element in elements)
        {
            foreach (var attribute in element.Attributes)
            {
                if (attribute.RawType == 5)
                {
                    using var probe = new BinaryWriter(new MemoryStream());
                    capture = true;
                    try
                    {
                        attribute.Write(this, probe);
                    }
                    finally
                    {
                        capture = false;
                    }
                }
            }
        }
    }

    private void WriteHeader(BinaryWriter writer, string headerOverride)
    {
        string header = headerOverride ?? $"<!-- dmx encoding binary {encoding.Version} format {format} 1 -->\n";
        writer.Write(Encoding.ASCII.GetBytes(header));
        writer.Write((byte)0);
    }

    private void WriteStringTable(BinaryWriter writer)
    {
        if (!encoding.HasStringTable)
        {
            return;
        }

        if (encoding.StringCountIsInt)
        {
            writer.Write(strings.Count);
        }
        else
        {
            writer.Write((short)strings.Count);
        }

        foreach (string value in strings)
        {
            WriteCString(writer, value);
        }
    }

    private void WriteElements(BinaryWriter writer)
    {
        writer.Write(elements.Count);
        foreach (WElement element in elements)
        {
            WriteTableString(writer, element.Type);
            if (encoding.ElementNamesInTable)
            {
                WriteTableString(writer, element.Name);
            }
            else
            {
                WriteCString(writer, element.Name);
            }

            writer.Write(element.Id.ToByteArray());
        }
    }

    private void WriteAttributes(BinaryWriter writer)
    {
        foreach (var attributes in elements.Select(element => element.Attributes))
        {
            writer.Write(attributes.Count);
            foreach (var attribute in attributes)
            {
                WriteTableString(writer, attribute.Name);
                writer.Write((byte)attribute.RawType);
                attribute.Write(this, writer);
            }
        }
    }

    private bool capture;

    private void Intern(string value)
    {
        if (!strings.Contains(value))
        {
            strings.Add(value);
        }
    }

    private void WriteStringIndex(BinaryWriter w, string value)
    {
        if (capture)
        {
            Intern(value);
            return;
        }

        WriteIndex(w, strings.IndexOf(value));
    }

    private void WriteTableString(BinaryWriter w, string value)
    {
        if (!encoding.HasStringTable)
        {
            WriteCString(w, value);
            return;
        }

        WriteIndex(w, strings.IndexOf(value));
    }

    private void WriteIndex(BinaryWriter w, int index)
    {
        if (encoding.StringIndexIsInt)
        {
            w.Write(index);
        }
        else
        {
            w.Write((short)index);
        }
    }

    private static void WriteCString(BinaryWriter w, string value)
    {
        w.Write(Encoding.UTF8.GetBytes(value));
        w.Write((byte)0);
    }
}

internal static class DmxTests
{
    private const string DmElement = "DmElement";
    private const string DmeParticleSystemDefinition = "DmeParticleSystemDefinition";
    private const string Smoke = "smoke";
    private const string Spark = "spark";
    private const string DmeParticleOperator = "DmeParticleOperator";
    private const string LifetimeRandom = "Lifetime Random";
    private const string AlphaFadeAndDecay = "Alpha Fade and Decay";
    private const string RenderAnimatedSprites = "render_animated_sprites";
    private const string FunctionNameAttribute = "functionName";
    private const string AsInt = "as_int";

    private static byte[] SampleParticleFile(int version)
    {
        var w = new DmxTestWriter(version);
        var root = w.Add(DmElement, "untitled");
        var smoke = w.Add(DmeParticleSystemDefinition, Smoke);
        var spark = w.Add(DmeParticleSystemDefinition, Spark);
        var lifetime = w.Add(DmeParticleOperator, LifetimeRandom);
        var decay = w.Add(DmeParticleOperator, AlphaFadeAndDecay);
        var render = w.Add(DmeParticleOperator, RenderAnimatedSprites);
        var childEntry = w.Add("DmeParticleChild", Spark);

        w.Elements(root, "particleSystemDefinitions", smoke, spark);

        DmxTestWriter.Int(smoke, "max_particles", 64);
        DmxTestWriter.Str(smoke, "material", "particle/smoke1/smoke1");
        DmxTestWriter.Float(smoke, "radius", 12.5f);
        DmxTestWriter.Color(smoke, "color", 200, 100, 50, 255);
        DmxTestWriter.Bool(smoke, "preventNameBasedLookup", true);
        DmxTestWriter.Vector3(smoke, "bounding_box_min", -10, -20, -30);
        w.Elements(smoke, "initializers", lifetime);
        w.Elements(smoke, "operators", decay);
        w.Elements(smoke, "renderers", render);
        w.Elements(smoke, "children", childEntry);

        DmxTestWriter.Str(lifetime, FunctionNameAttribute, LifetimeRandom);
        DmxTestWriter.Float(lifetime, "lifetime_min", 1.5f);
        DmxTestWriter.Float(lifetime, "lifetime_max", 2.5f);
        DmxTestWriter.Str(decay, FunctionNameAttribute, AlphaFadeAndDecay);
        DmxTestWriter.Float(decay, "start_fade_in_time", 0.1f);
        DmxTestWriter.Str(render, FunctionNameAttribute, RenderAnimatedSprites);
        DmxTestWriter.Strings(render, "tags", "a", "b");

        w.Element(childEntry, "child", spark);
        DmxTestWriter.Float(childEntry, "delay", 0.25f);

        DmxTestWriter.Int(spark, "max_particles", 8);
        return w.ToBytes();
    }

    public static void Register()
    {
        foreach (int version in new[] { 1, 2, 3, 4, 5 })
        {
            TestRunner.Add($"DMX: a particle file round trips in binary version {version}", () =>
            {
                PcfFile file = PcfFile.Read(SampleParticleFile(version));
                Assert.Equal(2, file.Systems.Count);

                PcfSystem smoke = file.Find(Smoke);
                Assert.Equal(64, smoke.MaxParticles);
                Assert.Equal("particle/smoke1/smoke1", smoke.Material);
                Assert.Equal(12.5f, smoke.Radius);
                Assert.Equal(new DmxColor(200, 100, 50, 255), smoke.Color);
                Assert.True(smoke.Element.GetBool("preventNameBasedLookup"));
                Assert.Floats(new[] { -10f, -20f, -30f }, smoke.Element.GetVector("bounding_box_min"));

                Assert.Equal(1, smoke.Initializers.Count);
                Assert.Equal(LifetimeRandom, smoke.Initializers[0].Name);
                Assert.Equal(1.5f, smoke.Initializers[0].Element.GetFloat("lifetime_min"));
                Assert.Equal(AlphaFadeAndDecay, smoke.Operators[0].Name);
                Assert.Equal(RenderAnimatedSprites, smoke.Renderers[0].Name);
                Assert.Equal(0, smoke.Emitters.Count);

                // defaults of a system that sets almost nothing
                PcfSystem spark = file.Find("SPARK");
                Assert.Equal(8, spark.MaxParticles);
                Assert.Null(spark.Material);
                Assert.Equal(new DmxColor(255, 255, 255, 255), spark.Color);
            });
        }

        TestRunner.Add("DMX: children, roots and descendants of a particle file", () =>
        {
            PcfFile file = PcfFile.Read(SampleParticleFile(2));
            PcfSystem smoke = file.Find(Smoke);
            IReadOnlyList<PcfChild> children = file.ChildrenOf(smoke);
            Assert.Equal(1, children.Count);
            Assert.Equal(Spark, children[0].System.Name);
            Assert.Equal(0.25f, children[0].Delay);

            Assert.Equal(1, file.RootSystems().Count);
            Assert.Equal(Smoke, file.RootSystems()[0].Name);
            Assert.Equal("smoke,spark", string.Join(",", file.WithDescendants(smoke).Select(s => s.Name)));
        });

        TestRunner.Add("DMX: function parameters list everything but the function name", () =>
        {
            PcfFile file = PcfFile.Read(SampleParticleFile(5));
            PcfFunction lifetime = file.Find(Smoke).Initializers[0];
            Assert.Equal("lifetime_min,lifetime_max", string.Join(",", lifetime.ParameterNames));
            Assert.True(lifetime.HasParameter("lifetime_max"));
            Assert.False(lifetime.HasParameter(FunctionNameAttribute));
        });

        TestRunner.Add("DMX: a system that is its own child does not loop and still counts as a root", () =>
        {
            var w = new DmxTestWriter(2);
            var root = w.Add(DmElement, "root");
            var loop = w.Add(DmeParticleSystemDefinition, "loop");
            var entry = w.Add("DmeParticleChild", "loop");
            w.Elements(root, "particleSystemDefinitions", loop);
            w.Elements(loop, "children", entry);
            w.Element(entry, "child", loop);

            PcfFile file = PcfFile.Read(w.ToBytes());
            Assert.Equal(1, file.RootSystems().Count);
            Assert.Equal(1, file.WithDescendants(file.Systems[0]).Count);
        });

        TestRunner.Add("DMX: a file of another format is not a particle file", () =>
        {
            var w = new DmxTestWriter(2, "model");
            w.Add(DmElement, "root");
            Assert.Throws<DmxFormatException>(() => PcfFile.Read(w.ToBytes()));
        });

        TestRunner.Add("DMX: text encodings and unknown versions are refused with a clear message", () =>
        {
            byte[] text = Encoding.ASCII.GetBytes("<!-- dmx encoding keyvalues2 1 format pcf 1 -->\n\0");
            DmxFormatException ex = Assert.ThrowsAndReturn<DmxFormatException>(() => DmxReader.Read(text));
            Assert.True(ex.Message.Contains("keyvalues2"), ex.Message);

            var w = new DmxTestWriter(2);
            w.Add(DmElement, "root");
            byte[] future = w.ToBytes("<!-- dmx encoding binary 9 format pcf 1 -->\n");
            Assert.Throws<DmxFormatException>(() => DmxReader.Read(future));

            Assert.Throws<DmxFormatException>(() => DmxReader.Read(new byte[] { 1, 2, 3 }));
            Assert.Throws<DmxFormatException>(() => DmxReader.Read(Array.Empty<byte>()));
        });

        TestRunner.Add("DMX: a truncated file ends in a format exception at every cut", () =>
        {
            byte[] full = SampleParticleFile(2);
            for (int length = 0; length < full.Length; length++)
            {
                byte[] cut = full.Take(length).ToArray();
                try
                {
                    DmxReader.Read(cut);
                }
                catch (DmxFormatException)
                {
                    continue;
                }

                // A cut can only succeed when nothing but trailing data was removed, which never happens for this file.
                Assert.True(false, $"cut at {length} of {full.Length} was accepted");
            }
        });

        TestRunner.Add("DMX: absurd counts and references are refused without allocating", () =>
        {
            byte[] data = SampleParticleFile(2);
            string headerEnd = "-->\n";
            int start = Encoding.ASCII.GetString(data).IndexOf(headerEnd, StringComparison.Ordinal) + headerEnd.Length + 1;

            // the string count (int16) right after the header: claim 30000 strings
            byte[] manyStrings = (byte[])data.Clone();
            manyStrings[start] = 0x30;
            manyStrings[start + 1] = 0x75;
            Assert.Throws<DmxFormatException>(() => DmxReader.Read(manyStrings));

            // a string index outside the table: the first element's type index is right after the string table and the count
            byte[] badIndex = (byte[])data.Clone();
            int afterStrings = start + 2;
            int count = BitConverter.ToInt16(data, start);
            for (int i = 0; i < count; i++)
            {
                while (badIndex[afterStrings] != 0)
                {
                    afterStrings++;
                }

                afterStrings++;
            }

            int firstTypeIndex = afterStrings + 4; // after the element count
            badIndex[firstTypeIndex] = 0xFF;
            badIndex[firstTypeIndex + 1] = 0x7F;
            Assert.Throws<DmxFormatException>(() => DmxReader.Read(badIndex));
        });

        TestRunner.Add("DMX: typed getters fall back for missing and mismatching attributes", () =>
        {
            var w = new DmxTestWriter(2);
            var root = w.Add(DmElement, "root");
            DmxTestWriter.Float(root, "as_float", 2.6f);
            DmxTestWriter.Int(root, AsInt, 3);
            DmxTestWriter.Str(root, "text", "x");
            DmxElement e = DmxReader.Read(w.ToBytes()).Root;

            Assert.Equal(3, e.GetInt("as_float"));
            Assert.Equal(3f, e.GetFloat(AsInt));
            Assert.Equal(7, e.GetInt("missing", 7));
            Assert.Equal(5, e.GetInt("text", 5));
            Assert.Null(e.GetString(AsInt));
            Assert.True(e.GetBool(AsInt));
            Assert.Equal(0, e.GetElements("missing").Count);
            Assert.Null(e.GetElement("text"));
            Assert.Null(e.GetVector("text"));
        });
    }
}
