using Microsoft.Maui.Storage;

namespace EEE.Components.Utility;

public static class AppSettings
{
    public static IReadOnlyList<string> ThemeOptions { get; } = new[] { "System", "Light", "Dark" };
    public static IReadOnlyList<string> FontFamilyOptions { get; } =
        new[] { AppEnvironment.RegularFontFamily, AppEnvironment.SemiboldFontFamily };
    public static IReadOnlyList<string> StoreCardLayoutOptions { get; } =
        new[] { "Horizontal", "Vertical" };

    public static string ThemePreference => AppState.Current.ThemePreference;
    public static string StoreCardLayout
    {
        get
        {
            var value = GetSetting("store-card-layout", "Horizontal");
            return StoreCardLayoutOptions.Contains(value, StringComparer.Ordinal)
                ? value
                : "Horizontal";
        }
    }
    public static string DefaultFontFamily
    {
        get
        {
            var value = GetSetting("font-family", AppEnvironment.DefaultFontFamily);
            return FontFamilyOptions.Contains(value, StringComparer.Ordinal)
                ? value
                : AppEnvironment.DefaultFontFamily;
        }
    }
    public static double DefaultTextSize => Math.Clamp(
        GetSetting("text-size", AppEnvironment.DefaultTextSize), 12, 24);
    public static bool RememberLastLogin =>
        GetSetting("remember-login", AppEnvironment.RememberLastLoginByDefault);

    public static event EventHandler? Changed;

    public static void Apply(Application application)
    {
        var themePreference = GetSetting("theme", "System");
        application.UserAppTheme = themePreference switch
        {
            "Light" => AppTheme.Light,
            "Dark" => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };
        AppState.Current.SetTheme(themePreference, IsDarkTheme(application));
        application.Resources["AppDefaultFontFamily"] = DefaultFontFamily;
        application.Resources["AppDefaultFontSize"] = DefaultTextSize;
    }

    public static void SetThemePreference(string value)
    {
        if (!ThemeOptions.Contains(value, StringComparer.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Choose System, Light, or Dark.");
        Preferences.Default.Set(GetKey("theme"), value);
        if (Application.Current is { } application)
        {
            application.UserAppTheme = value switch
            {
                "Light" => AppTheme.Light,
                "Dark" => AppTheme.Dark,
                _ => AppTheme.Unspecified
            };
            AppState.Current.SetTheme(value, IsDarkTheme(application));
        }
        else
            AppState.Current.SetTheme(value, value == "Dark");
    }

    internal static void UpdateEffectiveTheme(AppTheme theme) =>
        AppState.Current.SetTheme(ThemePreference, theme == AppTheme.Dark);

    public static void SetStoreCardLayout(string value)
    {
        if (!StoreCardLayoutOptions.Contains(value, StringComparer.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Choose Horizontal or Vertical.");
        Preferences.Default.Set(GetKey("store-card-layout"), value);
        NotifyChanged();
    }

    public static void SetDefaultFontFamily(string value)
    {
        if (!FontFamilyOptions.Contains(value, StringComparer.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(value), value, "Choose a supported app font.");
        Preferences.Default.Set(GetKey("font-family"), value);
        NotifyChanged();
    }

    public static void SetDefaultTextSize(double value)
    {
        if (!double.IsFinite(value) || value < 12 || value > 24)
            throw new ArgumentOutOfRangeException(nameof(value), value, "Text size must be between 12 and 24.");
        Preferences.Default.Set(GetKey("text-size"), Math.Round(value, 1));
        NotifyChanged();
    }

    public static void SetRememberLastLogin(bool value)
    {
        Preferences.Default.Set(GetKey("remember-login"), value);
        NotifyChanged();
    }

    private static void NotifyChanged()
    {
        if (Application.Current is { } application)
            Apply(application);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    private static string GetKey(string setting) => $"{AppEnvironment.SettingsStoragePrefix}.{setting}.v1";

    private static bool IsDarkTheme(Application application) =>
        application.UserAppTheme == AppTheme.Dark
        || (application.UserAppTheme == AppTheme.Unspecified && application.RequestedTheme == AppTheme.Dark);

    private static T GetSetting<T>(string setting, T defaultValue)
    {
        var key = GetKey(setting);
        if (Preferences.Default.ContainsKey(key))
            return Preferences.Default.Get(key, defaultValue);

        var previousKey = $"{AppEnvironment.AppSlug}.settings.{setting}.v1";
        if (!Preferences.Default.ContainsKey(previousKey))
            return defaultValue;

        var previousValue = Preferences.Default.Get(previousKey, defaultValue);
        Preferences.Default.Set(key, previousValue);
        Preferences.Default.Remove(previousKey);
        return previousValue;
    }
}
