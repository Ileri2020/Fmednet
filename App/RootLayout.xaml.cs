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
                    if (!layout.IsStartupPreparing)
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
    private bool _startupContextPending;
    private bool _isMobileSearchLayout;
    private bool _isMobileSearchOpen;
    private bool _isThemeChanging;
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
#if ANDROID
    private readonly HashSet<View> _mainTabRoutePresenters = [];
#endif
    private readonly HashSet<View> _preparedRoutePresenters = [];
    private readonly Dictionary<View, int> _preparedRouteOrders = [];
    private View? _activePagePresenter;
    private RoutedView? _activeRouteView;
#if ANDROID
    private RoutedView? _announcedActiveRouteView;
#endif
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
        ToggleThemeCommand = new Command(async () => await ToggleThemeAsync());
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
            if (IsLoginOpen)
                UpdateAuthDrawerState(isLogin: true, isOpen: true);
            else
                IsLoginOpen = true;
        });
        SignupCommand = new Command(() =>
        {
            IsDrawerOpen = false;
            IsLoginOpen = false;
            if (IsSignupOpen)
                UpdateAuthDrawerState(isLogin: false, isOpen: true);
            else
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
        SidebarAuthTriggers.LoginCommand = LoginCommand;
        SidebarAuthTriggers.SignupCommand = SignupCommand;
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
        LoginDrawer.Dismissed += (_, _) => IsLoginOpen = false;
        SignupDrawer.Dismissed += (_, _) => IsSignupOpen = false;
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

    internal async Task StartDeferredStartupContextAsync()
    {
        if (!_startupContextPending)
            return;

        _startupContextPending = false;
        await StartRootContextInitializationAsync();
        PageAdvert.LoadAfterStartup();
    }

    private Task StartRootContextInitializationAsync()
    {
        if (_sessionChecked)
            return Task.CompletedTask;

        _sessionChecked = true;
        return InitializeRootContextAsync();
    }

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
    public string ThemeToggleText => AppState.Current.IsDark ? "☀️" : "🌙";
    public double ThemeToggleOpacity => _isThemeChanging ? 0.6 : 1;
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

    private List<UtilityNavigationItem>? _pendingDesktopItems;
    private List<UtilityNavigationItem>? _pendingSideItems;

}
