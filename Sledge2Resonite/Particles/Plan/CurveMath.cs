using System;
using System.Collections.Generic;
using System.Linq;

namespace Sledge2Resonite.Particles.Plan;

/// <summary>Piecewise linear curves over the proportional life (0 to 1). An empty curve is the constant 1.</summary>
internal static class CurveMath
{
    public static float Evaluate(IReadOnlyList<CurvePoint> curve, float t)
    {
        if (curve.Count == 0)
        {
            return 1f;
        }

        if (t <= curve[0].T)
        {
            return curve[0].Value;
        }

        for (int i = 1; i < curve.Count; i++)
        {
            if (t <= curve[i].T)
            {
                float span = curve[i].T - curve[i - 1].T;
                if (span <= 0f)
                {
                    return curve[i].Value;
                }

                float k = (t - curve[i - 1].T) / span;
                return curve[i - 1].Value + ((curve[i].Value - curve[i - 1].Value) * k);
            }
        }

        return curve[^1].Value;
    }

    /// <summary>
    /// The product of two curves, sampled at every point of both. Exact at those points; between them the product of two straight
    /// segments is a parabola and is kept as a straight line, which is close enough for fades and size ramps.
    /// </summary>
    public static List<CurvePoint> Multiply(IReadOnlyList<CurvePoint> a, IReadOnlyList<CurvePoint> b)
    {
        if (a.Count == 0)
        {
            return b.ToList();
        }

        if (b.Count == 0)
        {
            return a.ToList();
        }

        float[] times = [.. a.Select(p => p.T).Union(b.Select(p => p.T))];
        Array.Sort(times);
        return times.Select(t => new CurvePoint(t, Evaluate(a, t) * Evaluate(b, t))).ToList();
    }

    /// <summary>
    /// Sorts by time, clamps the times into 0 to 1 and drops a point that repeats the one before it exactly, so a malformed file
    /// cannot produce an unordered curve and equal fade times (common in real files) do not leave duplicates.
    /// </summary>
    public static List<CurvePoint> Normalize(IEnumerable<CurvePoint> points)
    {
        var sorted = points.Select(p => new CurvePoint(Math.Clamp(p.T, 0f, 1f), p.Value)).OrderBy(p => p.T).ToList();
        var result = new List<CurvePoint>(sorted.Count);
        foreach (CurvePoint point in sorted)
        {
            if (result.Count == 0 || result[^1] != point)
            {
                result.Add(point);
            }
        }

        return result;
    }
}
