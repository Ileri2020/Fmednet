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
using Microsoft.Maui.Devices;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp;

[ContentProperty(nameof(PageContent))]
public partial class RootLayout : ContentView
{
    private const int MaxRetainedRouteViews = 4;
    private const uint FastRouteTransitionDuration = 170;
    private static readonly Regex HtmlTagPattern = new("<[^>]+>");

    public static readonly BindableProperty PageContentProperty =
        BindableProperty.Create(nameof(PageContent), typeof(View), typeof(RootLayout),
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is RootLayout layout && layout.PageContentPresenter is not null)
                    layout.ShowPageContent(newValue as View);
            });
    public static readonly BindableProperty IsFullBleedContentProperty =
        BindableProperty.Create(nameof(IsFullBleedContent), typeof(bool), typeof(RootLayout), false,
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is RootLayout layout)
                    layout.UpdatePageContentWidth();
            });
    public static readonly BindableProperty ApiBaseUrlProperty =
        BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(RootLayout), AppEnvironment.ApiBaseUrl);
    public static readonly BindableProperty CurrentPathProperty =
        BindableProperty.Create(nameof(CurrentPath), typeof(string), typeof(RootLayout), "/",
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is RootLayout layout && layout.SideNavigationItems is not null)
                {
                    layout.UpdateNavigationItems();
                    layout.UpdateChromeContext();
                    _ = layout.RefreshOfflineSyncStatusAsync();
                }
            });
    public static readonly BindableProperty IsCartOpenProperty =
        BindableProperty.Create(nameof(IsCartOpen), typeof(bool), typeof(RootLayout), false,
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is RootLayout layout && newValue is bool isOpen)
                    layout.UpdateCartDialogState(isOpen);
            });
    public static readonly BindableProperty IsDrawerOpenProperty =
        BindableProperty.Create(nameof(IsDrawerOpen), typeof(bool), typeof(RootLayout), false,
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is RootLayout layout && newValue is bool isOpen)
                    layout.UpdateDrawerState(isOpen);
            });
    public static readonly BindableProperty IsSignupOpenProperty =
        BindableProperty.Create(nameof(IsSignupOpen), typeof(bool), typeof(RootLayout), false, BindingMode.TwoWay,
            propertyChanged: (bindable, _, newValue) =>
            {
                if (bindable is RootLayout layout && newValue is bool isOpen)
                    layout.UpdateAuthDrawerState(isLogin: false, isOpen: isOpen);
            });
    public static readonly BindableProperty IsLoginOpenProperty =
        BindableProperty.Create(nameof(IsLoginOpen), typeof(bool), typeof(RootLayout), false, BindingMode.TwoWay,
            propertyChanged: (bindable, _, newValue) =>
            {
                if (bindable is RootLayout layout && newValue is bool isOpen)
                    layout.UpdateAuthDrawerState(isLogin: true, isOpen: isOpen);
            });
    public static readonly BindableProperty IsCompactLayoutProperty =
        BindableProperty.Create(nameof(IsCompactLayout), typeof(bool), typeof(RootLayout), false,
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is RootLayout layout)
                {
                    layout.OnPropertyChanged(nameof(IsDesktopLayout));
                    layout.OnPropertyChanged(nameof(CartButtonText));
                    layout.OnPropertyChanged(nameof(ShowBottomTabs));
                    layout.UpdateNavigationItems();
                    if (layout.IsLoginOpen)
                        layout.UpdateAuthDrawerState(isLogin: true, isOpen: true);
                    if (layout.IsSignupOpen)
                        layout.UpdateAuthDrawerState(isLogin: false, isOpen: true);
                }
            });
    public static readonly BindableProperty IsProductEditOpenProperty =
        BindableProperty.Create(nameof(IsProductEditOpen), typeof(bool), typeof(RootLayout), false, BindingMode.TwoWay);
    public static readonly BindableProperty IsProductQuickViewOpenProperty =
        BindableProperty.Create(nameof(IsProductQuickViewOpen), typeof(bool), typeof(RootLayout), false, BindingMode.TwoWay);
    public static readonly BindableProperty EditProductNameProperty =
        BindableProperty.Create(nameof(EditProductName), typeof(string), typeof(RootLayout), string.Empty);
    public static readonly BindableProperty EditProductDescriptionProperty =
        BindableProperty.Create(nameof(EditProductDescription), typeof(string), typeof(RootLayout), string.Empty);
    public static readonly BindableProperty EditProductPriceProperty =
        BindableProperty.Create(nameof(EditProductPrice), typeof(string), typeof(RootLayout), string.Empty);
    public static readonly BindableProperty IsSavingProductEditProperty =
        BindableProperty.Create(nameof(IsSavingProductEdit), typeof(bool), typeof(RootLayout), false);

    private bool _navigationEventsSubscribed;
    private bool _sessionChecked;
    private bool _isMobileSearchLayout;
    private bool _isMobileSearchOpen;
    private bool _responsiveLayoutUpdateQueued;
    private bool _notificationErrorShown;
    private bool _apiNotificationsSubscribed;
    private bool _sidebarConcernsLoaded;
    private bool _showAllSidebarConcerns;
    private string? _navigationSignature;
    private double _pendingAllocatedWidth;
    private ProductCard? _editingProductCard;
    private DiscoveryProduct? _quickViewProduct;
    private CartClient? _headerCartClient;
    private ScrollView? _headerCartScrollView;
    private ScrollView? _loginDrawerContent;
    private ScrollView? _signupDrawerContent;
    private string _editingProductApiBaseUrl = string.Empty;
    private readonly Dictionary<string, (Border Border, Image Icon, bool? IsActive)> _bottomTabItems = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<View> _routeViewLru = [];
    private readonly Dictionary<RoutedView, ContentView> _routePresenters = [];
    private readonly HashSet<View> _routePresenterViews = [];
    private readonly HashSet<View> _preparedRoutePresenters = [];
    private readonly Dictionary<View, int> _preparedRouteOrders = [];
    private View? _activePagePresenter;
    private RoutedView? _activeRouteView;
    private VisualElement? _autocompleteDropdownAnchor;
    private int? _activePageOrder;
    private double _routeViewportWidth;
    private long _routeTransitionVersion;
    private bool _routeTransitionInProgress;
    private bool _isStartupPreparing = true;

    public RootLayout()
    {
        DesktopNavItems = new BatchObservableCollection<UtilityNavigationItem>();
        SideNavigationItems = new BatchObservableCollection<UtilityNavigationItem>();
        SidebarConcerns = new ObservableCollection<CommerceConcern>();
        DisplayedSidebarConcerns = new ObservableCollection<CommerceConcern>();
#if WINDOWS
        if (CommerceSessionState.CurrentUser is null
            && !CommerceSessionState.HasCheckedSession
            && DesktopSessionDefaults.Enabled)
            CommerceSessionState.CurrentUser = DesktopSessionDefaults.CreateStaffUser();
#endif
        OpenCartCommand = new Command(() => IsCartOpen = true);
        CloseCartCommand = new Command(() => IsCartOpen = false);
        OpenDrawerCommand = new Command(() => IsDrawerOpen = true);
        CloseDrawerCommand = new Command(() => IsDrawerOpen = false);
        OpenPrescriptionCommand = new Command(SnapPrescription.RequestOpen);
        ShowMoreSidebarConcernsCommand = new Command(() =>
        {
            _showAllSidebarConcerns = !_showAllSidebarConcerns;
            UpdateDisplayedSidebarConcerns();
        });
        OpenSidebarConcernCommand = new Command<CommerceConcern>(async concern =>
        {
            if (concern is null)
                return;

            IsDrawerOpen = false;
            await NavigateToAsync($"/store?concern={Uri.EscapeDataString(concern.Name)}");
        });
        OpenQuickViewProductCommand = new Command(async () => await OpenQuickViewProductAsync());
        AddQuickViewProductCommand = new Command(async () => await AddQuickViewProductAsync());
        OpenMobileSearchCommand = new Command(OpenMobileSearch);
        CloseMobileSearchCommand = new Command(() => IsMobileSearchOpen = false);
        RemoveCartItemCommand = new Command<CommerceCartItem>(item =>
        {
            if (item is not null)
                CommerceCartState.Shared?.Remove(item);
        });
        CheckoutCommand = new Command(async () =>
        {
            IsCartOpen = false;
            await NavigateToAsync("/cart");
        });
        HomeCommand = new Command(async () =>
        {
            IsDrawerOpen = false;
            await NavigateToAsync("/home");
        });
        ToggleThemeCommand = new Command(() =>
        {
            if (Application.Current is null) return;
            var isDark = Application.Current.UserAppTheme == AppTheme.Dark
                || (Application.Current.UserAppTheme == AppTheme.Unspecified && Application.Current.RequestedTheme == AppTheme.Dark);
            AppSettings.SetThemePreference(isDark ? "Light" : "Dark");
            UpdateNavigationIconSources();
            OnPropertyChanged(nameof(ThemeToggleText));
        });
        ToggleDesktopDataModeCommand = new Command(async () =>
        {
            var nextMode = DesktopDataModeState.Mode == DesktopDataMode.Online
                ? DesktopDataMode.Offline
                : DesktopDataMode.Online;
            DesktopDataModeState.SetMode(nextMode);
            if (EEE.AppShell.Current is { } shell)
                await shell.RefreshCurrentRouteAsync();
        });
        LoginCommand = new Command(() =>
        {
            IsDrawerOpen = false;
            IsSignupOpen = false;
            IsLoginOpen = true;
        });
        SignupCommand = new Command(() =>
        {
            IsDrawerOpen = false;
            IsLoginOpen = false;
            IsSignupOpen = true;
        });
        AccountCommand = new Command(async () =>
        {
            IsDrawerOpen = false;
            await NavigateToAsync("/account");
        });
        ChatCommand = new Command(async () =>
        {
            IsDrawerOpen = false;
            await NavigateToAsync("/contact");
        });
        SaveProductEditCommand = new Command(async () => await SaveProductEditAsync(), CanSaveProductEdit);
        SignOutCommand = new Command(async () =>
        {
            try
            {
                await UtilityApi.SignOutAsync(ApiBaseUrl);
            }
            catch
            {
            }
            CommerceSessionState.CurrentUser = null;
#if INVENTORY_LOCAL_DB
            await UtilityApi.ClearDesktopLoginAsync();
#endif
            UpdateNavigationItems();
            NotifyUserStateChanged();
        });

        InitializeComponent();
        BuildBottomTabs();
        UpdatePageContentWidth();
        UpdateDrawerState(false);
        var loginForm = new Login();
        loginForm.SetBinding(Login.ApiBaseUrlProperty, new Binding(nameof(ApiBaseUrl), source: this));
        loginForm.LoginSucceeded += (_, user) =>
        {
            CommerceSessionState.CurrentUser = user;
            IsLoginOpen = false;
        };
        loginForm.SignUpRequested += (_, _) =>
        {
            IsLoginOpen = false;
            IsSignupOpen = true;
        };
        _loginDrawerContent = new ScrollView
        {
            Content = loginForm,
            MaximumHeightRequest = 640,
            VerticalScrollBarVisibility = ScrollBarVisibility.Always
        };
        var signupForm = new Signup();
        signupForm.SetBinding(Signup.ApiBaseUrlProperty, new Binding(nameof(ApiBaseUrl), source: this));
        signupForm.LoginRequested += (_, _) =>
        {
            IsSignupOpen = false;
            IsLoginOpen = true;
        };
        signupForm.SignupSucceeded += (_, _) =>
        {
            IsSignupOpen = false;
            ShowNotification("Account created", "Your account is ready. Sign in to continue.");
            IsLoginOpen = true;
        };
        _signupDrawerContent = new ScrollView
        {
            Content = signupForm,
            MaximumHeightRequest = 680,
            VerticalScrollBarVisibility = ScrollBarVisibility.Always
        };
        MobileLoginDrawer.Dismissed += (_, _) => IsLoginOpen = false;
        DesktopLoginDialog.Dismissed += (_, _) => IsLoginOpen = false;
        MobileSignupDrawer.Dismissed += (_, _) => IsSignupOpen = false;
        DesktopSignupDialog.Dismissed += (_, _) => IsSignupOpen = false;
        UpdateAuthDrawerState(isLogin: true, isOpen: false);
        UpdateAuthDrawerState(isLogin: false, isOpen: false);
        _headerCartClient = new CartClient
        {
            Items = CommerceCartState.Shared.Items
        };
        _headerCartClient.SetBinding(CartClient.ApiBaseUrlProperty, new Binding(nameof(ApiBaseUrl), source: this));
        _headerCartClient.SetBinding(CartClient.UserIdProperty, new Binding(nameof(CurrentUserId), source: this));
        _headerCartClient.SetBinding(CartClient.UserRoleProperty, new Binding(nameof(CurrentUserRole), source: this));
        _headerCartClient.SetBinding(CartClient.IsDesktopDefaultStaffAccountProperty, new Binding(nameof(IsDesktopDefaultStaffAccount), source: this));
        _headerCartClient.RequestFailed += (_, exception) =>
            ShowNotification("Cart request failed", exception.Message);
        _headerCartClient.PaymentConfirmed += (_, _) => IsCartOpen = false;
        _headerCartClient.AccountRequested += async (_, _) =>
        {
            IsCartOpen = false;
            await NavigateToAsync("/account");
        };
        _headerCartScrollView = new ScrollView
        {
            Content = _headerCartClient,
            VerticalScrollBarVisibility = ScrollBarVisibility.Always
        };
        MobileCartDrawer.Dismissed += (_, _) => IsCartOpen = false;
        DesktopCartSheet.Dismissed += (_, _) => IsCartOpen = false;
        UpdateCartDialogState(false);
        PageAdvert.OperationFailed += (_, exception) => RequestFailed?.Invoke(this, exception);
        PageNav.Items = DesktopNavItems;
        PageNav.CurrentPath = CurrentPath;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        if (CommerceCartState.Shared is { } cartState)
            cartState.PropertyChanged += OnCartStatePropertyChanged;
        PageNav.NavigationFailed += (_, exception) => NavigationFailed?.Invoke(this, exception);
        HeaderSearch.ProductSelected += async (_, product) => await NavigateToAsync($"/products/{Uri.EscapeDataString(product.Id)}");
        HeaderSearch.SearchFailed += (_, _) =>
            ShowNotification("Search unavailable", "Search results couldn't be loaded. Please try again.");
        MobileHeaderSearch.ProductSelected += async (_, product) =>
        {
            IsMobileSearchOpen = false;
            await NavigateToAsync($"/products/{Uri.EscapeDataString(product.Id)}");
        };
        MobileHeaderSearch.SearchFailed += (_, _) =>
            ShowNotification("Search unavailable", "Search results couldn't be loaded. Please try again.");
        PageNotifications.NavigationRequested += async (_, path) => await NavigateToAsync(path);
        PageNotifications.PropertyChanged += OnPageNotificationsPropertyChanged;
        PageNotifications.RequestFailed += (_, exception) =>
        {
            if (_notificationErrorShown)
                return;
            _notificationErrorShown = true;
            ShowNotification("Notifications unavailable", "Your messages couldn't be loaded right now.");
        };
    }

    internal void PrepareRouteView(int order, RoutedView pageContent)
    {
        if (!ReferenceEquals(pageContent, _activeRouteView))
            pageContent.SetRouteActive(false);
        var presenter = GetRoutePresenter(pageContent);
        _preparedRoutePresenters.Add(presenter);
        _preparedRouteOrders[presenter] = order;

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
        var transitionVersion = Interlocked.Increment(ref _routeTransitionVersion);

        foreach (var child in RouteContent.Children.OfType<View>())
            child.CancelAnimations();

        if (routeChanged)
        {
            _activeRouteView?.SetRouteActive(false);
            _activePagePresenter = presenter;
            _activeRouteView = pageContent as RoutedView;
            _activePageOrder = targetOrder;
            _activeRouteView?.SetRouteActive(true);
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
                child.TranslationX = shouldAnimate && targetIsPrepared
                    ? GetRouteEntryOffset(targetOrder, previousOrder, viewportWidth)
                    : 0;
            }
            else if (shouldAnimate && ReferenceEquals(child, previousPresenter))
            {
                child.IsVisible = true;
                child.Opacity = 1;
                child.InputTransparent = true;
                child.ZIndex = 1;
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
            _ = CompleteRouteTransitionAsync(previousPresenter, presenter, targetIsPrepared, transitionVersion);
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
        bool targetIsPrepared,
        long transitionVersion)
    {
        var animations = new List<Task<bool>>();
        if (targetIsPrepared)
            animations.Add(presenter.TranslateToAsync(0, 0, FastRouteTransitionDuration, Easing.CubicOut));
        if (previousPresenter is not null)
            animations.Add(previousPresenter.FadeToAsync(0, FastRouteTransitionDuration, Easing.CubicOut));

        await Task.WhenAll(animations);
        if (transitionVersion != Interlocked.Read(ref _routeTransitionVersion))
            return;

        _routeTransitionInProgress = false;
        SettlePreparedRoutePositions(GetRouteViewportWidth());
    }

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

    private double GetRouteEntryOffset(int? targetOrder, int? previousOrder, double viewportWidth)
    {
        if (viewportWidth <= 0)
            return 0;

        var direction = targetOrder.GetValueOrDefault() > previousOrder.GetValueOrDefault(-1) ? 1 : -1;
        return direction * viewportWidth;
    }

    private void PreparePresenterForHiddenRender(View presenter)
    {
        presenter.IsVisible = false;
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

    public View? PageContent { get => (View?)GetValue(PageContentProperty); set => SetValue(PageContentProperty, value); }
    public bool IsFullBleedContent { get => (bool)GetValue(IsFullBleedContentProperty); set => SetValue(IsFullBleedContentProperty, value); }
    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public string CurrentPath { get => (string)GetValue(CurrentPathProperty); set => SetValue(CurrentPathProperty, value); }
    public bool IsMobileSearchLayout
    {
        get => _isMobileSearchLayout;
        private set
        {
            if (_isMobileSearchLayout == value)
                return;
            _isMobileSearchLayout = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowMobileSearchButton));
            OnPropertyChanged(nameof(ShowDesktopHeaderSearch));
            OnPropertyChanged(nameof(ShowDesktopDataModeToggle));
            OnPropertyChanged(nameof(ShowOfflineSyncStatus));
        }
    }
    public bool IsMobileSearchOpen
    {
        get => _isMobileSearchOpen;
        private set
        {
            if (_isMobileSearchOpen == value)
                return;
            _isMobileSearchOpen = value;
            OnPropertyChanged();
        }
    }
    public bool ShowMobileSearchButton => IsMobileSearchLayout && CanShowHeaderSearch(CurrentPath);
    public bool ShowBottomTabs => IsCompactLayout;
    public bool ShowDesktopHeaderSearch => !IsMobileSearchLayout && CanShowHeaderSearch(CurrentPath);
    public bool ShowDrawerQuickFind => !IsInventoryPage(CurrentPath);
    public bool IsCartOpen { get => (bool)GetValue(IsCartOpenProperty); set => SetValue(IsCartOpenProperty, value); }
    public bool IsStartupPreparing
    {
        get => _isStartupPreparing;
        set
        {
            if (_isStartupPreparing == value)
                return;
            _isStartupPreparing = value;
            OnPropertyChanged();
        }
    }
    public bool IsDrawerOpen { get => (bool)GetValue(IsDrawerOpenProperty); set => SetValue(IsDrawerOpenProperty, value); }
    public bool IsSignupOpen { get => (bool)GetValue(IsSignupOpenProperty); set => SetValue(IsSignupOpenProperty, value); }
    public bool IsLoginOpen { get => (bool)GetValue(IsLoginOpenProperty); set => SetValue(IsLoginOpenProperty, value); }
    public bool IsCompactLayout { get => (bool)GetValue(IsCompactLayoutProperty); set => SetValue(IsCompactLayoutProperty, value); }
    public bool IsProductEditOpen { get => (bool)GetValue(IsProductEditOpenProperty); set => SetValue(IsProductEditOpenProperty, value); }
    public string EditProductName { get => (string)GetValue(EditProductNameProperty); set => SetValue(EditProductNameProperty, value); }
    public string EditProductDescription { get => (string)GetValue(EditProductDescriptionProperty); set => SetValue(EditProductDescriptionProperty, value); }
    public string EditProductPrice { get => (string)GetValue(EditProductPriceProperty); set => SetValue(EditProductPriceProperty, value); }
    public bool IsSavingProductEdit { get => (bool)GetValue(IsSavingProductEditProperty); private set => SetValue(IsSavingProductEditProperty, value); }
    public bool IsDesktopLayout => !IsCompactLayout;
    public bool IsAdminUser => string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase);
    public bool IsUserSignedIn => CommerceSessionState.CurrentUser is not null;
    public bool IsUserSignedOut => CommerceSessionState.CurrentUser is null;
    public string CurrentUserName => CommerceSessionState.CurrentUser?.Name ?? "Guest";
    public string CurrentUserRole => CommerceSessionState.CurrentUser?.Role ?? "visitor";
    public string CurrentUserId => CommerceSessionState.CurrentUser?.Id ?? string.Empty;
    public bool IsDesktopDefaultStaffAccount => OperatingSystem.IsWindows()
        && CommerceSessionState.CurrentUser?.Id == DesktopSessionDefaults.CreateStaffUser().Id;
    public bool IsHomePage => CurrentPath.Equals("/home", StringComparison.OrdinalIgnoreCase)
        || CurrentPath.Equals("/", StringComparison.OrdinalIgnoreCase);
    public string CurrentUserAvatarUrl => !string.IsNullOrEmpty(CommerceSessionState.CurrentUser?.AvatarUrl) ? CommerceSessionState.CurrentUser.AvatarUrl : AppEnvironment.DefaultAvatarUrl;
    public string CurrentUserInitials => !string.IsNullOrWhiteSpace(CommerceSessionState.CurrentUser?.Name) ? CommerceSessionState.CurrentUser.Name[0].ToString().ToUpperInvariant() : "HC";
    public string ThemeToggleText => (Application.Current?.UserAppTheme == AppTheme.Dark || (Application.Current?.UserAppTheme == AppTheme.Unspecified && Application.Current?.RequestedTheme == AppTheme.Dark)) ? "☀️" : "🌙";
    public bool ShowAdvert =>
        !CurrentPath.StartsWith("/stock", StringComparison.OrdinalIgnoreCase)
        && !CurrentPath.StartsWith("/sales", StringComparison.OrdinalIgnoreCase)
        && !CurrentPath.StartsWith("/multisales", StringComparison.OrdinalIgnoreCase)
        && !CurrentPath.StartsWith("/count", StringComparison.OrdinalIgnoreCase)
        && !CurrentPath.StartsWith("/expenses", StringComparison.OrdinalIgnoreCase);
