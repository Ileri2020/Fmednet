using EEE.Components.Utility;

namespace EEE.ClientApp;

// A footer belongs to its route's scroll tree and is never reparented on navigation.
public sealed class RouteFooter : Footer
{
    public RouteFooter()
    {
        NavigationRequested += async (_, path) =>
        {
            if (AppShell.Current is { } shell) await shell.SharedLayout.NavigateToAsync(path);
        };
        CategorySelected += (_, category) => AppShell.Current?.SelectFooterCategory(category);
        RequestFailed += (_, error) => AppShell.Current?.SharedLayout.ShowNotification("Footer unavailable", error.Message);
        Loaded += (_, _) =>
        {
            if (AppShell.Current is not { } shell) return;
            ApiBaseUrl = shell.SharedLayout.ApiBaseUrl;
            SetBinding(CurrentPathProperty, new Binding(nameof(RootLayout.CurrentPath), source: shell.SharedLayout));
        };
    }
}
