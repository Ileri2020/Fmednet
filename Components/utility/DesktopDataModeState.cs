using Microsoft.Maui.Storage;

namespace EEE.Components.Utility;

public enum DesktopDataMode
{
    Online,
    Offline,
}

public static class DesktopDataModeState
{
    private static string PreferenceKey => $"{AppEnvironment.AppSlug}.desktop.data-mode.v1";
    private static DesktopDataMode _mode = ReadMode();

    public static event EventHandler? ModeChanged;

    public static DesktopDataMode Mode => _mode;

    public static void SetMode(DesktopDataMode mode)
    {
        if (_mode == mode)
            return;

        _mode = mode;
        Preferences.Default.Set(PreferenceKey, mode.ToString());
        ModeChanged?.Invoke(null, EventArgs.Empty);
    }

    private static DesktopDataMode ReadMode() =>
        Enum.TryParse<DesktopDataMode>(Preferences.Default.Get(PreferenceKey, nameof(DesktopDataMode.Online)), out var mode)
            ? mode
            : DesktopDataMode.Online;
}