#if ANDROID_INVENTORY_APP
    public bool ShowDesktopDataModeToggle => IsDesktopDataModePage(CurrentPath);
    public bool ShowOfflineSyncStatus =>
        DesktopDataModeState.Mode == DesktopDataMode.Offline
        && IsDesktopDataModePage(CurrentPath);
#else
    public bool ShowDesktopDataModeToggle =>
        OperatingSystem.IsWindows() && !IsMobileSearchLayout && IsDesktopDataModePage(CurrentPath);
    public bool ShowOfflineSyncStatus =>
        OperatingSystem.IsWindows()
        && !IsMobileSearchLayout
        && DesktopDataModeState.Mode == DesktopDataMode.Offline
        && IsDesktopDataModePage(CurrentPath);
#endif
    public bool ShowAdvertBanner => ShowAdvert || ShowOfflineSyncStatus;
    public string DesktopDataModeButtonText =>
        DesktopDataModeState.Mode == DesktopDataMode.Offline ? "Offline" : "Online";
    public string OfflineSyncStatusText { get; private set; } = "Offline · Checking local sync status…";

    public ObservableCollection<CommerceCartItem> CartItems => CommerceCartState.Shared.Items;
    public ImageSource CartIcon => GetNavigationIcon("/cart");
    public string CartButtonText => IsCompactLayout
        ? $"🛒 {CommerceCartState.Shared?.ItemCount ?? 0}"
        : $"Cart ({CommerceCartState.Shared?.ItemCount ?? 0})";
    public string CartCountBadgeText
    {
        get
        {
            var count = CommerceCartState.Shared?.ItemCount ?? 0;
            return count > 9 ? "9+" : count.ToString(CultureInfo.InvariantCulture);
        }
    }
    public string CartTotalText => CommerceCartState.Shared?.TotalText ?? "₦0";
    public bool HasCartItems => CommerceCartState.Shared.Items is { Count: > 0 };
    public bool IsCartEmpty => !HasCartItems;

    public ICommand OpenCartCommand { get; }
    public ICommand CloseCartCommand { get; }
    public ICommand OpenDrawerCommand { get; }
    public ICommand CloseDrawerCommand { get; }
    public ICommand OpenMobileSearchCommand { get; }
    public ICommand CloseMobileSearchCommand { get; }
    public ICommand RemoveCartItemCommand { get; }
    public ICommand CheckoutCommand { get; }
    public ICommand HomeCommand { get; }
    public ICommand ToggleThemeCommand { get; }
    public ICommand ToggleDesktopDataModeCommand { get; }
    public ICommand LoginCommand { get; }
    public ICommand SignupCommand { get; }
    public ICommand SignOutCommand { get; }
    public ICommand AccountCommand { get; }
    public ICommand ChatCommand { get; }
    public ICommand OpenPrescriptionCommand { get; }
    public ICommand ShowMoreSidebarConcernsCommand { get; }
    public ICommand OpenSidebarConcernCommand { get; }
    public ICommand OpenQuickViewProductCommand { get; }
    public ICommand AddQuickViewProductCommand { get; }
    public ICommand SaveProductEditCommand { get; }
    public ObservableCollection<UtilityNavigationItem> DesktopNavItems { get; }
    public ObservableCollection<UtilityNavigationItem> SideNavigationItems { get; }
    public ObservableCollection<CommerceConcern> SidebarConcerns { get; }
    public ObservableCollection<CommerceConcern> DisplayedSidebarConcerns { get; }
    public bool HasSidebarConcerns => SidebarConcerns.Count > 0;
    public bool HasMoreSidebarConcerns => SidebarConcerns.Count > 10;
    public string SidebarConcernsToggleText => _showAllSidebarConcerns
        ? "Show Less"
        : $"Show More ({Math.Max(0, SidebarConcerns.Count - 10)} more)";
    public string SidebarConcernsError { get; private set; } = string.Empty;
    public bool HasSidebarConcernsError => !string.IsNullOrEmpty(SidebarConcernsError);

    public event Action<object?, string>? NavigationRequested;
    public event Action<object?, Exception>? NavigationFailed;
    public event Action<object?, Exception>? RequestFailed;

    private void OnLoaded(object? sender, EventArgs args)
    {
        if (!_apiNotificationsSubscribed)
        {
            UtilityApi.UserNotificationRequested += OnApiNotificationRequested;
            _apiNotificationsSubscribed = true;
        }

        ProductCard.EditRequested -= OnProductEditRequested;
        ProductCard.EditRequested += OnProductEditRequested;
        ProductCard.QuickViewRequested -= OnProductQuickViewRequested;
        ProductCard.QuickViewRequested += OnProductQuickViewRequested;
        ProductCard.ProductOpenRequested -= OnProductOpenRequested;
        ProductCard.ProductOpenRequested += OnProductOpenRequested;
        if (Application.Current is { } app)
        {
            app.RequestedThemeChanged -= OnRequestedThemeChanged;
            app.RequestedThemeChanged += OnRequestedThemeChanged;
        }
        SnapPrescription.OpenRequested -= OnPrescriptionOpenRequested;
        SnapPrescription.OpenRequested += OnPrescriptionOpenRequested;
        PageNav.PropertyChanged -= OnPageNavPropertyChanged;
        PageNav.PropertyChanged += OnPageNavPropertyChanged;
        DesktopDataModeState.ModeChanged -= OnDesktopDataModeChanged;
        DesktopDataModeState.ModeChanged += OnDesktopDataModeChanged;
        UpdateChromeContext();
        if (!_navigationEventsSubscribed)
        {
            CommerceSessionState.CurrentUserChanged += OnCurrentUserChanged;
            _navigationEventsSubscribed = true;
        }

        UpdateNavigationItems();
        if (!_sessionChecked)
        {
            _sessionChecked = true;
            _ = InitializeRootContextAsync();
        }
        else
        {
#if WINDOWS
            if (DesktopSessionDefaults.Enabled
                && CommerceSessionState.CurrentUser?.Id == DesktopSessionDefaults.CreateStaffUser().Id)
                _ = DesktopSyncDatabase.SetUserAsync(CommerceSessionState.CurrentUser.Id);
#endif
            _ = LoadSidebarConcernsAsync();
            _ = RefreshOfflineSyncStatusAsync();
        }
    }

    private async Task InitializeRootContextAsync()
    {
        try
        {
            await CommerceSessionState.GetOrLoadCurrentUserAsync(ApiBaseUrl);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"Root session request failed: {exception}");
#if !WINDOWS
            CommerceSessionState.CurrentUser = null;
#endif
        }

        UpdateNavigationItems();
        NotifyUserStateChanged();
        _ = LoadSidebarConcernsAsync();
        _ = RefreshOfflineSyncStatusAsync();
    }

    private async Task LoadSidebarConcernsAsync()
    {
        if (_sidebarConcernsLoaded || string.IsNullOrWhiteSpace(ApiBaseUrl))
            return;

        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/dbhandler?model=healthConcern&limit=100");
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null);
            var concerns = await UtilityApi.ReadJsonAsync<List<CommerceConcern>>(response.Content);
            foreach (var concern in concerns
                         .Where(item => !string.IsNullOrWhiteSpace(item.Name))
                         .DistinctBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
                SidebarConcerns.Add(concern);

            _sidebarConcernsLoaded = true;
            SidebarConcernsError = string.Empty;
            UpdateDisplayedSidebarConcerns();
        }
        catch (Exception exception) when (exception is HttpRequestException
            or InvalidOperationException
            or JsonException
            or TaskCanceledException)
        {
            SidebarConcernsError = "Health concerns couldn't be loaded.";
            System.Diagnostics.Debug.WriteLine($"Sidebar health concerns request failed: {exception}");
            OnPropertyChanged(nameof(SidebarConcernsError));
            OnPropertyChanged(nameof(HasSidebarConcernsError));
        }
    }

    private void UpdateDisplayedSidebarConcerns()
    {
        DisplayedSidebarConcerns.Clear();
        foreach (var concern in _showAllSidebarConcerns
                     ? SidebarConcerns
                     : SidebarConcerns.Take(10))
            DisplayedSidebarConcerns.Add(concern);

        OnPropertyChanged(nameof(HasSidebarConcerns));
        OnPropertyChanged(nameof(HasMoreSidebarConcerns));
        OnPropertyChanged(nameof(SidebarConcernsToggleText));
    }

    private void OnUnloaded(object? sender, EventArgs args)
    {
        if (_apiNotificationsSubscribed)
        {
            UtilityApi.UserNotificationRequested -= OnApiNotificationRequested;
            _apiNotificationsSubscribed = false;
        }

        ProductCard.EditRequested -= OnProductEditRequested;
        ProductCard.QuickViewRequested -= OnProductQuickViewRequested;
        ProductCard.ProductOpenRequested -= OnProductOpenRequested;
        SnapPrescription.OpenRequested -= OnPrescriptionOpenRequested;
        PageNav.PropertyChanged -= OnPageNavPropertyChanged;
        DesktopDataModeState.ModeChanged -= OnDesktopDataModeChanged;
        if (Application.Current is { } app)
            app.RequestedThemeChanged -= OnRequestedThemeChanged;
        if (!_navigationEventsSubscribed)
            return;
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
        _navigationEventsSubscribed = false;
    }

    private void OnApiNotificationRequested(string title, string description) =>
        ShowNotification(title, description);

    private void OnPrescriptionOpenRequested(object? sender, EventArgs args) =>
        MainThread.BeginInvokeOnMainThread(() => GlobalSnapPrescription.IsOpen = true);

    private void OnProductQuickViewRequested(object? sender, DiscoveryProduct product) =>
        ShowProductQuickView(product);

    internal void ShowProductQuickView(DiscoveryProduct product) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            QuickViewProduct = product;
            QuickViewPriceFeedback.Reset();
            IsProductQuickViewOpen = true;
        });

    private async void OnProductOpenRequested(object? sender, DiscoveryProduct product)
    {
        if (string.IsNullOrWhiteSpace(product.Id))
            return;
        IsProductQuickViewOpen = false;
        await NavigateToAsync($"/products/{Uri.EscapeDataString(product.Id)}");
    }

    public bool IsProductQuickViewOpen
    {
        get => (bool)GetValue(IsProductQuickViewOpenProperty);
        set => SetValue(IsProductQuickViewOpenProperty, value);
    }
    public DiscoveryProduct? QuickViewProduct
    {
        get => _quickViewProduct;
        private set
        {
            if (ReferenceEquals(_quickViewProduct, value))
                return;
            _quickViewProduct = value;
            OnPropertyChanged(nameof(QuickViewProduct));
            OnPropertyChanged(nameof(QuickViewProductName));
            OnPropertyChanged(nameof(QuickViewProductDescription));
            OnPropertyChanged(nameof(QuickViewProductId));
            OnPropertyChanged(nameof(QuickViewPriceText));
            OnPropertyChanged(nameof(QuickViewProductImageSource));
            OnPropertyChanged(nameof(HasQuickViewProductImage));
            OnPropertyChanged(nameof(QuickViewActionText));
            OnPropertyChanged(nameof(CanOrderQuickViewProduct));
        }
    }
    public string QuickViewProductName => QuickViewProduct?.Name ?? "Product details";
    public string QuickViewProductDescription
    {
        get
        {
            var description = QuickViewProduct?.Description;
            if (string.IsNullOrWhiteSpace(description))
                return "No description available for this product.";

            var plainText = WebUtility.HtmlDecode(HtmlTagPattern.Replace(description, " "));
            return string.IsNullOrWhiteSpace(plainText)
                ? "No description available for this product."
                : plainText.Trim();
        }
    }
    public string QuickViewProductId => QuickViewProduct?.Id ?? string.Empty;
    public string QuickViewPriceText => QuickViewProduct?.PriceText(CurrentUserRole) ?? string.Empty;
    public string QuickViewActionText => IsControlledProduct(QuickViewProduct) ? "Speak to Rep" : "Add to Cart";
    public bool CanOrderQuickViewProduct => QuickViewProduct is not null
        && (IsControlledProduct(QuickViewProduct)
            || (double.IsFinite(QuickViewProduct.Price) && QuickViewProduct.Price > 0));
    public bool HasQuickViewProductImage => !string.IsNullOrWhiteSpace(QuickViewProduct?.ImageUrl);
    public ImageSource? QuickViewProductImageSource
    {
        get
        {
            var imageUrl = QuickViewProduct?.ImageUrl;
            if (string.IsNullOrWhiteSpace(imageUrl))
                return null;
            if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
                return CachedImage.CreateUriSource(uri);
            if (Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out var baseUri)
                && (baseUri.Scheme == Uri.UriSchemeHttps || baseUri.Scheme == Uri.UriSchemeHttp))
                return CachedImage.CreateUriSource(new Uri(baseUri, imageUrl));
            return ImageSource.FromFile(imageUrl);
        }
    }

    private async Task OpenQuickViewProductAsync()
    {
        var productId = QuickViewProduct?.Id;
        if (string.IsNullOrWhiteSpace(productId))
            return;
        IsProductQuickViewOpen = false;
        await NavigateToAsync($"/products/{Uri.EscapeDataString(productId)}");
    }

    private async Task AddQuickViewProductAsync()
    {
        var product = QuickViewProduct;
        if (product is null || !CanOrderQuickViewProduct)
            return;
        if (IsControlledProduct(product))
        {
            var message = Uri.EscapeDataString(
                $"Hello, I'd like to consult on the controlled medicine: {product.Name}. Please guide me on how to proceed.");
            try
            {
                await Launcher.Default.OpenAsync($"{AppEnvironment.WhatsAppUrl}?text={message}");
            }
            catch (Exception exception) when (exception is FeatureNotSupportedException or UriFormatException or InvalidOperationException)
            {
                ShowNotification("Contact unavailable", exception.Message);
            }
            return;
        }
        CommerceCartState.Shared?.Add(product);
        IsProductQuickViewOpen = false;
        ShowNotification("Added to cart", product.Name);
    }

    private static bool IsControlledProduct(DiscoveryProduct? product) =>
        string.Equals(product?.RegulatoryClassification, "Controlled Medicine", StringComparison.OrdinalIgnoreCase)
        || string.Equals(product?.RegulatoryClassification, "controlled", StringComparison.OrdinalIgnoreCase);

    private void OnProductEditRequested(ProductCard card)
    {
        if (!IsAdminUser || card.Product is null)
            return;

        _editingProductCard = card;
        _editingProductApiBaseUrl = card.ApiBaseUrl;
        EditProductName = card.Product.Name;
        EditProductDescription = card.Product.Description ?? string.Empty;
        EditProductPrice = card.Product.Price.ToString(CultureInfo.InvariantCulture);
        IsProductEditOpen = true;
    }

    private bool CanSaveProductEdit() =>
        IsAdminUser && _editingProductCard?.Product is not null && !IsSavingProductEdit;

    private async Task SaveProductEditAsync()
    {
        var product = _editingProductCard?.Product;
        if (!IsAdminUser || product is null || IsSavingProductEdit)
            return;
        if (string.IsNullOrWhiteSpace(_editingProductApiBaseUrl))
        {
            ShowNotification("Product update failed", "The API address is not configured.");
            return;
        }
        if (string.IsNullOrWhiteSpace(EditProductName))
        {
            ShowNotification("Product update failed", "Product name is required.");
            return;
        }
        if (!double.TryParse(EditProductPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
        {
            ShowNotification("Product update failed", "Enter a valid product price.");
            return;
        }

        IsSavingProductEdit = true;
        (SaveProductEditCommand as Command)?.ChangeCanExecute();
        try
        {
            using var response = await UtilityApi.SendAsync(
                HttpMethod.Put,
                UtilityApi.CreateUri(_editingProductApiBaseUrl, $"api/dbhandler?model=product&id={Uri.EscapeDataString(product.Id)}"),
                new
                {
                    name = EditProductName.Trim(),
                    description = EditProductDescription,
                    price
                });
            product.Name = EditProductName.Trim();
            product.Description = EditProductDescription;
            product.Price = price;
            _editingProductCard?.RefreshProductDisplay();
            IsProductEditOpen = false;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            ShowNotification("Product update failed", exception.Message);
        }
        finally
        {
            IsSavingProductEdit = false;
            (SaveProductEditCommand as Command)?.ChangeCanExecute();
        }
    }

    private void OnCurrentUserChanged() =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            UpdateNavigationItems();
            NotifyUserStateChanged();
        });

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
        if (MobileLoginDrawer is null || DesktopLoginDialog is null
            || MobileSignupDrawer is null || DesktopSignupDialog is null)
            return;

        var isMobile = DeviceInfo.Current.Idiom == DeviceIdiom.Phone;
        var content = isLogin ? _loginDrawerContent : _signupDrawerContent;
        if (content is null)
            return;

        if (isMobile)
        {
            var mobileDrawer = isLogin ? MobileLoginDrawer : MobileSignupDrawer;
            var desktopDialog = isLogin ? DesktopLoginDialog : DesktopSignupDialog;
            if (!ReferenceEquals(mobileDrawer.BodyContent, content))
            {
                desktopDialog.BodyContent = null;
                mobileDrawer.BodyContent = content;
            }
            if (Height > 0)
                mobileDrawer.DrawerHeight = Math.Max(320, Math.Min(Height - 8, 760));
        }
        else
        {
            var mobileDrawer = isLogin ? MobileLoginDrawer : MobileSignupDrawer;
            var desktopDialog = isLogin ? DesktopLoginDialog : DesktopSignupDialog;
            if (!ReferenceEquals(desktopDialog.BodyContent, content))
            {
                mobileDrawer.BodyContent = null;
                desktopDialog.BodyContent = content;
            }
        }

        if (isLogin)
        {
            MobileLoginDrawer.IsOpen = isOpen && isMobile;
            DesktopLoginDialog.IsOpen = isOpen && !isMobile;
        }
        else
        {
            MobileSignupDrawer.IsOpen = isOpen && isMobile;
            DesktopSignupDialog.IsOpen = isOpen && !isMobile;
        }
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
                    WidthRequest = 24,
                    HeightRequest = 24,
                    HorizontalOptions = LayoutOptions.Center,
                    VerticalOptions = LayoutOptions.Center
                };
                var border = new Border
                {
                    Padding = new Thickness(12, 8),
                    HeightRequest = 48,
                    StrokeThickness = 0,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(12) },
                    Content = icon
                };
                SemanticProperties.SetDescription(border, tab.Title);
                border.GestureRecognizers.Add(new TapGestureRecognizer
                {
                    Command = new Command(async () =>
                    {
                        if (AppShell.Current is { } shell)
                            await shell.NavigateTabAsync(tab.Route);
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

    private List<UtilityNavigationItem>? _pendingDesktopItems;
    private List<UtilityNavigationItem>? _pendingSideItems;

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
