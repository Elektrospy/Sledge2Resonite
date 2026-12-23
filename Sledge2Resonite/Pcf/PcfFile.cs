using Sledge2Resonite.Dmx;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Pcf;

/// <summary>
/// One function of a particle system: an initializer, operator, emitter, renderer, force generator or constraint. The
/// name is the "functionName" attribute (what the engine looks the function up by); all other attributes of the element are
/// its parameters, read through the typed getters of <see cref="Element"/>. The parameter names are not interpreted here.
/// </summary>
internal sealed class PcfFunction
{
    private const string FunctionNameAttribute = "functionName";

    public PcfFunction(DmxElement element)
    {
        Element = element;
        Name = element.GetString(FunctionNameAttribute) ?? element.Name;
    }

    public DmxElement Element { get; }

    public string Name { get; }

    public bool HasParameter(string name) => !string.Equals(name, FunctionNameAttribute, StringComparison.OrdinalIgnoreCase) && Element.Has(name);

    /// <summary>The parameter names in file order, without "functionName".</summary>
    public IEnumerable<string> ParameterNames =>
        Element.Attributes.Select(a => a.Name).Where(n => !string.Equals(n, FunctionNameAttribute, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => Name;
}

/// <summary>A child system of a particle system, started with it after <see cref="Delay"/> seconds.</summary>
internal sealed record PcfChild(PcfSystem System, float Delay);

/// <summary>
/// A particle system definition ("DmeParticleSystemDefinition"): its base settings and its lists of functions. Only the base
/// settings every system has are typed here; everything else stays reachable through <see cref="Element"/>, so a later stage can
/// read the parameters it needs without this class changing.
/// </summary>
internal sealed class PcfSystem
{
    public PcfSystem(DmxElement element)
    {
        Element = element;
        Initializers = Functions(element, "initializers");
        Operators = Functions(element, "operators");
        Emitters = Functions(element, "emitters");
        Renderers = Functions(element, "renderers");
        Forces = Functions(element, "forces");
        Constraints = Functions(element, "constraints");
    }

    public DmxElement Element { get; }

    public string Name => Element.Name;

    /// <summary>
    /// The material path without extension, with forward slashes, relative to the materials folder ("particle/smoke1/smoke1").
    /// Real files (Black Mesa) store it as "particle\\smoke1\\smoke1.vmt", so both are normalised here. Null when none.
    /// </summary>
    public string Material => NormalizeMaterial(Element.GetString("material"));

    public static string NormalizeMaterial(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string normalized = path.Trim().Replace('\\', '/');
        if (normalized.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[..^4];
        }

        return normalized.Length == 0 ? null : normalized;
    }

    public int MaxParticles => Element.GetInt("max_particles", 1000);

    public int InitialParticles => Element.GetInt("initial_particles", 0);

    /// <summary>The base radius of a particle in Source units.</summary>
    public float Radius => Element.GetFloat("radius", 5f);

    /// <summary>The base color of a particle (white when the file has none).</summary>
    public DmxColor Color => Element.GetColor("color") ?? new DmxColor(255, 255, 255, 255);

    public float Rotation => Element.GetFloat("rotation");

    public float RotationSpeed => Element.GetFloat("rotation_speed");

    public IReadOnlyList<PcfFunction> Initializers { get; }

    public IReadOnlyList<PcfFunction> Operators { get; }

    public IReadOnlyList<PcfFunction> Emitters { get; }

    public IReadOnlyList<PcfFunction> Renderers { get; }

    public IReadOnlyList<PcfFunction> Forces { get; }

    public IReadOnlyList<PcfFunction> Constraints { get; }

    /// <summary>All functions of all lists, in the order initializers, operators, emitters, renderers, forces, constraints.</summary>
    public IEnumerable<PcfFunction> AllFunctions =>
        Initializers.Concat(Operators).Concat(Emitters).Concat(Renderers).Concat(Forces).Concat(Constraints);

    /// <summary>The children listed by this system, with their delays (children without a system are left out).</summary>
    public IReadOnlyList<PcfChild> Children(IReadOnlyDictionary<DmxElement, PcfSystem> systems)
    {
        var children = new List<PcfChild>();
        foreach (DmxElement entry in Element.GetElements("children"))
        {
            DmxElement target = entry.GetElement("child");
            if (target != null && systems.TryGetValue(target, out PcfSystem system))
            {
                children.Add(new PcfChild(system, entry.GetFloat("delay")));
            }
        }

        return children;
    }

    private static IReadOnlyList<PcfFunction> Functions(DmxElement element, string list) =>
        element.GetElements(list).Select(e => new PcfFunction(e)).ToList();

    public override string ToString() => $"{Name} ({MaxParticles} particles, {AllFunctions.Count()} functions)";
}

/// <summary>
/// A particle file (.pcf): a binary DMX file whose root element has the particle systems in "particleSystemDefinitions".
/// Contains no engine types; the mapping to Resonite's particle system is the job of a later layer.
/// </summary>
internal sealed class PcfFile
{
    private readonly Dictionary<DmxElement, PcfSystem> byElement = new();

    private PcfFile(IReadOnlyList<PcfSystem> systems)
    {
        Systems = systems;
        foreach (PcfSystem system in systems)
        {
            byElement[system.Element] = system;
        }
    }

    public IReadOnlyList<PcfSystem> Systems { get; }

    /// <summary>
    /// Builds the view of a DMX file. A file of another format (not "pcf") or without the system list is refused with a
    /// <see cref="DmxFormatException"/>, so the caller has one exception type for "this is no particle file".
    /// </summary>
    public static PcfFile FromDmx(DmxFile file)
    {
        if (!string.Equals(file.Format, "pcf", StringComparison.OrdinalIgnoreCase))
        {
            throw new DmxFormatException($"The DMX file has the format \"{file.Format}\", not a particle file (pcf)");
        }

        DmxElement root = file.Root ?? throw new DmxFormatException("The DMX file has no elements");
        if (!root.Has("particleSystemDefinitions"))
        {
            throw new DmxFormatException("The particle file has no \"particleSystemDefinitions\"");
        }

        var systems = root.GetElements("particleSystemDefinitions").Select(e => new PcfSystem(e)).ToList();
        return new PcfFile(systems);
    }

    public static PcfFile Read(byte[] data) => FromDmx(DmxReader.Read(data));

    public PcfSystem Find(string name) =>
        Systems.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The children of a system (see <see cref="PcfSystem.Children"/>).</summary>
    public IReadOnlyList<PcfChild> ChildrenOf(PcfSystem system) => system.Children(byElement);

    /// <summary>
    /// The systems that no other system lists as a child: what a user means by "this effect". A system that is its own
    /// ancestor (a cycle) counts as a root so that nothing disappears.
    /// </summary>
    public IReadOnlyList<PcfSystem> RootSystems()
    {
        var children = new HashSet<PcfSystem>();
        foreach (PcfSystem system in Systems)
        {
            foreach (PcfChild child in ChildrenOf(system))
            {
                children.Add(child.System);
            }
        }

        List<PcfSystem> roots = Systems.Where(s => !children.Contains(s)).ToList();
        return roots.Count > 0 || Systems.Count == 0 ? roots : Systems;
    }

    /// <summary>A system and everything below it (children, their children, ...), each once, parents first. Safe against cycles.</summary>
    public IReadOnlyList<PcfSystem> WithDescendants(PcfSystem system)
    {
        var seen = new HashSet<PcfSystem>();
        var ordered = new List<PcfSystem>();
        var queue = new Queue<PcfSystem>();
        queue.Enqueue(system);
        while (queue.Count > 0)
        {
            PcfSystem current = queue.Dequeue();
            if (!seen.Add(current))
            {
                continue;
            }

            ordered.Add(current);
            foreach (PcfChild child in ChildrenOf(current))
            {
                queue.Enqueue(child.System);
            }
        }

        return ordered;
    }
}
