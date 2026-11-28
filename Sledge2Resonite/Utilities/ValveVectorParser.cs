using Elements.Core;
using Sledge2Resonite.Valve;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// Converts VMT vector values into engine vectors. <c>{255 128 0}</c> is read as 0-255,
/// <c>[1 .5 0]</c> and bare numbers as 0-1 (see <see cref="VmtVector"/>).
/// </summary>
internal static class ValveVectorParser
{
    public static bool TryParseFloat2(string valveValue, out float2 result)
    {
        if (!VmtVector.TryParse(valveValue, out VmtVector vector))
        {
            result = float2.Zero;
            return false;
        }

        float[] components = vector.ToUnitRange(2);
        result = new float2(components[0], components[1]);
        return true;
    }

    public static bool TryParseFloat3(string valveValue, out float3 result)
    {
        if (!VmtVector.TryParse(valveValue, out VmtVector vector))
        {
            result = float3.Zero;
            return false;
        }

        float[] components = vector.ToUnitRange(3);
        result = new float3(components[0], components[1], components[2]);
        return true;
    }
}
