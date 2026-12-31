using CommunityToolkit.Mvvm.ComponentModel;

namespace EEE.Components.Utility;

public sealed partial class AppState : ObservableObject
{
    public static AppState Current { get; } = new();

    [ObservableProperty]
    private string themePreference = "System";

    [ObservableProperty]
    private bool isDark;

    internal void SetTheme(string preference, bool isDark)
    {
        ThemePreference = preference;
        IsDark = isDark;
    }
}
