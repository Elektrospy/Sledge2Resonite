using Elements.Core;
using FrooxEngine;
using System;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// The texture scale and offset fields of a Resonite material. Animations and scrolling drive these, so they
/// work with every material that has them (PBS materials, UnlitMaterial and more), not just one material type.
/// </summary>
/// <remarks>
/// The materials share no base class for these fields (the common interfaces only expose plain values), but they
/// all use the same names, so the fields are looked up by name. A field is null when the material has none.
/// </remarks>
internal sealed class MaterialTextureTransform
{
    private MaterialTextureTransform(
        IField<float2> scale, IField<float2> offset, IField<float2> detailScale, IField<float2> detailOffset)
    {
        Scale = scale;
        Offset = offset;
        DetailScale = detailScale;
        DetailOffset = detailOffset;
    }

    /// <summary>Scale and offset of the main textures, or null when the material has none.</summary>
    public IField<float2> Scale { get; }

    public IField<float2> Offset { get; }

    /// <summary>Scale and offset of the detail texture, or null for materials without a detail layer.</summary>
    public IField<float2> DetailScale { get; }

    public IField<float2> DetailOffset { get; }

    public bool SupportsMain => Scale != null && Offset != null;

    public bool SupportsDetail => DetailScale != null && DetailOffset != null;

    public static MaterialTextureTransform For(Component material) => new(
        Find(material, "TextureScale"),
        Find(material, "TextureOffset"),
        Find(material, "DetailTextureScale"),
        Find(material, "DetailTextureOffset"));

    private static IField<float2> Find(Component material, string name)
    {
        try
        {
            // Only the sync field is useful: the common material interfaces also have a property with this
            // name that holds a plain float2, which cannot be driven.
            return ComponentReflection.Get(material, name, value => value is IField<float2>) as IField<float2>;
        }
        catch (MissingMemberException)
        {
            return null;
        }
    }
}
