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

    protected override void OnSizeAllocated(double width, double height)
    {
        var layoutStart = UiPerformance.LayoutStart();
        base.OnSizeAllocated(width, height);
        _pendingAllocatedWidth = width;
        if (!_responsiveLayoutUpdateQueued)
        {
            _responsiveLayoutUpdateQueued = true;
            Dispatcher.Dispatch(ApplyPendingResponsiveLayout);
        }
        UiPerformance.LayoutCompleted(layoutStart);
    }

    private void ApplyPendingResponsiveLayout()
    {
        _responsiveLayoutUpdateQueued = false;
        var width = _pendingAllocatedWidth;
        if (width > 0)
        {
            var routeWidth = GetRouteViewportWidth();
            if (routeWidth <= 0)
                routeWidth = width;
            if (Math.Abs(routeWidth - _routeViewportWidth) > 0.5)
            {
                if (_routeTransitionInProgress)
                {
                    Interlocked.Increment(ref _routeTransitionVersion);
                    _routeTransitionInProgress = false;
                }
                SettlePreparedRoutePositions(routeWidth);
            }

            UpdatePageContentWidth();
            var compact = width < EEE.Components.UI.TailwindScale.BreakpointLg;
            if (IsCompactLayout != compact)
                IsCompactLayout = compact;
            var mobileSearchLayout = width < TailwindScale.BreakpointMd;
            if (IsMobileSearchLayout != mobileSearchLayout)
            {
                IsMobileSearchLayout = mobileSearchLayout;
                if (!mobileSearchLayout)
                    IsMobileSearchOpen = false;
                if (IsCartOpen)
                    UpdateCartDialogState(true);
                UpdateAuthDrawerState(isLogin: true, isOpen: IsLoginOpen);
                UpdateAuthDrawerState(isLogin: false, isOpen: IsSignupOpen);
            }
            if (IsLoginOpen)
                UpdateAuthDrawerState(isLogin: true, isOpen: true);
            if (IsSignupOpen)
                UpdateAuthDrawerState(isLogin: false, isOpen: true);
        }
        PositionNavigationOverflowMenu();
        PositionAutocompleteDropdown();
    }

    private void UpdatePageContentWidth()
    {
        if (PageContentPresenter is null || Width <= 0)
            return;

        if (PageContentPresenter.WidthRequest != -1) PageContentPresenter.WidthRequest = -1;
        if (!double.IsPositiveInfinity(PageContentPresenter.MaximumWidthRequest))
            PageContentPresenter.MaximumWidthRequest = double.PositiveInfinity;
        if (PageContentPresenter.HorizontalOptions != LayoutOptions.Fill)
            PageContentPresenter.HorizontalOptions = LayoutOptions.Fill;
    }

    private void OnPageNavPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Nav.IsOverflowOpen) && PageNav.IsOverflowOpen)
            Dispatcher.Dispatch(PositionNavigationOverflowMenu);
    }

    private void PositionNavigationOverflowMenu()
    {
        if (!PageNav.IsOverflowOpen || AppOverlayHost.Width <= 16 || AppOverlayHost.Height <= 0)
            return;

        var navPosition = GetPositionRelativeTo(PageNav, AppOverlayHost);
        if (navPosition is null)
            return;

        const double edgePadding = 8;
        var width = Math.Min(360, AppOverlayHost.Width - edgePadding * 2);
        var maxX = AppOverlayHost.Width - width - edgePadding;
        var x = Math.Clamp(navPosition.Value.X + PageNav.Width - width, edgePadding, maxX);
        var y = Math.Min(navPosition.Value.Y + PageNav.Height + 4, AppOverlayHost.Height - 1);
        var height = Math.Min(520, Math.Max(1, AppOverlayHost.Height - y - edgePadding));
        AbsoluteLayout.SetLayoutBounds(
            NavigationOverflowMenu,
            new Microsoft.Maui.Graphics.Rect(x, y, width, height));
    }

    public bool ShowAutocompleteDropdown(VisualElement anchor, View content, double maxHeight)
    {
        _autocompleteDropdownAnchor = anchor;
        AutocompleteDropdownMenu.Content = content;
        PositionAutocompleteDropdown(maxHeight);
        return AutocompleteDropdownMenu.IsOpen;
    }

    public void HideAutocompleteDropdown(VisualElement anchor)
    {
        if (!ReferenceEquals(_autocompleteDropdownAnchor, anchor))
            return;

        HideActiveAutocompleteDropdown();
    }

    public Task OpenProductImageManagerAsync(string productId, string productName) =>
        GlobalProductImageManager.OpenForProductAsync(productId, productName);

    private void HideActiveAutocompleteDropdown()
    {
        _autocompleteDropdownAnchor = null;
        AutocompleteDropdownMenu.IsOpen = false;
        AutocompleteDropdownMenu.Content = null;
    }

    private void PositionAutocompleteDropdown(double maxHeight = 192)
    {
        var anchor = _autocompleteDropdownAnchor;
        if (anchor is null || AppOverlayHost.Width <= 16 || AppOverlayHost.Height <= 0)
            return;

        var anchorPosition = GetPositionRelativeTo(anchor, AppOverlayHost);
        if (anchorPosition is null
            || anchorPosition.Value.Y + anchor.Height <= 0
            || anchorPosition.Value.Y >= AppOverlayHost.Height)
        {
            HideActiveAutocompleteDropdown();
            return;
        }

        const double edgePadding = 8;
        const double gap = 4;
        var maxWidth = Math.Min(360, AppOverlayHost.Width - edgePadding * 2);
        var width = Math.Min(Math.Max(anchor.Width, 240), maxWidth);
        var x = Math.Clamp(anchorPosition.Value.X, edgePadding, AppOverlayHost.Width - width - edgePadding);
        var belowY = anchorPosition.Value.Y + anchor.Height + gap;
        var belowSpace = AppOverlayHost.Height - belowY - edgePadding;
        var aboveSpace = anchorPosition.Value.Y - gap - edgePadding;
        var desiredHeight = Math.Min(maxHeight, 192);
        var placeBelow = belowSpace >= Math.Min(desiredHeight, 96) || belowSpace >= aboveSpace;
        var availableHeight = Math.Max(0, placeBelow ? belowSpace : aboveSpace);
        var height = Math.Min(desiredHeight, availableHeight);
        if (height <= 0)
        {
            HideActiveAutocompleteDropdown();
            return;
        }

        var y = placeBelow ? belowY : anchorPosition.Value.Y - height - gap;
        AbsoluteLayout.SetLayoutBounds(
            AutocompleteDropdownMenu,
            new Microsoft.Maui.Graphics.Rect(x, y, width, height));
        AutocompleteDropdownMenu.IsOpen = true;
    }

    private static (double X, double Y)? GetPositionRelativeTo(
        VisualElement element,
        VisualElement ancestor)
    {
        var x = 0d;
        var y = 0d;
        VisualElement? current = element;
        while (current is not null && !ReferenceEquals(current, ancestor))
        {
            x += current.X + current.TranslationX;
            y += current.Y + current.TranslationY;
            if (current.Parent is ScrollView scrollView)
                y -= scrollView.ScrollY;
            current = current.Parent as VisualElement;
        }

        return ReferenceEquals(current, ancestor) ? (x, y) : null;
    }

    public void ShowNotification(string title, string description = "")
    {
        void Show() => AppToastHost.Show(title, description);
        if (MainThread.IsMainThread)
            Show();
        else
            MainThread.BeginInvokeOnMainThread(Show);
    }

    private void OnCartStatePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(CommerceCartState.ItemCount) or nameof(CommerceCartState.TotalText))
        {
            OnPropertyChanged(nameof(CartButtonText));
            OnPropertyChanged(nameof(CartCountBadgeText));
            OnPropertyChanged(nameof(CartTotalText));
            OnPropertyChanged(nameof(HasCartItems));
            OnPropertyChanged(nameof(IsCartEmpty));
        }
    }

    private void OnPageNotificationsPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(NotificationUI.UnreadBadgeText))
            return;

        var badgeText = PageNotifications.HasUnread ? PageNotifications.UnreadBadgeText : string.Empty;
        foreach (var item in DesktopNavItems.Concat(SideNavigationItems))
        {
            if (item.Route == "/account")
                item.NotificationBadgeText = badgeText;
        }
    }

    private void OpenMobileSearch()
    {
        IsDrawerOpen = false;
        IsMobileSearchOpen = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), MobileHeaderSearch.FocusSearchInput);
    }

    private static bool CanShowHeaderSearch(string path)
    {
        var route = path.Split('?', '#')[0];
        var isSearchPage = route == "/"
            || route.Equals("/home", StringComparison.OrdinalIgnoreCase)
            || route.Equals("/store", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/store/", StringComparison.OrdinalIgnoreCase)
            || route.Equals("/products", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/products/", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/supermarket", StringComparison.OrdinalIgnoreCase);
        return isSearchPage && !IsInventoryPage(route);
    }

    private static bool IsInventoryPage(string path)
    {
        var route = path.Split('?', '#')[0];
        return route.Equals("/inventory", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/inventory/", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/stock", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/sales", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/multisales", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/count", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/expenses", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/vitals", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("/staff", StringComparison.OrdinalIgnoreCase);
    }

    private void NotifyUserStateChanged()
    {
        OnPropertyChanged(nameof(IsAdminUser));
        OnPropertyChanged(nameof(IsUserSignedIn));
        OnPropertyChanged(nameof(IsUserSignedOut));
        OnPropertyChanged(nameof(CurrentUserName));
        OnPropertyChanged(nameof(CurrentUserRole));
        OnPropertyChanged(nameof(CurrentUserId));
        OnPropertyChanged(nameof(QuickViewPriceText));
        OnPropertyChanged(nameof(IsDesktopDefaultStaffAccount));
        OnPropertyChanged(nameof(CurrentUserAvatarUrl));
        OnPropertyChanged(nameof(CurrentUserInitials));
        OnPropertyChanged(nameof(ThemeToggleText));
    }

    private void UpdateDrawerState(bool isOpen)
    {
        if (DrawerOverlay is not null)
        {
            DrawerOverlay.IsVisible = isOpen;
            DrawerOverlay.InputTransparent = !isOpen;
        }
    }

    private void UpdateCartDialogState(bool isOpen)
    {
        if (MobileCartDrawer is null || DesktopCartSheet is null)
            return;

        var isMobile = IsMobileSearchLayout;
        if (isOpen && _headerCartScrollView is not null)
        {
            if (isMobile)
            {
                if (!ReferenceEquals(MobileCartDrawer.BodyContent, _headerCartScrollView))
                {
                    DesktopCartSheet.BodyContent = null;
                    MobileCartDrawer.BodyContent = _headerCartScrollView;
                }
                if (Height > 0)
                    MobileCartDrawer.DrawerHeight = Math.Max(320, Math.Min(Height - 8, 760));
            }
            else if (!ReferenceEquals(DesktopCartSheet.BodyContent, _headerCartScrollView))
            {
                MobileCartDrawer.BodyContent = null;
                DesktopCartSheet.BodyContent = _headerCartScrollView;
            }
        }

        MobileCartDrawer.IsOpen = isOpen && isMobile;
        DesktopCartSheet.IsOpen = isOpen && !isMobile;
    }

    private void UpdateAuthDrawerState(bool isLogin, bool isOpen)
    {
        if (LoginDrawer is null || SignupDrawer is null)
            return;

        var drawer = isLogin ? LoginDrawer : SignupDrawer;
        var content = isLogin ? _loginDrawerContent : _signupDrawerContent;
        if (content is null)
            return;

        if (!ReferenceEquals(drawer.BodyContent, content))
            drawer.BodyContent = content;

        drawer.Position = IsMobileSearchLayout ? DrawerPosition.Bottom : DrawerPosition.Right;
        if (IsMobileSearchLayout && Height > 0)
            drawer.DrawerHeight = Math.Max(320, Math.Min(Height - 8, 760));
        drawer.IsOpen = isOpen;
    }

    private void UpdateChromeContext()
    {
        PageNav.CurrentPath = CurrentPath;
        if (!ReferenceEquals(PageNavbar.SearchContent, HeaderSearch))
            PageNavbar.SearchContent = HeaderSearch;
        if (PageNavbar.IsSearchVisible != ShowDesktopHeaderSearch)
            PageNavbar.IsSearchVisible = ShowDesktopHeaderSearch;
        UpdateItemsActiveState();
        OnPropertyChanged(nameof(ShowMobileSearchButton));
        OnPropertyChanged(nameof(ShowDesktopHeaderSearch));
        OnPropertyChanged(nameof(ShowDrawerQuickFind));
        OnPropertyChanged(nameof(ShowAdvert));
        OnPropertyChanged(nameof(ShowDesktopDataModeToggle));
        OnPropertyChanged(nameof(ShowOfflineSyncStatus));
        OnPropertyChanged(nameof(ShowAdvertBanner));
        OnPropertyChanged(nameof(DesktopDataModeButtonText));
        UpdateBottomTabs();
    }
}
