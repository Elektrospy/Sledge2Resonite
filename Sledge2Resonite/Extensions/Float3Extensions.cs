using Elements.Core;
using System.Globalization;

namespace Sledge2Resonite.Extensions
{
    public static class Float3Extensions
    {
        public static bool GetFloat3FromString(this string str, out float3 float3)
        {
            if (!Utils.ParseValveNumberString(str, out string parsed))
            {
                float3 = float3.Zero;
                return false;
            }

            float3 = float3.Parse(parsed, CultureInfo.InvariantCulture);
            return true;
        }
    }
}