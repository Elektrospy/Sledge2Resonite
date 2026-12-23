using System;
using System.Collections.Generic;

namespace Sledge2Resonite.Materials;

/// <summary>
/// Maps Source shader names to the converter that handles them. Names are matched case-insensitively
/// (VMTs are inconsistent about it), aliases resolve to the same converter instance as their target,
/// and shaders nobody registered get the fallback converter instead of failing the import.
/// </summary>
internal sealed class MaterialConverterRegistry(IMaterialConverter fallback)
{
#pragma warning disable IDE0028 // A collection expression would lose the case-insensitive comparer.
    private readonly Dictionary<string, IMaterialConverter> converters = new(StringComparer.OrdinalIgnoreCase);
#pragma warning restore IDE0028

    /// <summary>Used for shaders that have no registered converter.</summary>
    public IMaterialConverter Fallback { get; } = fallback ?? throw new ArgumentNullException(nameof(fallback));

    /// <summary>Every registered shader name and alias.</summary>
    public IEnumerable<string> Names => converters.Keys;

    /// <summary>Registers <paramref name="converter"/> for <paramref name="shaderName"/>.</summary>
    /// <exception cref="ArgumentException">The name is empty or already registered.</exception>
    public MaterialConverterRegistry Register(string shaderName, IMaterialConverter converter)
    {
        if (converter == null)
        {
            throw new ArgumentNullException(nameof(converter));
        }

        string name = NormalizeName(shaderName);
        if (!converters.TryAdd(name, converter))
        {
            throw new ArgumentException($"A converter is already registered for '{name}'", nameof(shaderName));
        }

        return this;
    }

    /// <summary>
    /// Makes <paramref name="alias"/> resolve to whatever <paramref name="shaderName"/> (or another alias)
    /// resolves to. The target has to be registered first.
    /// </summary>
    /// <exception cref="ArgumentException">The alias is empty or taken, or the target is unknown.</exception>
    public MaterialConverterRegistry RegisterAlias(string alias, string shaderName)
    {
        string target = NormalizeName(shaderName);
        if (!converters.TryGetValue(target, out IMaterialConverter converter))
        {
            throw new ArgumentException($"Cannot alias '{alias}' to '{target}', which is not registered", nameof(shaderName));
        }

        return Register(alias, converter);
    }

    /// <summary>Returns the converter registered for the shader, without falling back.</summary>
    public bool TryGet(string shaderName, out IMaterialConverter converter)
    {
        if (string.IsNullOrWhiteSpace(shaderName))
        {
            converter = null;
            return false;
        }

        return converters.TryGetValue(shaderName.Trim(), out converter);
    }

    /// <summary>
    /// Returns the converter for the shader, or <see cref="Fallback"/> when there is none.
    /// <paramref name="isFallback"/> tells the caller which one it got, so it can log it.
    /// </summary>
    public IMaterialConverter Resolve(string shaderName, out bool isFallback)
    {
        if (TryGet(shaderName, out IMaterialConverter converter))
        {
            isFallback = false;
            return converter;
        }

        isFallback = true;
        return Fallback;
    }

    private static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A shader name cannot be empty", nameof(name));
        }

        return name.Trim();
    }
}
