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

    private void BuildBottomTabs() => UpdateBottomTabs();

    private (string Route, string Title)[] GetBottomTabRoutes()
    {
#if ANDROID_NORMAL_APP
        return [("/home", "Home"), ("/store", "Store"), ("/about", "About"), ("/account", "Account")];
#elif ANDROID_INVENTORY_APP
        return [("/sales", "Sales"), ("/stock", "Stock"), ("/count", "Stock count"), ("/account", "Account")];
#else
        var role = CommerceSessionState.CurrentUser?.Role;
        var hasSalesAccess = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase);
        return hasSalesAccess
            ? [("/home", "Home"), ("/sales", "Sales"), ("/stock", "Stock"), ("/account", "Account")]
            : [("/home", "Home"), ("/store", "Store"), ("/about", "About"), ("/account", "Account")];
#endif
    }

    private static (string Route, string Title)[] GetAllBottomTabRoutes()
    {
#if ANDROID_NORMAL_APP
        return [("/home", "Home"), ("/store", "Store"), ("/about", "About"), ("/account", "Account")];
#elif ANDROID_INVENTORY_APP
        return [("/sales", "Sales"), ("/stock", "Stock"), ("/count", "Stock count"), ("/account", "Account")];
#else
        return
        [
            ("/home", "Home"), ("/store", "Store"), ("/about", "About"),
            ("/sales", "Sales"), ("/stock", "Stock"), ("/count", "Stock count"),
            ("/account", "Account")
        ];
#endif
    }

    private void UpdateBottomTabs()
    {
        var tabs = GetBottomTabRoutes();
        if (_bottomTabItems.Count == 0)
        {
            foreach (var tab in GetAllBottomTabRoutes())
            {
                var icon = new Image
                {
                    Source = GetNavigationIcon(tab.Route),
                    WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize6", 24),
                    HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize6", 24),
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center
                };
                var border = new Border
                {
                    Padding = new Thickness(12, 8),
                    HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize12", 48),
                    StrokeThickness = 0,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(12) },
                    Content = icon
                };
                SemanticProperties.SetDescription(border, tab.Title);
                border.GestureRecognizers.Add(new TapGestureRecognizer
                {
                    Command = new Command(async () =>
                    {
                        await NavigateBottomTabAsync(tab.Route);
                    })
                });
                BottomTabItems.Children.Add(border);
                _bottomTabItems[tab.Route] = (border, icon, null);
            }
        }

        BottomTabItems.ColumnDefinitions.Clear();
        var activeRoutes = tabs.Select(tab => tab.Route).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < tabs.Length; index++)
        {
            BottomTabItems.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var tab = tabs[index];
            var controls = _bottomTabItems[tab.Route];
            controls.Border.IsVisible = true;
            Grid.SetColumn(controls.Border, index);
        }

        foreach (var (route, controls) in _bottomTabItems)
        {
            if (!activeRoutes.Contains(route))
            {
                controls.Border.IsVisible = false;
                continue;
            }
            var isActive = NavigationUtility.IsActiveRoute(CurrentPath, route)
                || (route == "/home" && CurrentPath == "/")
                || (route == "/sales" && NavigationUtility.IsActiveRoute(CurrentPath, "/multisales"));
            var iconSource = GetNavigationIcon(route);
            if (!ReferenceEquals(controls.Icon.Source, iconSource))
                controls.Icon.Source = iconSource;
            if (controls.IsActive == isActive)
                continue;

            var lightBackground = isActive
                ? (Color)Application.Current!.Resources["ThemePrimaryTintLight"]
                : Colors.Transparent;
            var darkBackground = isActive
                ? (Color)Application.Current!.Resources["ThemePrimaryTintDark"]
                : Colors.Transparent;
            controls.Border.SetAppThemeColor(Border.BackgroundColorProperty, lightBackground, darkBackground);
            controls.Icon.Opacity = isActive ? 1 : 0.68;
            _bottomTabItems[route] = (controls.Border, controls.Icon, isActive);
        }
    }

    private async Task NavigateBottomTabAsync(string route)
    {
#if ANDROID
        var navigationTimer = System.Diagnostics.Stopwatch.StartNew();
        System.Diagnostics.Debug.WriteLine($"Android bottom-tab command received: {route}");
        foreach (var (tabRoute, controls) in _bottomTabItems)
            if (controls.Border.IsVisible)
                controls.Icon.Opacity = string.Equals(tabRoute, route, StringComparison.OrdinalIgnoreCase) ? 1 : 0.68;

        await Task.Delay(16);
        if (AppShell.Current is { } shell)
            await shell.NavigateTabAsync(route);
        navigationTimer.Stop();
        System.Diagnostics.Debug.WriteLine(
            $"Android bottom-tab command completed: {route} in {navigationTimer.ElapsedMilliseconds} ms");
#else
        if (AppShell.Current is { } shell)
            await shell.NavigateTabAsync(route);
#endif
    }

    private static bool IsDesktopDataModePage(string path) =>
        IsPathOrDescendant(path, "/sales")
        || IsPathOrDescendant(path, "/multisales")
        || IsPathOrDescendant(path, "/stock")
        || IsPathOrDescendant(path, "/count")
        || IsPathOrDescendant(path, "/expenses");

    private static bool IsPathOrDescendant(string path, string root) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);

    private void OnDesktopDataModeChanged(object? sender, EventArgs args)
    {
        void Update()
        {
            UpdateChromeContext();
            _ = RefreshOfflineSyncStatusAsync();
        }

        if (MainThread.IsMainThread)
            Update();
        else
            MainThread.BeginInvokeOnMainThread(Update);
    }

    private async Task RefreshOfflineSyncStatusAsync()
    {
        if (!ShowOfflineSyncStatus)
        {
            OfflineSyncStatusText = "Offline";
            OnPropertyChanged(nameof(OfflineSyncStatusText));
            return;
        }

#if INVENTORY_LOCAL_DB
        try
        {
            var lastSync = await DesktopSyncDatabase.GetLatestModelSyncAtUtcAsync();
            OfflineSyncStatusText = lastSync is null
                ? "Offline · No local database sync completed yet"
                : $"Offline · Last sync {lastSync.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}";
        }
        catch (InvalidOperationException exception)
        {
            OfflineSyncStatusText = $"Offline · Sync status unavailable: {exception.Message}";
        }
#endif
        OnPropertyChanged(nameof(OfflineSyncStatusText));
    }

    private static ScrollView? FindScrollView(View? view)
    {
        if (view is ScrollView scrollView)
            return scrollView;
        if (view is ContentView contentView)
            return FindScrollView(contentView.Content);
        if (view is Border border)
            return FindScrollView(border.Content);
        if (view is Layout layout)
        {
            foreach (var child in layout.Children)
            {
                var result = FindScrollView(child as View);
                if (result is not null)
                    return result;
            }
        }
        return null;
    }
}
