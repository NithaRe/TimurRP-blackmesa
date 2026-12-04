namespace Content.Shared._BlackM.SpeechColor;

public static class SpeechBubbleColors
{
    public const float MinLightness = 0.45f;

    public const float MaxLightness = 0.95f;

    public static readonly Color[] Presets =
    {
        Color.FromHex("#F2F2F2"),
        Color.FromHex("#FFD166"),
        Color.FromHex("#FF9F6B"),
        Color.FromHex("#FF7A8A"),
        Color.FromHex("#F78FD8"),
        Color.FromHex("#B69CFF"),
        Color.FromHex("#6EC6FF"),
        Color.FromHex("#5EE6C0"),
        Color.FromHex("#A8E063"),
    };

    public static Color? Sanitize(Color? color)
    {
        if (color is not { } c)
            return null;

        var hsl = Color.ToHsl(c);
        if (hsl.Z >= MinLightness && hsl.Z <= MaxLightness && c.A >= 0.999f)
            return c;

        hsl.Z = Math.Clamp(hsl.Z, MinLightness, MaxLightness);
        hsl.W = 1f;
        return Color.FromHsl(hsl);
    }

    public static string ToHexNoAlpha(Color color)
    {
        return $"#{ToByte(color.R):X2}{ToByte(color.G):X2}{ToByte(color.B):X2}";
    }

    public static bool SameRgb(Color a, Color b)
    {
        return ToByte(a.R) == ToByte(b.R) && ToByte(a.G) == ToByte(b.G) && ToByte(a.B) == ToByte(b.B);
    }

    private static int ToByte(float value)
    {
        return (int) MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
    }
}
