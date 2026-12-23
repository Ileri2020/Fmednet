using System.IO;
using System.Text;
using EEE.ClientApp.Pages;
using EEE.Components.Utility;
using Microsoft.Extensions.DependencyInjection;
#if WINDOWS
using Microsoft.UI.Windowing;
#endif

namespace EEE;

public partial class App : Application
{
	public App(IServiceProvider services)
	{
		InitializeComponent();
		AppSettings.Apply(this);
		_services = services;
		AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
#if WINDOWS
		AppSettings.Changed += OnAppSettingsChanged;
#endif
	}

	private readonly IServiceProvider _services;

	private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
	{
		try
		{
			var directory = Path.Combine(
				Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
				AppEnvironment.StorageDirectoryName);
			Directory.CreateDirectory(directory);
			var details = $"[{DateTimeOffset.Now:O}] {e.ExceptionObject}\n---\n";
			File.AppendAllText(Path.Combine(directory, "startup-crash.log"), details, Encoding.UTF8);
		}
		catch
		{
			// Crash diagnostics must never trigger another application failure.
		}
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new AppStartupPage(() => _services.GetRequiredService<AppShell>()))
		{
			Title = AppEnvironment.Name
		};
#if WINDOWS
		window.Created += (_, _) => EnsureStandardWindowControls(window);
#endif
		return window;
	}

#if WINDOWS
	private static void EnsureStandardWindowControls(Window window)
	{
		var nativeWindow = window.Handler?.PlatformView as Microsoft.UI.Xaml.Window
			?? throw new InvalidOperationException("The Windows native window is unavailable.");
		nativeWindow.ExtendsContentIntoTitleBar = false;
		nativeWindow.Activated += (_, _) => ApplyTitleBarTheme(window);
		var appWindow = nativeWindow.AppWindow;
		var presenter = appWindow.Presenter as OverlappedPresenter;
		if (presenter is null)
		{
			appWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
			presenter = appWindow.Presenter as OverlappedPresenter
				?? throw new InvalidOperationException("The Windows window presenter could not be configured.");
		}

		presenter.IsResizable = true;
		presenter.IsMinimizable = true;
		presenter.IsMaximizable = true;
		ApplyTitleBarTheme(window);
	}

	private void OnAppSettingsChanged(object? sender, EventArgs args)
	{
		foreach (var window in Windows)
			ApplyTitleBarTheme(window);
	}

	private static void ApplyTitleBarTheme(Window window)
	{
		if (window.Handler?.PlatformView is not Microsoft.UI.Xaml.Window nativeWindow)
			return;

		var appWindow = nativeWindow.AppWindow;
		if (AppWindowTitleBar.IsCustomizationSupported())
		{
			var application = Application.Current ?? throw new InvalidOperationException("The application is unavailable.");
			var isDark = application.UserAppTheme == AppTheme.Dark
				|| (application.UserAppTheme == AppTheme.Unspecified && application.RequestedTheme == AppTheme.Dark);
			string ThemeKey(string name) => $"Theme{name}{(isDark ? "Dark" : "Light")}";
			var foreground = ToWindowsColor((Color)application.Resources[ThemeKey("Foreground")]);
			var background = ToWindowsColor((Color)application.Resources[ThemeKey("Primary")]);
			var primaryForeground = ToWindowsColor((Color)application.Resources[ThemeKey("PrimaryForeground")]);
			var hoverBackground = ToWindowsColor((Color)application.Resources[ThemeKey("AccentSecondary")]);
			var hoverForeground = foreground;
			var secondary = ToWindowsColor((Color)application.Resources[ThemeKey("Secondary")]);
			var secondaryForeground = ToWindowsColor((Color)application.Resources[ThemeKey("SecondaryForeground")]);

			appWindow.TitleBar.BackgroundColor = background;
			appWindow.TitleBar.ForegroundColor = primaryForeground;
			appWindow.TitleBar.InactiveBackgroundColor = background;
			appWindow.TitleBar.InactiveForegroundColor = primaryForeground;
			appWindow.TitleBar.ButtonBackgroundColor = background;
			appWindow.TitleBar.ButtonForegroundColor = primaryForeground;
			appWindow.TitleBar.ButtonHoverBackgroundColor = hoverBackground;
			appWindow.TitleBar.ButtonHoverForegroundColor = hoverForeground;
			appWindow.TitleBar.ButtonPressedBackgroundColor = secondary;
			appWindow.TitleBar.ButtonPressedForegroundColor = secondaryForeground;
			appWindow.TitleBar.ButtonInactiveBackgroundColor = background;
			appWindow.TitleBar.ButtonInactiveForegroundColor = primaryForeground;
		}
	}

	private static global::Windows.UI.Color ToWindowsColor(Color color) => global::Windows.UI.Color.FromArgb(
		(byte)Math.Round(color.Alpha * 255),
		(byte)Math.Round(color.Red * 255),
		(byte)Math.Round(color.Green * 255),
		(byte)Math.Round(color.Blue * 255));
#endif
}
