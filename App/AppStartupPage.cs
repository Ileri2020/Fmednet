using EEE;
using EEE.Components.Utility;
using Microsoft.Maui.Controls;
using TailwindStyle = EEE.Components.UI.TailwindStyle;

namespace EEE.ClientApp.Pages;

public sealed class AppStartupPage : ContentPage
{
    private readonly Func<AppShell> _createShell;
    private readonly ActivityIndicator _activityIndicator;
    private readonly Label _statusLabel;
    private readonly Button _retryButton;
    private bool _isStarting;

    public AppStartupPage(Func<AppShell> createShell)
    {
        _createShell = createShell;
        LogStartupStage("Startup page created");
        var application = Application.Current
            ?? throw new InvalidOperationException("The application must be initialized before startup UI is created.");
        var isDarkTheme = application.UserAppTheme == AppTheme.Dark
            || (application.UserAppTheme == AppTheme.Unspecified
                && application.RequestedTheme == AppTheme.Dark);
        this.SetAppThemeColor(BackgroundColorProperty,
            (Color)application.Resources["ThemeBackgroundLight"],
            (Color)application.Resources["ThemeBackgroundDark"]);

        _activityIndicator = new ActivityIndicator
        {
            IsRunning = true,
            WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize9", 36),
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize9", 36),
        };
        _activityIndicator.SetAppThemeColor(ActivityIndicator.ColorProperty,
            (Color)application.Resources["ThemePrimaryLight"],
            (Color)application.Resources["ThemePrimaryDark"]);
        _statusLabel = new Label
        {
            Text = $"Starting {AppEnvironment.Name}...",
            HorizontalTextAlignment = TextAlignment.Center,
        };
        _statusLabel.SetAppThemeColor(Label.TextColorProperty,
            (Color)application.Resources["ThemeForegroundLight"],
            (Color)application.Resources["ThemeForegroundDark"]);
        _retryButton = new Button
        {
            Text = "Retry",
            IsVisible = false,
        };
        _retryButton.Clicked += async (_, _) => await StartShellAsync();

        var appNameLabel = new Label
        {
            Text = AppEnvironment.Name,
            FontSize = 26,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
        };
        appNameLabel.SetAppThemeColor(Label.TextColorProperty,
            (Color)application.Resources["ThemePrimaryLight"],
            (Color)application.Resources["ThemePrimaryDark"]);

        Content = new Grid
        {
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 16,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Image
                        {
                            Source = isDarkTheme ? AppEnvironment.DarkLogoAsset : AppEnvironment.LightLogoAsset,
                            WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize24", 96),
                            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize24", 96),
                            Aspect = Aspect.AspectFit,
                        },
                        appNameLabel,
                        _activityIndicator,
                        _statusLabel,
                        _retryButton,
                    },
                },
            },
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await StartShellAsync();
    }

    private async Task StartShellAsync()
    {
        if (_isStarting)
            return;

        _isStarting = true;
        _retryButton.IsVisible = false;
        _activityIndicator.IsRunning = true;
        _statusLabel.Text = $"Starting {AppEnvironment.Name}...";

        AppShell? shell = null;
        Window? window = null;
        try
        {
            LogStartupStage("Resolving app shell");
            await Task.Yield();

            window = Application.Current?.Windows
                .FirstOrDefault(candidate => ReferenceEquals(candidate.Page, this))
                ?? throw new InvalidOperationException("The startup page is not attached to an application window.");
#if ANDROID
            TailwindStyle.InitializeAndroidViewport(window.Width, window.Height);
#endif
#if WINDOWS
            if (DesktopSessionDefaults.Enabled
                && CommerceSessionState.CurrentUser is null
                && !CommerceSessionState.HasCheckedSession)
                CommerceSessionState.CurrentUser = DesktopSessionDefaults.CreateStaffUser();
#endif
            shell = _createShell();
            LogStartupStage("App shell created; attaching to window");
            window.Page = shell;
            LogStartupStage("App shell attached");
            await shell.StartAsync();
        }
        catch (Exception exception)
        {
            LogStartupFailure(exception);
            if (window is not null && shell is not null && ReferenceEquals(window.Page, shell))
                window.Page = this;
            _statusLabel.Text = $"{AppEnvironment.Name} could not finish starting: {exception.Message}";
            _activityIndicator.IsRunning = false;
            _retryButton.IsVisible = true;
            _isStarting = false;
        }
    }

    private static void LogStartupFailure(Exception exception)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppEnvironment.StorageDirectoryName);
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "startup-crash.log"),
                $"[{DateTimeOffset.Now:O}] {exception}\n---\n");
        }
        catch
        {
            // Diagnostics must not prevent the startup page from showing the error.
        }
    }

    private static void LogStartupStage(string stage)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppEnvironment.StorageDirectoryName);
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "startup-crash.log"),
                $"[{DateTimeOffset.Now:O}] {stage}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must not prevent startup.
        }
    }
}
