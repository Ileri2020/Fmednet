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

    private void UpdateNavigationItems()
    {
        var role = CommerceSessionState.CurrentUser?.Role?.Trim().ToLowerInvariant();
        var isAdmin = role == "admin";
        var hasInventoryAccess = isAdmin || role == "staff";
        var isSignedIn = CommerceSessionState.CurrentUser is not null;
        var signature = $"{isAdmin}|{hasInventoryAccess}|{isSignedIn}|{ShowBottomTabs}";
        if (string.Equals(_navigationSignature, signature, StringComparison.Ordinal))
            return;

        _pendingDesktopItems = [];
        _pendingSideItems = [];
        try
        {
#if ANDROID_NORMAL_APP
            AddDesktopGeneralNavigation(includeSecondary: true);
            AddSideNavigation("/home", "Home", "⌂");
            AddSideNavigation("/products", "Products", "💊");
            AddSideNavigation("/cart", "Cart", "🛒");
            AddSideNavigation("/contact", "Contact", "💬");
            AddSideNavigation("/pharmacist", "Ask a Pharmacist", "♡");
            AddSideNavigation("/account", "My account", "👤");
            AddSideNavigation("/settings", "Settings", "⚙");
            AddSideNavigation("/about", "About", "ℹ️");
            AddSideNavigation("/help", "Help", "❓");
            AddSideNavigation("/privacy", "Privacy", "🔒");
            AddSideNavigation("/terms", "Terms", "📄");
#elif ANDROID_INVENTORY_APP
            if (hasInventoryAccess)
            {
                AddDesktopInventoryNavigation();
                if (isAdmin)
                {
                    AddDesktopNavigation("/admin", "Administration", "⚙");
                    AddDesktopNavigation("/admin/analytics", "Store analytics", "▦");
                    AddDesktopNavigation("/admin/database-migration", "Database migration", "⇄");
                    AddDesktopNavigation("/sheet", "Data sheet", "▧");
                    AddSideNavigation("/admin/database-migration", "Database migration", "⇄");
                }

                AddSideNavigation("/sales", "Sales", "$");
                AddSideNavigation("/stock", "Stock", "▦");
                AddSideNavigation("/count", "Stock count", "☷");
                AddSideNavigation("/stock/products", "Inventory products", "◇");
                AddSideNavigation("/expenses", "Expenses", "◉");
                AddSideNavigation("/vitals", "Blood pressure tracker", "♡");
                AddSideNavigation("/staff", "Register customer", "♙");
                AddSideNavigation("/inventory/analytics", "Inventory analytics", "▥");
                AddSideNavigation("/stock/all", "All stock", "▤");
                AddSideNavigation("/sync", "Database sync", "🔄");
            }

            AddSideNavigation("/account", "My account", "👤");
            AddSideNavigation("/settings", "Settings", "⚙");
#else
            if (hasInventoryAccess)
            {
                AddDesktopInventoryNavigation();
                AddDesktopGeneralNavigation();
                if (isAdmin)
                {
                    AddDesktopNavigation("/admin", "Administration", "⚙");
                    AddDesktopNavigation("/admin/analytics", "Store analytics", "▦");
                    AddDesktopNavigation("/admin/database-migration", "Database migration", "⇄");
                    AddDesktopNavigation("/sheet", "Data sheet", "▧");
                }
                AddDesktopGeneralSecondaryNavigation();
            }
            else
            {
                AddDesktopGeneralNavigation(includeSecondary: true);
#if WINDOWS
                AddDesktopNavigation("/sync", "Database sync", "⟳");
#endif
            }

            if (hasInventoryAccess)
            {
                AddSideNavigation("/sales", "Sales", "$");
                AddSideNavigation("/stock", "Stock", "▦");
                AddSideNavigation("/count", "Stock count", "☷");
                AddSideNavigation("/stock/products", "Inventory products", "◇");
                AddSideNavigation("/expenses", "Expenses", "◉");
                AddSideNavigation("/vitals", "Blood pressure tracker", "♡");
                AddSideNavigation("/staff", "Register customer", "♙");
                AddSideNavigation("/inventory/analytics", "Inventory analytics", "▥");
                AddSideNavigation("/stock/all", "All stock", "▤");
#if INVENTORY_LOCAL_DB
                AddSideNavigation("/sync", "Database sync", "🔄");
#endif
            }

            AddSideNavigation("/products", "Products", "💊");
            AddSideNavigation("/home", "Home", "⌂");
#if WINDOWS
            AddSideNavigation("/store", "Store", "▣");
#endif
            AddSideNavigation("/cart", "Cart", "🛒");
            AddSideNavigation("/contact", "Contact", "💬");
            AddSideNavigation("/pharmacist", "Ask a Pharmacist", "♡");
            AddSideNavigation("/account", "My account", "👤");
            AddSideNavigation("/settings", "Settings", "⚙");
            AddSideNavigation("/about", "About", "ℹ️");
            AddSideNavigation("/help", "Help", "❓");
            AddSideNavigation("/privacy", "Privacy", "🔒");
            AddSideNavigation("/terms", "Terms", "📄");

            if (isAdmin)
            {
                AddSideNavigation("/admin", "Administration", "⚙️");
                AddSideNavigation("/admin/analytics", "Store analytics", "📊");
                AddSideNavigation("/admin/database-migration", "Database migration", "⇄");
                AddSideNavigation("/sheet", "Data sheet", "📑");
            }
#endif
        }
        finally
        {
            SyncNavigation(DesktopNavItems, _pendingDesktopItems);
            var sideItems = _pendingSideItems!;
            if (ShowBottomTabs)
            {
                var bottomRoutes = GetBottomTabRoutes()
                    .Select(tab => tab.Route)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                sideItems = sideItems.Where(item => !bottomRoutes.Contains(item.Route)).ToList();
            }
            SyncNavigation(SideNavigationItems, sideItems);
            _pendingDesktopItems = null;
            _pendingSideItems = null;
        }
        UpdateItemsActiveState();
        _navigationSignature = signature;
        UpdateBottomTabs();
    }

    private static void SyncNavigation(ObservableCollection<UtilityNavigationItem> target, List<UtilityNavigationItem> source)
    {
        if (target.Count == 0 && target is BatchObservableCollection<UtilityNavigationItem> batch)
        {
            batch.BeginUpdate();
            try { foreach (var item in source) target.Add(item); }
            finally { batch.EndUpdate(); }
            return;
        }
        for (var i = 0; i < source.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], source[i])) continue;
            var existing = target.IndexOf(source[i]);
            if (existing >= 0) target.Move(existing, i);
            else target.Insert(i, source[i]);
        }
        while (target.Count > source.Count) target.RemoveAt(target.Count - 1);
    }

    private void AddDesktopNavigation(string route, string title, string icon = "•") =>
        _pendingDesktopItems!.Add(DesktopNavItems.FirstOrDefault(item => item.Route == route && item.Title == title) ?? CreateNavigationItem(route, title, icon));

    private void AddDesktopGeneralNavigation(bool includeSecondary = false)
    {
        AddDesktopNavigation("/home", "Home", "⌂");
#if WINDOWS
        AddDesktopNavigation("/store", "Store", "▣");
#endif
        AddDesktopNavigation("/about", "About", "ⓘ");
        AddDesktopNavigation("/contact", "Contact", "✆");
        AddDesktopNavigation("/pharmacist", "Ask a Pharmacist", "♡");
        AddDesktopNavigation("/account", "Account", "●");
        AddDesktopNavigation("/settings", "Settings", "⚙");
        if (!includeSecondary)
            return;

        AddDesktopGeneralSecondaryNavigation();
    }

    private void AddDesktopGeneralSecondaryNavigation()
    {
        AddDesktopNavigation("/products", "Products", "◇");
        AddDesktopNavigation("/cart", "Cart", "🛒");
        AddDesktopNavigation("/help", "Help", "❓");
        AddDesktopNavigation("/privacy", "Privacy", "🔒");
        AddDesktopNavigation("/terms", "Terms", "📄");
    }

    private void AddDesktopInventoryNavigation()
    {
        AddDesktopNavigation("/sales", "Sales", "$");
        AddDesktopNavigation("/stock", "Stock", "▦");
        AddDesktopNavigation("/count", "Count", "☷");
        AddDesktopNavigation("/stock/products", "Inventory products", "◇");
        AddDesktopNavigation("/vitals", "Vitals", "♡");
        AddDesktopNavigation("/expenses", "Expenses", "◉");
        AddDesktopNavigation("/staff", "Register customer", "♙");
        AddDesktopNavigation("/inventory/analytics", "Inventory analytics", "▥");
        AddDesktopNavigation("/stock/all", "All stock", "▤");
#if WINDOWS
        AddDesktopNavigation("/sync", "Database sync", "⟳");
#endif
    }

    private void AddSideNavigation(string route, string title, string icon = "•") =>
        _pendingSideItems!.Add(SideNavigationItems.FirstOrDefault(item => item.Route == route && item.Title == title) ?? CreateNavigationItem(route, title, icon));

    private void UpdateItemsActiveState()
    {
        foreach (var item in DesktopNavItems)
            item.IsActive = NavigationUtility.IsActiveRoute(CurrentPath, item.Route);
        foreach (var item in SideNavigationItems)
            item.IsActive = NavigationUtility.IsActiveRoute(CurrentPath, item.Route);
        PageNav?.UpdateActiveStates();
    }

    private UtilityNavigationItem CreateNavigationItem(string route, string title, string icon = "")
    {
        var item = new UtilityNavigationItem
        {
            Name = title,
            Title = title,
            Route = route,
            Icon = icon,
            NavIcon = GetNavigationIcon(route),
            IsActive = NavigationUtility.IsActiveRoute(CurrentPath, route),
            Command = new Command(async () =>
            {
                IsDrawerOpen = false;
                await NavigateToAsync(route);
            })
        };
        if (route == "/account" && PageNotifications?.HasUnread == true)
            item.NotificationBadgeText = PageNotifications.UnreadBadgeText;
        return item;
    }

    private void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs args)
    {
        UpdateNavigationIconSources();
        UpdateBottomTabs();
    }

    private void UpdateNavigationIconSources()
    {
        foreach (var item in DesktopNavItems.Concat(SideNavigationItems))
            item.NavIcon = GetNavigationIcon(item.Route);
        PageNav?.UpdateThemeIcons();
        OnPropertyChanged(nameof(CartIcon));
    }

    private static ImageSource GetNavigationIcon(string route)
    {
        var icon = route switch
        {
            "/home" => "nav_home",
            "/store" => "nav_store",
            "/about" => "nav_about",
            "/contact" => "nav_contact",
            "/pharmacist" => "nav_pharmacist",
            "/blog" => "nav_blog",
            "/account" => "nav_account",
            "/cart" => "nav_cart",
            "/settings" => "nav_settings",
            "/products" => "nav_products",
            "/help" => "nav_help",
            "/privacy" => "nav_privacy",
            "/terms" => "nav_terms",
            "/stock" => "nav_stock",
            "/stock/products" => "nav_inventory_products",
            "/sales" => "nav_sales",
            "/multisales" => "nav_multisales",
            "/multisales/all" => "nav_sales_history",
            "/count" => "nav_count",
            "/vitals" => "nav_vitals",
            "/expenses" => "nav_expenses",
            "/staff" => "nav_staff",
            "/inventory/analytics" => "nav_inventory_analytics",
            "/admin" => "nav_admin",
            "/admin/analytics" => "nav_admin_analytics",
            "/stock/all" => "nav_stock_history",
            "/sheet" => "nav_data_sheet",
            "/sync" => "nav_sync",
            _ => "nav_more"
        };
        var isDark = Application.Current is { } app
            && (app.UserAppTheme == AppTheme.Dark
                || (app.UserAppTheme == AppTheme.Unspecified && app.RequestedTheme == AppTheme.Dark));
        return NavigationIconSource.Get(isDark ? $"{icon}_dark" : icon);
    }
}
