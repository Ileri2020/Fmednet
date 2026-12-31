using EEE.Components.Utility;

namespace EEE.ClientApp;

// A footer belongs to its route's scroll tree and is never reparented on navigation.
public sealed class RouteFooter : Footer
{
    public RouteFooter()
    {
        NavigationHandler = path =>
        {
            var shell = AppShell.Current
                ?? throw new InvalidOperationException("App navigation is unavailable.");
            return shell.SharedLayout.NavigateToAsync(path);
        };
        CategoryNavigationHandler = category =>
        {
            if (string.IsNullOrWhiteSpace(category.Name))
                throw new InvalidOperationException("The selected category has no name.");

            var shell = AppShell.Current
                ?? throw new InvalidOperationException("App navigation is unavailable.");
            var path = $"/store?categoryName={Uri.EscapeDataString(category.Name)}";
            return shell.SharedLayout.NavigateToAsync(path);
        };
        RequestFailed += (_, error) => AppShell.Current?.SharedLayout.ShowNotification("Footer unavailable", error.Message);
        Loaded += (_, _) =>
        {
            if (AppShell.Current is not { } shell) return;
            ApiBaseUrl = shell.SharedLayout.ApiBaseUrl;
            SetBinding(CurrentPathProperty, new Binding(nameof(RootLayout.CurrentPath), source: shell.SharedLayout));
        };
    }
}
