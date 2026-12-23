using EEE.ClientApp;
using EEE.ClientApp.Pages;
using EEE.Components.UI;
using EEE.Components.Utility;
using Microsoft.Extensions.DependencyInjection;

namespace EEE;

public partial class AppShell : ContentPage
{
    private readonly IServiceProvider _services;
    private readonly Dictionary<string, RoutedView> _views = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<string> _history = new();
    private RouteLayout? _activeLayout;
    private bool _navigating;
    private static readonly HashSet<string> CachedRoutes = new(StringComparer.OrdinalIgnoreCase)
        { "home", "store", "blog", "about", "help" };

    public static AppShell? Current { get; private set; }
    public string CurrentRoute { get; private set; } = string.Empty;

    private static readonly Dictionary<string, Type> Routes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["home"] = typeof(HomePage), ["store"] = typeof(StorePage),
        ["product"] = typeof(ProductDetailsPage), ["account"] = typeof(AccountPage),
        ["settings"] = typeof(SettingsPage), ["sales"] = typeof(SalesPage),
        ["multisales"] = typeof(MultiSalesPage),
        ["stock"] = typeof(StockPage), ["blog"] = typeof(BlogPage),
        ["cart"] = typeof(CartPage), ["contact"] = typeof(ContactPage),
        ["pharmacist"] = typeof(PharmacistPage), ["count"] = typeof(CountPage),
        ["expenses"] = typeof(ExpensesPage), ["admin"] = typeof(AdminPage),
        ["analytics"] = typeof(AnalyticsPage), ["login"] = typeof(LoginPage),
        ["signup"] = typeof(SignupPage), ["staff"] = typeof(StaffPage),
        ["vitals"] = typeof(VitalsPage), ["sheet"] = typeof(SheetPage),
        ["about"] = typeof(AboutPage), ["help"] = typeof(HelpPage),
        ["privacy"] = typeof(PrivacyPage), ["terms"] = typeof(TermsPage),
#if WINDOWS
        ["sync"] = typeof(DesktopSyncPage),
#endif
    };

    public AppShell(IServiceProvider services)
    {
        _services = services;
        InitializeComponent();
        Current = this;
        SharedLayout.NavigationFailed += (_, exception) => _activeLayout?.RaiseNavigationFailed(exception);
        ShowRoute("sales", false);
    }

    public Task NavigateAsync(string route)
    {
        ShowRoute(route, true);
        return Task.CompletedTask;
    }

    internal void RefreshCurrentRoute()
    {
        if (string.IsNullOrWhiteSpace(CurrentRoute))
            return;

        var refreshRoute = $"{CurrentRoute}{(CurrentRoute.Contains('?') ? '&' : '?')}refresh={Guid.NewGuid():N}";
        ShowRoute(refreshRoute, false);
    }

    private void ShowRoute(string route, bool remember)
    {
        if (_navigating) return;
        _navigating = true;
        try
        {
            var target = route.TrimStart('/');
            if (target.Length == 0) target = "home";
            if (string.Equals(CurrentRoute, target, StringComparison.OrdinalIgnoreCase)) return;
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

            if (view is IQueryAttributable queryTarget)
                queryTarget.ApplyQueryAttributes(query);

            if (remember && CurrentRoute.Length > 0 && CurrentRoute != target)
                _history.Push(CurrentRoute);
            CurrentRoute = target;
            _activeLayout = layout;
            SharedLayout.ApiBaseUrl = layout.ApiBaseUrl;
            SharedLayout.CurrentPath = layout.CurrentPath;
            SharedLayout.IsFullBleedContent = layout.IsFullBleedContent;
            if (!ReferenceEquals(SharedLayout.PageContent, view))
                SharedLayout.PageContent = view;
            measurement?.Observe(view);
        }
        finally { _navigating = false; }
    }

    private RoutedView GetRouteView(string name)
    {
        if (_views.TryGetValue(name, out var cached)) return cached;
        if (name.Equals("smoke", StringComparison.OrdinalIgnoreCase))
            return _views[name] = CreateSmokeView();
        if (!Routes.TryGetValue(name, out var type))
            throw new InvalidOperationException($"Unknown app route: {name}");
        var view = (RoutedView)_services.GetRequiredService(type);
        if (CachedRoutes.Contains(name)) _views[name] = view;
        return view;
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
        ShowRoute(_history.Pop(), false);
        return true;
    }

    private static RoutedView CreateSmokeView()
    {
        var iconCheck = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new SocialIcon { PathData = SocialIconPaths.WhatsApp, WidthRequest = 22, HeightRequest = 22 },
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
