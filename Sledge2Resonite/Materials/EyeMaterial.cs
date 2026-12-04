using Sledge2Resonite.Valve;

namespace Sledge2Resonite.Materials;

/// <summary>
/// The rules for the eye shaders (<c>eyes</c>, <c>eyerefract</c>), without engine types so they can be unit tested.
/// An eye material has no "$basetexture": the colored part is the iris ("$iris"), the cornea ("$corneatexture") and
/// the refraction are not reproduced. The iris is used as the albedo of the vertex lit conversion, which is the closest
/// Resonite has without the eye geometry (the iris is laid out on the eyeball mesh).
/// </summary>
internal static class EyeMaterial
{
    /// <summary>
    /// Makes "$iris" the "$basetexture" of the material when it has none, so the shared PBS conversion picks it up.
    /// Returns true when the iris was used. A material that has a base texture is left alone.
    /// </summary>
    public static bool UseIrisAsBaseTexture(Vmt material)
    {
        string iris = material.GetString("$iris");
        if (iris == null || material.GetString("$basetexture") != null)
        {
            return false;
        }

        material.Data.Set("$basetexture", iris);
        return true;
    }

    /// <summary>
    /// Makes "$corneatexture" the "$normalmap" of the material when it has no normal map. SourceIO reads the cornea texture
    /// as a normal map (data, green channel flipped), which is what the normal map role does here. It is the closest
    /// Resonite has to the shape of the cornea, but not a projected cornea: the iris and the cornea are projected onto the
    /// eyeball in the Source shader, a mesh matter. Returns true when the cornea was used.
    /// </summary>
    public static bool UseCorneaAsNormalMap(Vmt material)
    {
        string cornea = material.GetString("$corneatexture");
        if (cornea == null || material.GetString("$normalmap") != null || material.GetString("$bumpmap") != null)
        {
            return false;
        }

        material.Data.Set("$normalmap", cornea);
        return true;
    }
}
