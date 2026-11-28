using System;

namespace Sledge2Resonite.Valve;

/// <summary>
/// A <c>$basetexturetransform</c> style value: "center .5 .5 scale 1 1 rotate 0 translate 0 0".
/// Every component is optional.
/// </summary>
internal sealed class TextureTransform
{
    public (float X, float Y) Center { get; private set; } = (0.5f, 0.5f);

    public (float X, float Y) Scale { get; private set; } = (1f, 1f);

    public float RotationDegrees { get; private set; }

    public (float X, float Y) Translate { get; private set; } = (0f, 0f);

    public static bool TryParse(string raw, out TextureTransform transform)
    {
        transform = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string[] tokens = raw.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        var result = new TextureTransform();
        int index = 0;

        while (index < tokens.Length)
        {
            string name = tokens[index++].ToLowerInvariant();
            switch (name)
            {
                case "center":
                    result.Center = TakePair(tokens, ref index, result.Center);
                    break;
                case "scale":
                    result.Scale = TakePair(tokens, ref index, result.Scale);
                    break;
                case "translate":
                    result.Translate = TakePair(tokens, ref index, result.Translate);
                    break;
                case "rotate":
                    float[] angle = TakeNumbers(tokens, ref index, 1);
                    if (angle.Length > 0)
                    {
                        result.RotationDegrees = angle[0];
                    }

                    break;
            }
        }

        transform = result;
        return true;
    }

    /// <summary>
    /// A single number applies to both axes. Numbers are taken only while they parse, so a
    /// partially written transform does not swallow the next keyword.
    /// </summary>
    private static (float X, float Y) TakePair(string[] tokens, ref int index, (float X, float Y) fallback)
    {
        float[] numbers = TakeNumbers(tokens, ref index, 2);
        return numbers.Length switch
        {
            0 => fallback,
            1 => (numbers[0], numbers[0]),
            _ => (numbers[0], numbers[1]),
        };
    }

    private static float[] TakeNumbers(string[] tokens, ref int index, int count)
    {
        var values = new System.Collections.Generic.List<float>();
        while (values.Count < count && index < tokens.Length
            && float.TryParse(tokens[index], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float value))
        {
            values.Add(value);
            index++;
        }

        return values.ToArray();
    }
}
