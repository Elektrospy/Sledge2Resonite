using System;
using System.Collections.Generic;

namespace Sledge2Resonite.Dmx;

/// <summary>
/// The attribute types of the binary DMX format (Valve's datamodel). The array of a type has the number of the type plus
/// <see cref="DmxAttributeTypes.ArrayOffset"/>.
/// </summary>
internal enum DmxAttributeType
{
    Unknown = 0,
    Element = 1,
    Int = 2,
    Float = 3,
    Bool = 4,
    String = 5,
    Binary = 6,

    /// <summary>A time in seconds (stored as ten thousandths of a second). Version 1 files have an object id of 16 bytes here instead.</summary>
    Time = 7,
    Color = 8,
    Vector2 = 9,
    Vector3 = 10,
    Vector4 = 11,
    QAngle = 12,
    Quaternion = 13,
    Matrix = 14,
}

internal static class DmxAttributeTypes
{
    public const int ArrayOffset = 14;
}

/// <summary>An RGBA color of a DMX attribute, one byte per channel.</summary>
internal readonly record struct DmxColor(byte R, byte G, byte B, byte A);

/// <summary>
/// One attribute of an element: a value of <see cref="Type"/>. The value is a CLR object by type: int, float (also time, in
/// seconds), bool, string, byte[] (binary), <see cref="DmxColor"/>, float[] (vectors, angles, quaternion: 2, 3, 4, 3, 4 floats,
/// matrix: 16), <see cref="DmxElement"/> (or null for an empty reference) and, for arrays, an <c>IReadOnlyList&lt;object&gt;</c>
/// of those. <see cref="IsArray"/> says which.
/// </summary>
internal sealed record DmxAttribute(string Name, DmxAttributeType Type, bool IsArray, object Value);

/// <summary>
/// An element of a DMX file: a type name, a name, an id and its attributes in file order. The model knows nothing of
/// particle systems, see <see cref="Pcf.PcfFile"/> for that. Contains no engine types.
/// </summary>
internal sealed class DmxElement
{
    private readonly List<DmxAttribute> attributes = new();
    private readonly Dictionary<string, DmxAttribute> byName = new(StringComparer.OrdinalIgnoreCase);

    public DmxElement(string type, string name, Guid id)
    {
        Type = type;
        Name = name;
        Id = id;
    }

    public string Type { get; }

    public string Name { get; }

    public Guid Id { get; }

    public IReadOnlyList<DmxAttribute> Attributes => attributes;

    internal void Add(DmxAttribute attribute)
    {
        attributes.Add(attribute);
        byName[attribute.Name] = attribute;
    }

    public bool Has(string name) => byName.ContainsKey(name);

    public DmxAttribute Get(string name) => byName.TryGetValue(name, out DmxAttribute attribute) ? attribute : null;

    /// <summary>The string value, or <paramref name="fallback"/> when there is none or it is not a string.</summary>
    public string GetString(string name, string fallback = null) =>
        Get(name) is { IsArray: false, Type: DmxAttributeType.String, Value: string value } ? value : fallback;

    /// <summary>An int value; a float or a bool is accepted too (the engine writes either for the same parameter).</summary>
    public int GetInt(string name, int fallback = 0) => Get(name) switch
    {
        { IsArray: false, Value: int i } => i,
        { IsArray: false, Value: float f } => (int)MathF.Round(f),
        { IsArray: false, Value: bool b } => b ? 1 : 0,
        _ => fallback,
    };

    /// <summary>A float value; an int is accepted too.</summary>
    public float GetFloat(string name, float fallback = 0f) => Get(name) switch
    {
        { IsArray: false, Value: float f } => f,
        { IsArray: false, Value: int i } => i,
        _ => fallback,
    };

    /// <summary>A bool value; an int is accepted too (0 is false).</summary>
    public bool GetBool(string name, bool fallback = false) => Get(name) switch
    {
        { IsArray: false, Value: bool b } => b,
        { IsArray: false, Value: int i } => i != 0,
        _ => fallback,
    };

    public DmxColor? GetColor(string name) =>
        Get(name) is { IsArray: false, Value: DmxColor color } ? color : null;

    /// <summary>A vector value (<see cref="DmxAttributeType.Vector2"/> to <see cref="DmxAttributeType.Quaternion"/>), null when missing.</summary>
    public float[] GetVector(string name) =>
        Get(name) is { IsArray: false, Value: float[] vector } ? vector : null;

    /// <summary>The element a reference attribute points to, null when missing or empty.</summary>
    public DmxElement GetElement(string name) =>
        Get(name) is { IsArray: false, Value: DmxElement element } ? element : null;

    /// <summary>The elements of an element array attribute, without the empty references. Empty when there is none.</summary>
    public IReadOnlyList<DmxElement> GetElements(string name)
    {
        if (Get(name) is not { IsArray: true, Type: DmxAttributeType.Element, Value: IReadOnlyList<object> items })
        {
            return Array.Empty<DmxElement>();
        }

        var result = new List<DmxElement>(items.Count);
        foreach (object item in items)
        {
            if (item is DmxElement element)
            {
                result.Add(element);
            }
        }

        return result;
    }

    public override string ToString() => $"{Type} \"{Name}\" ({attributes.Count} attributes)";
}

/// <summary>A DMX file: its header and its elements, the first one is the root.</summary>
internal sealed class DmxFile
{
    public DmxFile(string encoding, int encodingVersion, string format, int formatVersion, IReadOnlyList<DmxElement> elements)
    {
        Encoding = encoding;
        EncodingVersion = encodingVersion;
        Format = format;
        FormatVersion = formatVersion;
        Elements = elements;
    }

    /// <summary>"binary" is the only encoding that can be read.</summary>
    public string Encoding { get; }

    public int EncodingVersion { get; }

    /// <summary>"pcf" for particle files.</summary>
    public string Format { get; }

    public int FormatVersion { get; }

    public IReadOnlyList<DmxElement> Elements { get; }

    public DmxElement Root => Elements.Count > 0 ? Elements[0] : null;
}
