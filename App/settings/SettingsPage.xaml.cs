using EEE.Components.Utility;

namespace EEE.ClientApp.Pages;

public partial class SettingsPage : RoutedView
{
    private string _selectedTheme = AppSettings.ThemePreference;
    private string _selectedFontFamily = AppSettings.DefaultFontFamily;
    private string _storeCardLayout = AppSettings.StoreCardLayout;
    private double _defaultTextSize = AppSettings.DefaultTextSize;
    private bool _rememberLastLogin = AppSettings.RememberLastLogin;
    private bool _hasStatus;
    private string _statusMessage = string.Empty;

    public SettingsPage()
    {
        InitializeComponent();
        BindingContext = this;
        ThemeOptions = AppSettings.ThemeOptions;
        FontFamilyOptions = AppSettings.FontFamilyOptions;
        StoreCardLayoutOptions = AppSettings.StoreCardLayoutOptions;
    }

    public IReadOnlyList<string> ThemeOptions { get; }
    public IReadOnlyList<string> FontFamilyOptions { get; }
    public IReadOnlyList<string> StoreCardLayoutOptions { get; }

    public string SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (_selectedTheme == value)
                return;
            AppSettings.SetThemePreference(value);
            _selectedTheme = value;
            OnPropertyChanged();
        }
    }

    public string SelectedFontFamily
    {
        get => _selectedFontFamily;
        set
        {
            if (_selectedFontFamily == value)
                return;
            AppSettings.SetDefaultFontFamily(value);
            _selectedFontFamily = value;
            OnPropertyChanged();
        }
    }

    public string StoreCardLayout
    {
        get => _storeCardLayout;
        set
        {
            if (_storeCardLayout == value)
                return;
            AppSettings.SetStoreCardLayout(value);
            _storeCardLayout = value;
            OnPropertyChanged();
        }
    }

    public double DefaultTextSize
    {
        get => _defaultTextSize;
        set
        {
            var normalized = Math.Round(Math.Clamp(value, 12, 24), 1);
            if (Math.Abs(_defaultTextSize - normalized) < 0.05)
                return;
            AppSettings.SetDefaultTextSize(normalized);
            _defaultTextSize = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DefaultTextSizeText));
        }
    }

    public string DefaultTextSizeText => $"{DefaultTextSize:0.0} pt";

    public bool RememberLastLogin
    {
        get => _rememberLastLogin;
        set
        {
            if (_rememberLastLogin == value)
                return;
            AppSettings.SetRememberLastLogin(value);
            _rememberLastLogin = value;
            OnPropertyChanged();
            _ = UpdateRememberedLoginAsync(value);
        }
    }

    public bool HasStatus { get => _hasStatus; private set { _hasStatus = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }

    private async Task UpdateRememberedLoginAsync(bool enabled)
    {
        try
        {
            await UtilityApi.SetRememberedLoginEnabledAsync(enabled);
            HasStatus = false;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.Security.SecurityException)
        {
            StatusMessage = $"Login preference could not be updated: {exception.Message}";
            HasStatus = true;
        }
    }
}
