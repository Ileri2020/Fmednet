using EEE.ClientApp;
using EEE.ClientApp.Pages;
using EEE.Components.UI;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace EEE;

public partial class AppShell : ContentPage
{
    private readonly IServiceProvider _services;
    private readonly Dictionary<string, RoutedView> _views = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<string> _history = new();
    private readonly SemaphoreSlim _navigationGate = new(1, 1);
    private RouteLayout? _activeLayout;
    private long _navigationIntent;
    private bool _started;

    public static AppShell? Current { get; private set; }
    internal RootLayout SharedLayout { get; private set; } = null!;
    public string CurrentRoute { get; private set; } = string.Empty;

    private static readonly Dictionary<string, Func<IServiceProvider, RoutedView>> Routes = new(StringComparer.OrdinalIgnoreCase)
    {
#if ANDROID_NORMAL_APP
        ["home"] = services => services.GetRequiredService<HomePage>(),
        ["store"] = services => services.GetRequiredService<StorePage>(),
        ["product"] = services => services.GetRequiredService<ProductDetailsPage>(),
        ["account"] = services => services.GetRequiredService<AccountPage>(),
        ["settings"] = services => services.GetRequiredService<SettingsPage>(),
        ["blog"] = services => services.GetRequiredService<BlogPage>(),
        ["cart"] = services => services.GetRequiredService<CartPage>(),
        ["contact"] = services => services.GetRequiredService<ContactPage>(),
        ["pharmacist"] = services => services.GetRequiredService<PharmacistPage>(),
        ["about"] = services => services.GetRequiredService<AboutPage>(),
        ["help"] = services => services.GetRequiredService<HelpPage>(),
        ["privacy"] = services => services.GetRequiredService<PrivacyPage>(),
        ["terms"] = services => services.GetRequiredService<TermsPage>(),
#elif ANDROID_INVENTORY_APP
        ["account"] = services => services.GetRequiredService<AccountPage>(),
        ["settings"] = services => services.GetRequiredService<SettingsPage>(),
        ["sales"] = services => services.GetRequiredService<SalesPage>(),
        ["multisales"] = services => services.GetRequiredService<MultiSalesPage>(),
        ["stock"] = services => services.GetRequiredService<StockPage>(),
        ["count"] = services => services.GetRequiredService<CountPage>(),
        ["expenses"] = services => services.GetRequiredService<ExpensesPage>(),
        ["admin"] = services => services.GetRequiredService<AdminPage>(),
        ["admin/database-migration"] = services => services.GetRequiredService<DatabaseMigrationPage>(),
        ["analytics"] = services => services.GetRequiredService<AnalyticsPage>(),
        ["staff"] = services => services.GetRequiredService<StaffPage>(),
        ["vitals"] = services => services.GetRequiredService<VitalsPage>(),
        ["sheet"] = services => services.GetRequiredService<SheetPage>(),
        ["sync"] = services => services.GetRequiredService<DesktopSyncPage>(),
#else
        ["home"] = services => services.GetRequiredService<HomePage>(),
        ["store"] = services => services.GetRequiredService<StorePage>(),
        ["product"] = services => services.GetRequiredService<ProductDetailsPage>(),
        ["account"] = services => services.GetRequiredService<AccountPage>(),
        ["settings"] = services => services.GetRequiredService<SettingsPage>(),
        ["sales"] = services => services.GetRequiredService<SalesPage>(),
        ["multisales"] = services => services.GetRequiredService<MultiSalesPage>(),
        ["stock"] = services => services.GetRequiredService<StockPage>(),
        ["blog"] = services => services.GetRequiredService<BlogPage>(),
        ["cart"] = services => services.GetRequiredService<CartPage>(),
        ["contact"] = services => services.GetRequiredService<ContactPage>(),
        ["pharmacist"] = services => services.GetRequiredService<PharmacistPage>(),
        ["count"] = services => services.GetRequiredService<CountPage>(),
        ["expenses"] = services => services.GetRequiredService<ExpensesPage>(),
        ["admin"] = services => services.GetRequiredService<AdminPage>(),
        ["admin/database-migration"] = services => services.GetRequiredService<DatabaseMigrationPage>(),
        ["analytics"] = services => services.GetRequiredService<AnalyticsPage>(),
        ["staff"] = services => services.GetRequiredService<StaffPage>(),
        ["vitals"] = services => services.GetRequiredService<VitalsPage>(),
        ["sheet"] = services => services.GetRequiredService<SheetPage>(),
        ["about"] = services => services.GetRequiredService<AboutPage>(),
        ["help"] = services => services.GetRequiredService<HelpPage>(),
        ["privacy"] = services => services.GetRequiredService<PrivacyPage>(),
        ["terms"] = services => services.GetRequiredService<TermsPage>(),
#if INVENTORY_LOCAL_DB
        ["sync"] = services => services.GetRequiredService<DesktopSyncPage>(),
#endif
#endif
    };

