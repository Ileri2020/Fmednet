using System.IO;
using System.Text;
using EEE.ClientApp.Pages;
using EEE.Components.Utility;
using Microsoft.Extensions.DependencyInjection;
#if WINDOWS
using Microsoft.UI;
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
		if (AppWindowTitleBar.IsCustomizationSupported())
		{
			appWindow.TitleBar.ButtonForegroundColor = Microsoft.UI.Colors.Black;
			appWindow.TitleBar.ButtonInactiveForegroundColor = Microsoft.UI.Colors.Gray;
			appWindow.TitleBar.ButtonHoverForegroundColor = Microsoft.UI.Colors.Black;
			appWindow.TitleBar.ButtonPressedForegroundColor = Microsoft.UI.Colors.Black;
		}
	}
#endif
}
