namespace EEE.Components.UI;

/// <summary>Tailwind-inspired native metric helpers. Values are device-independent pixels.</summary>
public static class TailwindScale
{
    public static double Space(double tailwindUnit) => tailwindUnit * 4d;

    public static double Icon(double token) => ResourceNumber($"TWIcon{token:0.#}", Space(token));
    public static double Text(string token)
    {
        var suffix = token.ToLowerInvariant() switch
        {
            "xs" => "Xs", "sm" => "Sm", "base" => "Base", "lg" => "Lg", "xl" => "Xl",
            "2xl" => "2Xl", "3xl" => "3Xl", "4xl" => "4Xl", "5xl" => "5Xl", _ => "Base"
        };
        return ResourceNumber($"TWText{suffix}", 16);
    }

    public static double BreakpointSm => ResourceNumber("TWBreakpointSm", 640);
    public static double BreakpointMd => ResourceNumber("TWBreakpointMd", 768);
    public static double BreakpointLg => ResourceNumber("TWBreakpointLg", 1024);
    public static double BreakpointXl => ResourceNumber("TWBreakpointXl", 1280);
    public static double Breakpoint2Xl => ResourceNumber("TWBreakpoint2Xl", 1536);
    public static bool IsSm(double width) => width >= BreakpointSm;
    public static bool IsMd(double width) => width >= BreakpointMd;
    public static bool IsLg(double width) => width >= BreakpointLg;
    public static bool IsXl(double width) => width >= BreakpointXl;
    public static bool Is2Xl(double width) => width >= Breakpoint2Xl;

    public static int Columns(double width, int phone = 2, int small = 3, int medium = 4, int large = 5) =>
        width >= BreakpointXl ? large : width >= BreakpointLg ? medium : width >= BreakpointMd ? small : phone;

    public static double ResourceNumber(string key, double fallback) =>
        Application.Current?.Resources.TryGetValue(key, out var value) == true && value is IConvertible number
            ? number.ToDouble(System.Globalization.CultureInfo.InvariantCulture)
            : fallback;

    public static Color ThemeColor(string lightKey, string darkKey, Color fallback)
    {
        var isDark = Application.Current is { } app
            && (app.UserAppTheme == AppTheme.Dark
                || (app.UserAppTheme == AppTheme.Unspecified && app.RequestedTheme == AppTheme.Dark));
        if (Application.Current is { } current
            && current.Resources.TryGetValue(isDark ? darkKey : lightKey, out var value)
            && value is Color color)
            return color;
        return fallback;
    }

    public static string ThemeHex(string key)
    {
        if (Application.Current?.Resources.TryGetValue(key, out var value) != true || value is not Color color)
            throw new InvalidOperationException($"Theme color resource '{key}' is not available.");

        var rgb = $"{(byte)Math.Round(color.Red * 255):X2}{(byte)Math.Round(color.Green * 255):X2}{(byte)Math.Round(color.Blue * 255):X2}";
        var alpha = (byte)Math.Round(color.Alpha * 255);
        return alpha == byte.MaxValue ? $"#{rgb}" : $"#{rgb}{alpha:X2}";
    }
}
