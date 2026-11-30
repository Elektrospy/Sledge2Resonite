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
}
