using EEE.Components.Utility;

namespace EEE.ClientApp;

// Per-route settings and content. The visible app chrome lives in AppShell.
[ContentProperty(nameof(PageContent))]
public sealed class RouteLayout : ContentView
{
    public static readonly BindableProperty PageContentProperty = BindableProperty.Create(
        nameof(PageContent), typeof(View), typeof(RouteLayout),
        propertyChanged: (owner, _, value) =>
        {
            var route = (RouteLayout)owner;
            if (value is View view) ConfigureScroll(view, route);
            route.Content = (View?)value;
        });

    private static void ConfigureScroll(View view, RouteLayout route)
    {
        if (view is RouteScrollView scroll) { scroll.Configure(route); return; }
        if (view is ContentView { Content: View content }) ConfigureScroll(content, route);
        else if (view is Border { Content: View borderContent }) ConfigureScroll(borderContent, route);
        else if (view is Layout layout)
            foreach (var child in layout.Children.OfType<View>()) ConfigureScroll(child, route);
    }

    public static readonly BindableProperty CurrentPathProperty = BindableProperty.Create(
        nameof(CurrentPath), typeof(string), typeof(RouteLayout), "/",
        propertyChanged: (owner, _, _) => AppShell.Current?.UpdateRouteLayout((RouteLayout)owner));

    public static readonly BindableProperty IsFullBleedContentProperty = BindableProperty.Create(
        nameof(IsFullBleedContent), typeof(bool), typeof(RouteLayout), false,
        propertyChanged: (owner, _, _) => AppShell.Current?.UpdateRouteLayout((RouteLayout)owner));

    public string CurrentPath { get => (string)GetValue(CurrentPathProperty); set => SetValue(CurrentPathProperty, value); }
    public bool IsFullBleedContent { get => (bool)GetValue(IsFullBleedContentProperty); set => SetValue(IsFullBleedContentProperty, value); }
    public string ApiBaseUrl { get; set; } = AppEnvironment.ApiBaseUrl;
    public View? PageContent { get => (View?)GetValue(PageContentProperty); set => SetValue(PageContentProperty, value); }

    public event Action<object?, DiscoveryCategory>? CategorySelected;
    public event Action<object?, Exception>? NavigationFailed;

    internal void RaiseCategorySelected(DiscoveryCategory category) => CategorySelected?.Invoke(this, category);
    internal void RaiseNavigationFailed(Exception exception) => NavigationFailed?.Invoke(this, exception);

    public Task NavigateToAsync(string path) => AppShell.Current?.SharedLayout.NavigateToAsync(path) ?? Task.CompletedTask;
    public void ShowNotification(string title, string description = "") =>
        AppShell.Current?.SharedLayout.ShowNotification(title, description);
}
