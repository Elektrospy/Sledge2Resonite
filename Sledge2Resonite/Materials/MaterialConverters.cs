namespace Sledge2Resonite.Materials;

/// <summary>
/// The converters the importer knows about. Add new shaders in <see cref="CreateDefault"/>.
/// </summary>
internal static class MaterialConverters
{
    public static MaterialConverterRegistry Default { get; } = CreateDefault();

    public static MaterialConverterRegistry CreateDefault()
    {
        var vertexLit = new VertexLitGenericParser();

        // Unknown shaders used to go through the vertex lit conversion unconditionally, which stays the fallback.
        return new MaterialConverterRegistry(fallback: vertexLit)
            .Register("vertexlitgeneric", vertexLit)
            .Register("lightmappedgeneric", new LightMappedGeneric())
            .Register("refract", new RefractParser());
    }
}
