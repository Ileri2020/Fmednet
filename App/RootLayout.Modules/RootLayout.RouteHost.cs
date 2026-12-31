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

    internal void PrepareRouteView(int order, RoutedView pageContent, string route)
    {
        if (!ReferenceEquals(pageContent, _activeRouteView))
            pageContent.SetRouteActive(false);
        var presenter = GetRoutePresenter(pageContent);
        _preparedRoutePresenters.Add(presenter);
        _preparedRouteOrders[presenter] = order;
#if ANDROID
        var routeName = route.Split('?', 2)[0].Trim('/');
        if (GetBottomTabRoutes().Any(tab =>
                string.Equals(tab.Route.Trim('/'), routeName, StringComparison.OrdinalIgnoreCase)))
            _mainTabRoutePresenters.Add(presenter);
#endif

        if (!RouteContent.Children.Contains(presenter))
            RouteContent.Children.Add(presenter);

        if (ReferenceEquals(presenter, _activePagePresenter))
            _activePageOrder = order;

        _routeViewportWidth = GetRouteViewportWidth();
        if (_routeTransitionInProgress)
        {
            if (!ReferenceEquals(presenter, _activePagePresenter))
                PreparePresenterForHiddenRender(presenter);
        }
        else
            SettlePreparedRoutePositions(_routeViewportWidth);
    }

    internal Task SetRouteViewWarming(RoutedView pageContent, bool isWarming)
    {
        var presenter = GetRoutePresenter(pageContent);
        if (ReferenceEquals(presenter, _activePagePresenter))
            return Task.CompletedTask;

        if (isWarming)
        {
            var layoutReady = WaitForRouteLayoutAsync(presenter, pageContent);
            presenter.IsVisible = true;
            presenter.Opacity = 0;
            presenter.InputTransparent = true;
            presenter.TranslationX = GetRestingRouteOffset(presenter);
            presenter.ZIndex = 0;
            return layoutReady;
        }

        PreparePresenterForHiddenRender(presenter);
        return Task.CompletedTask;
    }

    private static async Task WaitForRouteLayoutAsync(ContentView presenter, RoutedView pageContent)
    {
        bool HasLayout() =>
            presenter.Width > 0 && presenter.Height > 0
            && pageContent.Width > 0 && pageContent.Height > 0;

        if (HasLayout())
            return;

        var layoutReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler onSizeChanged = null!;
        onSizeChanged = (_, _) =>
        {
            if (HasLayout())
                layoutReady.TrySetResult(true);
        };
        presenter.SizeChanged += onSizeChanged;
        pageContent.SizeChanged += onSizeChanged;
        if (HasLayout())
            layoutReady.TrySetResult(true);

        await Task.WhenAny(layoutReady.Task, Task.Delay(750));
        presenter.SizeChanged -= onSizeChanged;
        pageContent.SizeChanged -= onSizeChanged;
    }

    private void ShowPageContent(View? pageContent)
    {
        if (pageContent is null)
            return;

        HideActiveAutocompleteDropdown();
        var presenter = pageContent is RoutedView routeView
            ? GetRoutePresenter(routeView)
            : pageContent;

        foreach (var placeholder in RouteContent.Children.OfType<View>()
                     .Where(child => !_routePresenterViews.Contains(child) && !ReferenceEquals(child, presenter))
                     .ToArray())
            RouteContent.Children.Remove(placeholder);

        if (!RouteContent.Children.Contains(presenter))
        {
            presenter.IsVisible = false;
            presenter.InputTransparent = true;
            RouteContent.Children.Add(presenter);
        }

        var previousPresenter = _activePagePresenter;
        var previousOrder = _activePageOrder;
        var targetIsPrepared = _preparedRoutePresenters.Contains(presenter);
        var targetOrder = _preparedRouteOrders.TryGetValue(presenter, out var order)
            ? order
            : (int?)null;
        var routeChanged = !ReferenceEquals(previousPresenter, presenter);
        var shouldAnimate = routeChanged
            && previousPresenter is not null
            && RouteContent.Children.Contains(previousPresenter)
            && (targetIsPrepared || _preparedRoutePresenters.Contains(previousPresenter));
#if ANDROID
        shouldAnimate = false;
#endif
        var transitionDirection = targetOrder.GetValueOrDefault()
            > previousOrder.GetValueOrDefault(-1) ? 1 : -1;
        var transitionVersion = Interlocked.Increment(ref _routeTransitionVersion);

        foreach (var child in RouteContent.Children.OfType<View>())
            child.CancelAnimations();

        if (routeChanged)
        {
#if ANDROID
            _activePagePresenter = presenter;
            _activeRouteView = pageContent as RoutedView;
            _activePageOrder = targetOrder;
            if (!shouldAnimate)
            {
                var targetRouteView = _activeRouteView;
                Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(32), () =>
                {
                    if (transitionVersion == Interlocked.Read(ref _routeTransitionVersion)
                        && ReferenceEquals(presenter, _activePagePresenter))
                        ActivateRouteView(targetRouteView);
                });
            }
#else
            _activeRouteView?.SetRouteActive(false);
            _activePagePresenter = presenter;
            _activeRouteView = pageContent as RoutedView;
            _activePageOrder = targetOrder;
            _activeRouteView?.SetRouteActive(true);
#endif
        }

        var viewportWidth = GetRouteViewportWidth();
        if (viewportWidth > 0)
            _routeViewportWidth = viewportWidth;

        foreach (var child in RouteContent.Children.OfType<View>())
        {
            if (ReferenceEquals(child, presenter))
            {
                child.IsVisible = true;
                child.Opacity = 1;
                child.InputTransparent = shouldAnimate;
                child.ZIndex = shouldAnimate ? 2 : 1;
                child.TranslationX = shouldAnimate
                    ? transitionDirection * viewportWidth
                    : 0;
            }
            else if (shouldAnimate && ReferenceEquals(child, previousPresenter))
            {
                child.IsVisible = true;
                child.Opacity = 1;
                child.InputTransparent = true;
                child.ZIndex = 1;
                child.TranslationX = 0;
            }
            else if (_preparedRoutePresenters.Contains(child))
                PreparePresenterForHiddenRender(child);
            else
            {
                child.IsVisible = false;
                child.Opacity = 0;
                child.InputTransparent = true;
                child.TranslationX = 0;
                child.ZIndex = 0;
            }
        }

        _routeTransitionInProgress = shouldAnimate;
        if (shouldAnimate)
            _ = CompleteRouteTransitionAsync(
                previousPresenter, presenter, transitionDirection, viewportWidth, transitionVersion);
        else
            SettlePreparedRoutePositions(viewportWidth);

        _routeViewLru.Remove(presenter);
        _routeViewLru.Add(presenter);
        while (_routeViewLru.Count > MaxRetainedRouteViews)
        {
            var oldestIndex = _routeViewLru.FindIndex(candidate =>
                !ReferenceEquals(candidate, _activePagePresenter)
                && !_preparedRoutePresenters.Contains(candidate));
            if (oldestIndex < 0)
                break;
            var oldest = _routeViewLru[oldestIndex];
            _routeViewLru.RemoveAt(oldestIndex);
            RouteContent.Children.Remove(oldest);
        }
    }

    private async Task CompleteRouteTransitionAsync(
        View? previousPresenter,
        View presenter,
        int transitionDirection,
        double viewportWidth,
        long transitionVersion)
    {
        var animations = new List<Task<bool>>();
        if (viewportWidth > 0)
        {
            animations.Add(presenter.TranslateToAsync(0, 0, FastRouteTransitionDuration, Easing.CubicOut));
            if (previousPresenter is not null)
                animations.Add(previousPresenter.TranslateToAsync(
                    -transitionDirection * viewportWidth, 0, FastRouteTransitionDuration, Easing.CubicOut));
        }

        await Task.WhenAll(animations);
        if (transitionVersion != Interlocked.Read(ref _routeTransitionVersion))
            return;

        _routeTransitionInProgress = false;
        SettlePreparedRoutePositions(GetRouteViewportWidth());
#if ANDROID
        if (ReferenceEquals(presenter, _activePagePresenter))
            ActivateRouteView(_activeRouteView);
#endif
    }

