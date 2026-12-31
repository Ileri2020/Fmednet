using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Input;
using EEE.Components.Utility;
using EEE.Components.UI;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp;

public partial class RootLayout
{

    private void OnLoaded(object? sender, EventArgs args)
    {
        if (!_apiNotificationsSubscribed)
        {
            UtilityApi.UserNotificationRequested += OnApiNotificationRequested;
            _apiNotificationsSubscribed = true;
        }

        ProductCard.EditRequested -= OnProductEditRequested;
        ProductCard.EditRequested += OnProductEditRequested;
        ProductCard.QuickViewRequested -= OnProductQuickViewRequested;
        ProductCard.QuickViewRequested += OnProductQuickViewRequested;
        ProductCard.ProductOpenRequested -= OnProductOpenRequested;
        ProductCard.ProductOpenRequested += OnProductOpenRequested;
        if (Application.Current is { } app)
        {
            app.RequestedThemeChanged -= OnRequestedThemeChanged;
            app.RequestedThemeChanged += OnRequestedThemeChanged;
        }
        AppState.Current.PropertyChanged -= OnAppStatePropertyChanged;
        AppState.Current.PropertyChanged += OnAppStatePropertyChanged;
        SnapPrescription.OpenRequested -= OnPrescriptionOpenRequested;
        SnapPrescription.OpenRequested += OnPrescriptionOpenRequested;
        PageNav.PropertyChanged -= OnPageNavPropertyChanged;
        PageNav.PropertyChanged += OnPageNavPropertyChanged;
        DesktopDataModeState.ModeChanged -= OnDesktopDataModeChanged;
        DesktopDataModeState.ModeChanged += OnDesktopDataModeChanged;
        UpdateChromeContext();
        if (!_navigationEventsSubscribed)
        {
            CommerceSessionState.CurrentUserChanged += OnCurrentUserChanged;
            _navigationEventsSubscribed = true;
        }

        UpdateNavigationItems();
        if (!_sessionChecked)
        {
#if ANDROID
            if (IsStartupPreparing)
                _startupContextPending = true;
            else
                _ = StartRootContextInitializationAsync();
#else
            _ = StartRootContextInitializationAsync();
#endif
        }
        else
        {
#if WINDOWS
            if (DesktopSessionDefaults.Enabled
                && CommerceSessionState.CurrentUser?.Id == DesktopSessionDefaults.CreateStaffUser().Id)
                _ = DesktopSyncDatabase.SetUserAsync(CommerceSessionState.CurrentUser.Id);
#endif
            _ = LoadSidebarConcernsAsync();
            _ = RefreshOfflineSyncStatusAsync();
        }
    }

    private async Task InitializeRootContextAsync()
    {
        try
        {
            await CommerceSessionState.GetOrLoadCurrentUserAsync(ApiBaseUrl);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"Root session request failed: {exception}");
#if !WINDOWS
            CommerceSessionState.CurrentUser = null;
#endif
        }

        UpdateNavigationItems();
        NotifyUserStateChanged();
        _ = LoadSidebarConcernsAsync();
        _ = RefreshOfflineSyncStatusAsync();
    }

    private async Task LoadSidebarConcernsAsync()
    {
        if (_sidebarConcernsLoaded || string.IsNullOrWhiteSpace(ApiBaseUrl))
            return;

        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/dbhandler?model=healthConcern&limit=100");
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null);
            var concerns = await UtilityApi.ReadJsonAsync<List<CommerceConcern>>(response.Content);
            foreach (var concern in concerns
                         .Where(item => !string.IsNullOrWhiteSpace(item.Name))
                         .DistinctBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
                SidebarConcerns.Add(concern);

            _sidebarConcernsLoaded = true;
            SidebarConcernsError = string.Empty;
            UpdateDisplayedSidebarConcerns();
        }
        catch (Exception exception) when (exception is HttpRequestException
            or InvalidOperationException
            or JsonException
            or TaskCanceledException)
        {
            SidebarConcernsError = "Health concerns couldn't be loaded.";
            System.Diagnostics.Debug.WriteLine($"Sidebar health concerns request failed: {exception}");
            OnPropertyChanged(nameof(SidebarConcernsError));
            OnPropertyChanged(nameof(HasSidebarConcernsError));
        }
    }

    private void UpdateDisplayedSidebarConcerns()
    {
        DisplayedSidebarConcerns.Clear();
        foreach (var concern in _showAllSidebarConcerns
                     ? SidebarConcerns
                     : SidebarConcerns.Take(10))
            DisplayedSidebarConcerns.Add(concern);

        OnPropertyChanged(nameof(HasSidebarConcerns));
        OnPropertyChanged(nameof(HasMoreSidebarConcerns));
        OnPropertyChanged(nameof(SidebarConcernsToggleText));
    }

    private void OnUnloaded(object? sender, EventArgs args)
    {
        if (_apiNotificationsSubscribed)
        {
            UtilityApi.UserNotificationRequested -= OnApiNotificationRequested;
            _apiNotificationsSubscribed = false;
        }

        ProductCard.EditRequested -= OnProductEditRequested;
        ProductCard.QuickViewRequested -= OnProductQuickViewRequested;
        ProductCard.ProductOpenRequested -= OnProductOpenRequested;
        SnapPrescription.OpenRequested -= OnPrescriptionOpenRequested;
        PageNav.PropertyChanged -= OnPageNavPropertyChanged;
        DesktopDataModeState.ModeChanged -= OnDesktopDataModeChanged;
        if (Application.Current is { } app)
            app.RequestedThemeChanged -= OnRequestedThemeChanged;
        AppState.Current.PropertyChanged -= OnAppStatePropertyChanged;
        if (!_navigationEventsSubscribed)
            return;
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
        _navigationEventsSubscribed = false;
    }

    private async Task ToggleThemeAsync()
    {
#if ANDROID
        var themeTimer = System.Diagnostics.Stopwatch.StartNew();
        System.Diagnostics.Debug.WriteLine("Android theme-toggle command received");
        if (_isThemeChanging)
        {
            themeTimer.Stop();
            System.Diagnostics.Debug.WriteLine(
                $"Android theme-toggle command ignored while busy after {themeTimer.ElapsedMilliseconds} ms");
            return;
        }

        _isThemeChanging = true;
        OnPropertyChanged(nameof(ThemeToggleOpacity));
        try
        {
            await Task.Delay(32);
            AppSettings.SetThemePreference(AppState.Current.IsDark ? "Light" : "Dark");
        }
        finally
        {
            _isThemeChanging = false;
            OnPropertyChanged(nameof(ThemeToggleOpacity));
            themeTimer.Stop();
            System.Diagnostics.Debug.WriteLine(
                $"Android theme-toggle command completed in {themeTimer.ElapsedMilliseconds} ms");
        }
#else
        AppSettings.SetThemePreference(AppState.Current.IsDark ? "Light" : "Dark");
#endif
    }

    private void OnApiNotificationRequested(string title, string description) =>
        ShowNotification(title, description);

    private void OnPrescriptionOpenRequested(object? sender, EventArgs args) =>
        MainThread.BeginInvokeOnMainThread(() => GlobalSnapPrescription.IsOpen = true);

    private void OnCurrentUserChanged() =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            UpdateNavigationItems();
            NotifyUserStateChanged();
        });

    private void OnAppStatePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AppState.IsDark))
            OnPropertyChanged(nameof(ThemeToggleText));
    }
}
