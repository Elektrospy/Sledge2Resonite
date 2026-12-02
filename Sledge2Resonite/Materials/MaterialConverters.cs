namespace Sledge2Resonite.Materials;

/// <summary>
/// The converters the importer knows about. Shader names are listed in <see cref="ShaderNames"/>;
/// add a new shader there and register its converter in <see cref="CreateDefault"/>.
/// </summary>
internal static class MaterialConverters
{
    public static MaterialConverterRegistry Default { get; } = CreateDefault();

    public static MaterialConverterRegistry CreateDefault()
    {
        var vertexLit = new VertexLitGenericParser();

        // Unknown shaders used to go through the vertex lit conversion unconditionally, which stays the fallback.
        var registry = new MaterialConverterRegistry(fallback: vertexLit)
            .Register(ShaderNames.VertexLitGeneric, vertexLit)
            .Register(ShaderNames.LightmappedGeneric, new LightMappedGeneric())
            .Register(ShaderNames.UnlitGeneric, new UnlitGenericParser())
            .Register(ShaderNames.Modulate, new UnlitGenericParser(UnlitBlend.Multiply))
            .Register(ShaderNames.DecalModulate, new UnlitGenericParser(UnlitBlend.Multiply))
            .Register(ShaderNames.Refract, new RefractParser())
            .Register(ShaderNames.Eyes, new EyesParser())
            .Register(ShaderNames.Water, new WaterParser());

        foreach (var alias in ShaderNames.Aliases)
        {
            registry.RegisterAlias(alias.Key, alias.Value);
        }

        return registry;
    }
}
