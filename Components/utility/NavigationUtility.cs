namespace EEE.Components.Utility;

internal static class NavigationUtility
{
    public static async Task NavigateAsync(UtilityNavigationItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.Command is not null)
        {
            if (item.Command.CanExecute(null))
                item.Command.Execute(null);
            return;
        }

        if (string.IsNullOrWhiteSpace(item.Route))
            throw new InvalidOperationException($"Navigation item '{item.Name}' has no route or command.");

        if (AppShell.Current is null)
            throw new InvalidOperationException("App navigation is unavailable.");

        var route = item.Route.StartsWith("//", StringComparison.Ordinal)
            ? item.Route
            : $"//{item.Route.TrimStart('/')}";
        await AppShell.Current.NavigateAsync(route);
    }

    public static bool IsActiveRoute(string? currentPath, string? route)
    {
        if (string.IsNullOrWhiteSpace(currentPath) || string.IsNullOrWhiteSpace(route))
            return false;

        var cur = currentPath.Trim().TrimEnd('/');
        var r = route.Trim().TrimEnd('/');

        if (string.Equals(cur, r, StringComparison.OrdinalIgnoreCase))
            return true;

        var isCurHome = string.IsNullOrEmpty(cur) || cur.Equals("/home", StringComparison.OrdinalIgnoreCase) || cur.Equals("home", StringComparison.OrdinalIgnoreCase);
        var isRouteHome = string.IsNullOrEmpty(r) || r.Equals("/home", StringComparison.OrdinalIgnoreCase) || r.Equals("home", StringComparison.OrdinalIgnoreCase);
        if (isCurHome && isRouteHome)
            return true;

        if ((r.Equals("/store", StringComparison.OrdinalIgnoreCase) || r.Equals("store", StringComparison.OrdinalIgnoreCase)) &&
            (cur.StartsWith("/store", StringComparison.OrdinalIgnoreCase) || cur.StartsWith("/product", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if ((r.Equals("/stock", StringComparison.OrdinalIgnoreCase) && cur.StartsWith("/stock", StringComparison.OrdinalIgnoreCase)) ||
            (r.Equals("/sales", StringComparison.OrdinalIgnoreCase) && cur.StartsWith("/sales", StringComparison.OrdinalIgnoreCase)) ||
            (r.Equals("/count", StringComparison.OrdinalIgnoreCase) && cur.StartsWith("/count", StringComparison.OrdinalIgnoreCase)) ||
            (r.Equals("/expenses", StringComparison.OrdinalIgnoreCase) && cur.StartsWith("/expenses", StringComparison.OrdinalIgnoreCase)) ||
            (r.Equals("/vitals", StringComparison.OrdinalIgnoreCase) && cur.StartsWith("/vitals", StringComparison.OrdinalIgnoreCase)) ||
            (r.Equals("/staff", StringComparison.OrdinalIgnoreCase) && cur.StartsWith("/staff", StringComparison.OrdinalIgnoreCase)) ||
            (r.Equals("/admin", StringComparison.OrdinalIgnoreCase) && cur.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)) ||
            (r.Equals("/inventory", StringComparison.OrdinalIgnoreCase) && cur.StartsWith("/inventory", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }
}
