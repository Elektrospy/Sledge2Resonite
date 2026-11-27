using Elements.Core;
using FrooxEngine;
using System.Numerics;
using System.Threading.Tasks;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// Converts Source engine self-shadowed bump maps (SSBump) into regular normal maps.
/// </summary>
internal static class SSBumpConverter
{
    private const float OneOverSqrt3 = 0.57735025882720947f;

    private static readonly Vector3[] BumpBasisTranspose =
    {
        new(0.81649661064147949f, -0.40824833512306213f, -0.40824833512306213f),
        new(0.0f, 0.70710676908493042f, -0.7071068286895752f),
        new(OneOverSqrt3, OneOverSqrt3, OneOverSqrt3),
    };

    public static async Task ConvertToNormalMapAsync(StaticTexture2D texture)
    {
        await texture.ProcessPixels(pixel =>
        {
            var rgb = new Vector3(pixel.r, pixel.g, pixel.b);
            return new color(
                ProjectOnBasis(rgb, 0),
                ProjectOnBasis(rgb, 1),
                ProjectOnBasis(rgb, 2),
                pixel.a);
        });
    }

    private static float ProjectOnBasis(Vector3 rgb, int basisIndex)
    {
        float value = Vector3.Dot(rgb, BumpBasisTranspose[basisIndex]) * 0.5f + 0.5f;
        return MathX.Clamp(value, 0f, 1f);
    }
}