    // Warm public routes at startup; protected routes are warmed only for signed-in users.
    internal static readonly string[] StartupPreMountRoutes =
    {
        "home", "store", "account", "settings", "sales", "stock", "count", "expenses",
        "about", "help", "privacy", "terms", "contact"
    };

    private static IReadOnlyList<string> GetPreMountRoutes()
    {
#if ANDROID_NORMAL_APP
        return ["home", "store", "about", "account"];
#elif ANDROID_INVENTORY_APP
        return ["sales", "stock", "count", "account"];
#else
        return StartupPreMountRoutes
            .Concat(Routes.Keys
                .Where(route => !route.StartsWith("admin", StringComparison.OrdinalIgnoreCase)
                    && !route.Contains("analytics", StringComparison.OrdinalIgnoreCase))
                .OrderBy(route => route, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
#endif
    }

    internal static bool IsNativeRoute(string route) =>
        Routes.ContainsKey(route.Split('?', 2)[0].Trim('/'));

    public AppShell(IServiceProvider services)
    {
        _services = services;
        InitializeComponent();
        Current = this;
        UtilityApi.RouteDataChanged -= OnRouteDataChanged;
        UtilityApi.RouteDataChanged += OnRouteDataChanged;
        Content = CreateStartupPlaceholder();
    }

    public Task StartAsync()
    {
        if (_started)
            return Task.CompletedTask;

        return StartCoreAsync();
    }

    private async Task StartCoreAsync()
    {
        await Task.Yield();
        if (SharedLayout is null)
        {
            SharedLayout = new RootLayout();
            SharedLayout.NavigationFailed += (_, exception) => _activeLayout?.RaiseNavigationFailed(exception);
            SharedLayout.PageContent = CreateStartupPlaceholder();
        }
        SharedLayout.IsStartupPreparing = true;
        Content = SharedLayout;
        try
        {
#if ANDROID_NORMAL_APP
            await ResetAsync("home");
#else
            await ResetAsync("sales");
#endif
        }
        finally
        {
            SharedLayout.IsStartupPreparing = false;
        }
        _started = true;
        UtilityApi.BeginStartupRoutePreparation();
        _ = PrepareStartupRoutesAsync();
    }

    private async Task PrepareStartupRoutesAsync()
    {
        try
        {
            await Task.Delay(500);
            await WarmStartupRouteViewsAsync(warmRouteData: false);
        }
        finally
        {
            UtilityApi.CompleteStartupRoutePreparation();
        }
        await SharedLayout.StartDeferredStartupContextAsync();
        await WarmStartupRouteViewsAsync(prepareLayouts: false);
    }

    private async Task WarmStartupRouteViewsAsync(bool prepareLayouts = true, bool warmRouteData = true)
    {
        await Task.Yield();
        var routesToPrepare = GetPreMountRoutes();
        for (var order = 0; order < routesToPrepare.Count; order++)
        {
#if ANDROID
            do
            {
                await Task.Delay(100);
            } while (UiIdle.Busy(1500));
#endif
            var route = routesToPrepare[order];
            if (!Routes.ContainsKey(route))
                continue;

            RoutedView? preparedView = null;
            var activatedForWarmup = false;
            IDisposable? startupPreRenderScope = null;
            try
            {
                if (prepareLayouts)
                {
                    var layoutReady = Task.CompletedTask;
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        var view = GetRouteView(route);
                        preparedView = view;
                        SharedLayout.PrepareRouteView(order, view, route);
                        startupPreRenderScope = UtilityApi.EnterStartupRoutePreRender();
                        layoutReady = SharedLayout.SetRouteViewWarming(view, true);
                    });
                    await layoutReady;
                }
                else
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        if (_views.TryGetValue(route, out var view))
                            preparedView = view;
                    });

                if (warmRouteData && preparedView is not null && ShouldWarmRouteData(route))
                {
                    if (!string.Equals(route, CurrentRoute.Split('?', 2)[0], StringComparison.OrdinalIgnoreCase))
                    {
                        await MainThread.InvokeOnMainThreadAsync(() => preparedView!.SetRouteActive(true));
                        activatedForWarmup = true;
                    }
                    await preparedView!.WarmInitialLoadAsync();
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or TypeInitializationException)
            {
                System.Diagnostics.Debug.WriteLine($"Could not warm route '{route}': {exception}");
                MainThread.BeginInvokeOnMainThread(() =>
                    SharedLayout.ShowNotification(
                        "Screen not prepared",
                        $"The {route} screen will load normally when opened."));
            }
            finally
            {
                if (preparedView is { } view && (prepareLayouts || activatedForWarmup))
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        if (activatedForWarmup)
                            view.SetRouteActive(false);
                        if (prepareLayouts)
                            SharedLayout.SetRouteViewWarming(view, false);
                    });
                startupPreRenderScope?.Dispose();
            }

            if (order + 1 < routesToPrepare.Count)
                await Task.Delay(16);
        }
    }

    private bool ShouldWarmRouteData(string route)
    {
        if (route is "home" or "store" or "account" or "settings" or "blog" or "cart"
            or "contact" or "pharmacist" or "about" or "help" or "privacy" or "terms")
            return true;

        return CommerceSessionState.CurrentUser is not null
            && route is ("sales" or "multisales" or "stock" or "count" or "expenses"
                or "staff" or "vitals" or "sheet" or "sync");
    }

    public Task NavigateAsync(string route) => NavigateCoreAsync(route, NavigationAction.Push);
    public Task PushAsync(string route) => NavigateCoreAsync(route, NavigationAction.Push);
    public Task ReplaceAsync(string route) => NavigateCoreAsync(route, NavigationAction.Replace);
    public Task ResetAsync(string route) => NavigateCoreAsync(route, NavigationAction.Reset);
    public Task NavigateTabAsync(string route) => ResetAsync(route);

    public async Task<bool> GoBackAsync()
    {
        var navigationIntent = Interlocked.Increment(ref _navigationIntent);
        await _navigationGate.WaitAsync();
        try
        {
            var navigated = false;
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (navigationIntent != Interlocked.Read(ref _navigationIntent))
                    return;
                if (!_history.TryPeek(out var previous) || !ShowRoute(previous))
                    return;

                _history.Pop();
                navigated = true;
            });
            return navigated;
        }
        finally
        {
            _navigationGate.Release();
        }
    }

    internal Task RefreshCurrentRouteAsync()
    {
        return SharedLayout?.PageContent is RoutedView view
            ? view.RefreshInitialLoadAsync()
            : Task.CompletedTask;
    }

    private async Task NavigateCoreAsync(string route, NavigationAction action)
    {
        var navigationIntent = Interlocked.Increment(ref _navigationIntent);
        await _navigationGate.WaitAsync();
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                if (navigationIntent != Interlocked.Read(ref _navigationIntent))
                    return;

                var target = NormalizeRoute(route);
                var previousRoute = CurrentRoute;
                var changed = ShowRoute(target);
                if (action == NavigationAction.Reset)
                    _history.Clear();
                else if (!changed)
                    return;
                else if (action == NavigationAction.Push && previousRoute.Length > 0)
                    _history.Push(previousRoute);
            });
        }
        finally
        {
            _navigationGate.Release();
        }
    }

    private static string NormalizeRoute(string route)
    {
        var target = route.Trim().TrimStart('/');
        if (target.Length == 0)
            return "home";

        var routeName = target.Split('?', 2)[0];
        if (string.Equals(routeName, "login", StringComparison.OrdinalIgnoreCase))
            return "account?auth=login";
        if (string.Equals(routeName, "signup", StringComparison.OrdinalIgnoreCase))
            return "account?auth=signup";
        return target;
    }

    private void OnRouteDataChanged(Uri? mutationUri) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            foreach (var (route, view) in _views)
            {
                if (UtilityApi.MutationAffectsRoute(mutationUri, route))
                    view.MarkInitialLoadStale();
            }
        });

    private bool ShowRoute(string target)
    {
        if (string.Equals(CurrentRoute, target, StringComparison.OrdinalIgnoreCase))
            return false;

        var parts = target.Split('?', 2);
        var name = parts[0].Trim('/');
        var measurement = UiPerformance.BeginNavigation(name);
        var sameRoute = string.Equals(CurrentRoute.Split('?')[0], name, StringComparison.OrdinalIgnoreCase);
        var view = sameRoute && SharedLayout.PageContent is RoutedView active ? active : GetRouteView(name);
        measurement?.MarkConstructed();
        var layout = FindRouteLayout(view);
        if (layout is null)
            throw new InvalidOperationException($"Route '{name}' has no route layout.");

        var query = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        if (parts.Length > 1)
        {
            foreach (var pair in parts[1].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var entry = pair.Split('=', 2);
                query[Uri.UnescapeDataString(entry[0])] = entry.Length > 1
                    ? System.Net.WebUtility.UrlDecode(entry[1]) : string.Empty;
            }
        }

        CurrentRoute = target;
        _activeLayout = layout;
        SharedLayout.ApiBaseUrl = layout.ApiBaseUrl;
        SharedLayout.CurrentPath = layout.CurrentPath;
        SharedLayout.IsFullBleedContent = layout.IsFullBleedContent;
        if (!ReferenceEquals(SharedLayout.PageContent, view))
            SharedLayout.PageContent = view;
        if (view is IQueryAttributable queryTarget)
            queryTarget.ApplyQueryAttributes(query);
        view.RetryInitialLoadIfFailed();
        measurement?.Observe(view);
        return true;
    }

    private RoutedView GetRouteView(string name)
    {
        if (_views.TryGetValue(name, out var cached)) return cached;
        if (name.Equals("smoke", StringComparison.OrdinalIgnoreCase))
            return _views[name] = CreateSmokeView();
        if (!Routes.TryGetValue(name, out var createView))
            throw new InvalidOperationException($"Unknown app route: {name}");
        var view = createView(_services);
        return _views[name] = view;
    }

    private static RouteLayout? FindRouteLayout(View? view)
    {
        if (view is RouteLayout route) return route;
        if (view is ContentView content) return FindRouteLayout(content.Content);
        if (view is Border border) return FindRouteLayout(border.Content);
        if (view is Layout layout)
            foreach (var child in layout.Children.OfType<View>())
                if (FindRouteLayout(child) is { } found) return found;
        return null;
    }

    internal void UpdateRouteLayout(RouteLayout layout)
    {
        if (!ReferenceEquals(_activeLayout, layout)) return;
        SharedLayout.CurrentPath = layout.CurrentPath;
        SharedLayout.IsFullBleedContent = layout.IsFullBleedContent;
    }

    internal void SelectFooterCategory(DiscoveryCategory category) =>
        _activeLayout?.RaiseCategorySelected(category);

    protected override bool OnBackButtonPressed()
    {
        if (_history.Count == 0) return base.OnBackButtonPressed();
        _ = GoBackAsync();
        return true;
    }

    private static View CreateStartupPlaceholder() => new Grid
    {
        HorizontalOptions = LayoutOptions.Fill,
        VerticalOptions = LayoutOptions.Fill,
        Children =
        {
            new ActivityIndicator
            {
                IsRunning = true,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            }
        }
    };

    private enum NavigationAction
    {
        Push,
        Replace,
        Reset
    }

    private static RoutedView CreateSmokeView()
    {
        var iconCheck = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new SocialIcon { PathData = SocialIconPaths.WhatsApp, WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSpacing5_5", 22), HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSpacing5_5", 22) },
                new Microsoft.Maui.Controls.Label { Text = "Contact assistance icon smoke test", VerticalTextAlignment = TextAlignment.Center }
            }
        };
        var content = new VerticalStackLayout
        {
            Padding = 24, Spacing = 24,
            Children = { new CarouselDataProbe(), iconCheck }
        };
        return new RoutedView
        {
            Content = new RouteLayout
            {
                CurrentPath = "/home", IsFullBleedContent = true,
                PageContent = new RouteScrollView { Body = content }
            }
        };
    }
}