#if ANDROID
    private void ActivateRouteView(RoutedView? nextRouteView)
    {
        if (ReferenceEquals(_announcedActiveRouteView, nextRouteView))
            return;

        _announcedActiveRouteView?.SetRouteActive(false);
        _announcedActiveRouteView = nextRouteView;
        _announcedActiveRouteView?.SetRouteActive(true);
    }
#endif

    private double GetRouteViewportWidth() =>
        RouteContent.Width > 0 ? RouteContent.Width : Math.Max(0, Width);

    private double GetRestingRouteOffset(View presenter) =>
        _preparedRouteOrders.TryGetValue(presenter, out var order)
            ? GetRestingRouteOffset(order)
            : 0;

    private double GetRestingRouteOffset(int order)
    {
        var activeOrder = _activePageOrder ?? -1;
        if (_routeViewportWidth <= 0)
            return 0;
        return order >= activeOrder ? _routeViewportWidth : -_routeViewportWidth;
    }

    private void PreparePresenterForHiddenRender(View presenter)
    {
#if ANDROID
        presenter.IsVisible = _mainTabRoutePresenters.Contains(presenter);
#else
        presenter.IsVisible = false;
#endif
        presenter.Opacity = 0;
        presenter.InputTransparent = true;
        presenter.TranslationX = GetRestingRouteOffset(presenter);
        presenter.ZIndex = 0;
    }

    private void SettlePreparedRoutePositions(double viewportWidth)
    {
        if (viewportWidth > 0)
            _routeViewportWidth = viewportWidth;

        foreach (var presenter in RouteContent.Children.OfType<View>())
        {
            presenter.CancelAnimations();
            if (ReferenceEquals(presenter, _activePagePresenter))
            {
                presenter.IsVisible = true;
                presenter.Opacity = 1;
                presenter.InputTransparent = false;
                presenter.TranslationX = 0;
                presenter.ZIndex = 1;
            }
            else if (_preparedRoutePresenters.Contains(presenter))
                PreparePresenterForHiddenRender(presenter);
            else
            {
                presenter.IsVisible = false;
                presenter.Opacity = 0;
                presenter.InputTransparent = true;
                presenter.TranslationX = 0;
                presenter.ZIndex = 0;
            }
        }
    }

    private ContentView GetRoutePresenter(RoutedView pageContent)
    {
        if (_routePresenters.TryGetValue(pageContent, out var presenter))
            return presenter;

        presenter = new ContentView
        {
            Content = pageContent,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill
        };
        _routePresenters.Add(pageContent, presenter);
        _routePresenterViews.Add(presenter);
        return presenter;
    }

    public async Task NavigateToAsync(string path)
    {
        IsDrawerOpen = false;

        if (path.IndexOf(':') > 0 && Uri.TryCreate(path, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme is not ("http" or "https" or "mailto"))
            {
                var exception = new InvalidOperationException($"Navigation to the '{uri.Scheme}' URI scheme is not supported.");
                NavigationFailed?.Invoke(this, exception);
                return;
            }

            try
            {
                await Launcher.Default.OpenAsync(uri);
            }
            catch (Exception exception) when (exception is InvalidOperationException or FeatureNotSupportedException or UriFormatException)
            {
                NavigationFailed?.Invoke(this, exception);
            }
            return;
        }

        var separator = path.IndexOf('?');
        var route = (separator >= 0 ? path[..separator] : path).Trim('/');
        var query = separator >= 0 ? path[(separator + 1)..] : string.Empty;
#if ANDROID_NORMAL_APP
        if (IsInventoryOnlyRoute(route))
        {
            ShowNotification("Inventory app required", "Sales, stock, expenses, stock counts, and administration are available in the FutureMed Inventory app.");
            return;
        }
#elif ANDROID_INVENTORY_APP
        if (IsCustomerOnlyRoute(route))
        {
            ShowNotification("Normal app required", "Shopping and public information pages are available in the FutureMed Pharmacy app.");
            return;
        }
#endif
        NavigationRequested?.Invoke(this, path);

#if INVENTORY_LOCAL_DB
        if (route.Equals("sync", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateShellAsync("sync");
            return;
        }
#endif

        if (route.Length == 0 || route.Equals("home", StringComparison.OrdinalIgnoreCase))
        {
#if ANDROID_INVENTORY_APP
            await NavigateShellAsync("sales");
            return;
#else
            if (AppShell.Current?.CurrentRoute.Equals("home", StringComparison.OrdinalIgnoreCase) == true)
            {
                var sv = FindScrollView(PageContent);
                if (sv is not null)
                    await sv.ScrollToAsync(0, 0, true);
                return;
            }
            await NavigateShellAsync("//home");
            return;
#endif
        }

        if (route.Equals("store", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateShellAsync(string.IsNullOrWhiteSpace(query) ? "store" : $"store?{query}");
            return;
        }

        if (route.Equals("products", StringComparison.OrdinalIgnoreCase))
        {
            // The native store is the shared product catalogue and search experience.
            await NavigateShellAsync(string.IsNullOrWhiteSpace(query) ? "store" : $"store?{query}");
            return;
        }

        if (route.StartsWith("store/", StringComparison.OrdinalIgnoreCase))
        {
            var productId = route["store/".Length..];
            await NavigateShellAsync($"product?id={Uri.EscapeDataString(Uri.UnescapeDataString(productId))}");
            return;
        }

        if (route.Equals("account", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateShellAsync("account");
            return;
        }

        if (route.Equals("settings", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateShellAsync("settings");
            return;
        }

        if (route.Equals("admin", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateManagementPageAsync("admin", string.Empty, query);
            return;
        }

        if (route.Equals("admin/analytics", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateManagementPageAsync("analytics", string.Empty, query);
            return;
        }

        if (route.Equals("inventory/analytics", StringComparison.OrdinalIgnoreCase))
        {
            var analyticsQuery = string.IsNullOrWhiteSpace(query) ? "mode=inventory" : $"{query}&mode=inventory";
            await NavigateManagementPageAsync("analytics", string.Empty, analyticsQuery);
            return;
        }

        if (route.Equals("inventory", StringComparison.OrdinalIgnoreCase))
        {
            var analyticsQuery = string.IsNullOrWhiteSpace(query) ? "mode=inventory" : $"{query}&mode=inventory";
            await NavigateManagementPageAsync("analytics", string.Empty, analyticsQuery);
            return;
        }

        if (route.Equals("login", StringComparison.OrdinalIgnoreCase)
            || route.Equals("signup", StringComparison.OrdinalIgnoreCase)
            || route.Equals("staff", StringComparison.OrdinalIgnoreCase)
            || route.Equals("vitals", StringComparison.OrdinalIgnoreCase)
            || route.Equals("sheet", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateManagementPageAsync(route, string.Empty, query);
            return;
        }

        if (route.Equals("about", StringComparison.OrdinalIgnoreCase)
            || route.Equals("help", StringComparison.OrdinalIgnoreCase)
            || route.Equals("lunch", StringComparison.OrdinalIgnoreCase)
            || route.Equals("privacy", StringComparison.OrdinalIgnoreCase)
            || route.Equals("terms", StringComparison.OrdinalIgnoreCase)
            || route.Equals("myui", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateManagementPageAsync(route, string.Empty, query);
            return;
        }

        if (route.Equals("blog", StringComparison.OrdinalIgnoreCase)
            || route.Equals("cart", StringComparison.OrdinalIgnoreCase)
            || route.Equals("contact", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateManagementPageAsync(route, string.Empty, query);
            return;
        }

        if (route.Equals("count", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("count/", StringComparison.OrdinalIgnoreCase))
        {
            var subPath = route.Length > "count".Length ? route["count/".Length..] : string.Empty;
            await NavigateManagementPageAsync("count", subPath, query);
            return;
        }

        if (route.Equals("expenses", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("expenses/", StringComparison.OrdinalIgnoreCase))
        {
            var subPath = route.Length > "expenses".Length ? route["expenses/".Length..] : string.Empty;
            await NavigateManagementPageAsync("expenses", subPath, query);
            return;
        }

        if (route.Equals("sales", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("sales/", StringComparison.OrdinalIgnoreCase))
        {
            var subPath = route.Length > "sales".Length ? route["sales/".Length..] : string.Empty;
            await NavigateManagementPageAsync("sales", subPath, query);
            return;
        }

        if (route.Equals("multisales", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("multisales/", StringComparison.OrdinalIgnoreCase))
        {
            var subPath = route.Length > "multisales".Length ? route["multisales/".Length..] : string.Empty;
            await NavigateManagementPageAsync("multisales", subPath, query);
            return;
        }

        if (route.Equals("stock", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("stock/", StringComparison.OrdinalIgnoreCase))
        {
            var subPath = route.Length > "stock".Length ? route["stock/".Length..] : string.Empty;
            await NavigateManagementPageAsync("stock", subPath, query);
            return;
        }

        if (route.StartsWith("products/", StringComparison.OrdinalIgnoreCase))
        {
            var productId = route["products/".Length..];
            await NavigateShellAsync($"product?id={Uri.EscapeDataString(Uri.UnescapeDataString(productId))}");
            return;
        }

        if (route.Equals("orders", StringComparison.OrdinalIgnoreCase))
        {
            await NavigateShellAsync("cart");
            return;
        }

        if (AppShell.IsNativeRoute(route))
        {
            await NavigateShellAsync(string.IsNullOrWhiteSpace(query) ? route : $"{route}?{query}");
            return;
        }

        try
        {
            if (string.IsNullOrWhiteSpace(ApiBaseUrl))
                throw new InvalidOperationException("Set ApiBaseUrl before opening a web page.");
            var baseUri = UtilityApi.CreateUri(ApiBaseUrl, string.Empty);
            var pageUri = new Uri(baseUri, path.TrimStart('/'));
            await Launcher.Default.OpenAsync(pageUri);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or UriFormatException or FeatureNotSupportedException)
        {
            NavigationFailed?.Invoke(this, exception);
        }
    }

    private async Task NavigateShellAsync(string route)
    {
        try
        {
            if (AppShell.Current is null)
                throw new InvalidOperationException("App navigation is unavailable.");
            var absoluteRoute = route.StartsWith("//", StringComparison.Ordinal)
                ? route
                : $"//{route.TrimStart('/')}";
            await AppShell.Current.NavigateAsync(absoluteRoute);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            NavigationFailed?.Invoke(this, exception);
        }
    }

    private static bool IsInventoryOnlyRoute(string route) =>
        IsPathOrDescendant(route, "sales")
        || IsPathOrDescendant(route, "multisales")
        || IsPathOrDescendant(route, "stock")
        || IsPathOrDescendant(route, "count")
        || IsPathOrDescendant(route, "expenses")
        || IsPathOrDescendant(route, "admin")
        || IsPathOrDescendant(route, "inventory")
        || IsPathOrDescendant(route, "staff")
        || IsPathOrDescendant(route, "vitals")
        || IsPathOrDescendant(route, "sheet")
        || IsPathOrDescendant(route, "sync")
        || IsPathOrDescendant(route, "analytics");

    private static bool IsCustomerOnlyRoute(string route) =>
        IsPathOrDescendant(route, "store")
        || IsPathOrDescendant(route, "products")
        || IsPathOrDescendant(route, "blog")
        || IsPathOrDescendant(route, "cart")
        || IsPathOrDescendant(route, "contact")
        || IsPathOrDescendant(route, "pharmacist")
        || IsPathOrDescendant(route, "about")
        || IsPathOrDescendant(route, "help")
        || IsPathOrDescendant(route, "privacy")
        || IsPathOrDescendant(route, "terms");

    private async Task NavigateManagementPageAsync(string shellRoute, string subPath, string query)
    {
        var parameters = new List<string>();
        if (!string.IsNullOrWhiteSpace(subPath))
            parameters.Add($"path={Uri.EscapeDataString(Uri.UnescapeDataString(subPath))}");
        if (!string.IsNullOrWhiteSpace(query))
            parameters.Add(query);
        await NavigateShellAsync(parameters.Count == 0 ? shellRoute : $"{shellRoute}?{string.Join("&", parameters)}");
    }
}
