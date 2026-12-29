using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Input;
using EEE.ClientApp;
using EEE.Components.UI;
using Microsoft.Maui.ApplicationModel;

namespace EEE.Components.Utility;

public partial class Stocks : ContentView, IRouteActivationAware
{
    private const int PageSize = 30;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private string? _inFlightRequest;
    private string? _queuedRequest;
    private string? _lastSuccessfulRequest;
    private bool _routeActive = true;
    private bool _refreshAfterCurrentLoad;

    public static readonly BindableProperty ApiBaseUrlProperty = BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(Stocks), string.Empty, propertyChanged: OnApiChanged);
    public static readonly BindableProperty UserRoleProperty = BindableProperty.Create(nameof(UserRole), typeof(string), typeof(Stocks), "customer");
    public static readonly BindableProperty IsAdminProperty = BindableProperty.Create(nameof(IsAdmin), typeof(bool), typeof(Stocks), false, propertyChanged: OnApiChanged);
    public static readonly BindableProperty CategoryFilterProperty = BindableProperty.Create(nameof(CategoryFilter), typeof(string), typeof(Stocks), string.Empty);
    public static readonly BindableProperty ConcernFilterProperty = BindableProperty.Create(nameof(ConcernFilter), typeof(string), typeof(Stocks), string.Empty);
    public static readonly BindableProperty BrandFilterProperty = BindableProperty.Create(nameof(BrandFilter), typeof(string), typeof(Stocks), string.Empty);
    public static readonly BindableProperty SearchFilterProperty = BindableProperty.Create(nameof(SearchFilter), typeof(string), typeof(Stocks), string.Empty);
    public static readonly BindableProperty IsFeaturedProperty = BindableProperty.Create(nameof(IsFeatured), typeof(bool), typeof(Stocks), false);
    public static readonly BindableProperty IsDiscountedProperty = BindableProperty.Create(nameof(IsDiscounted), typeof(bool), typeof(Stocks), false);
    public static readonly BindableProperty IsLoadingProperty = BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(Stocks), false);
    public static readonly BindableProperty HasStatusProperty = BindableProperty.Create(nameof(HasStatus), typeof(bool), typeof(Stocks), false);
    public static readonly BindableProperty StatusMessageProperty = BindableProperty.Create(nameof(StatusMessage), typeof(string), typeof(Stocks), string.Empty);
    public static readonly BindableProperty CurrentPageProperty = BindableProperty.Create(nameof(CurrentPage), typeof(int), typeof(Stocks), 1);
    public static readonly BindableProperty TotalProductsProperty = BindableProperty.Create(nameof(TotalProducts), typeof(int), typeof(Stocks), 0);
    public static readonly BindableProperty CardWidthProperty = BindableProperty.Create(nameof(CardWidth), typeof(double), typeof(Stocks), 320d);
    public static readonly BindableProperty ColumnCountProperty = BindableProperty.Create(nameof(ColumnCount), typeof(int), typeof(Stocks), 1);
    public static readonly BindableProperty HeaderContentProperty = BindableProperty.Create(nameof(HeaderContent), typeof(View), typeof(Stocks));
    public static readonly BindableProperty HasLoadedProperty = BindableProperty.Create(nameof(HasLoaded), typeof(bool), typeof(Stocks), false);

    public Stocks()
    {
        Products = [];
        InitializeComponent();
        RefreshCommand = new Command(async () => await LoadAsync(force: true, bypassProductCache: true), () => !IsLoading);
        ApplyFiltersCommand = new Command(async () => await ApplyFiltersAsync(), () => !IsLoading);
        PreviousCommand = new Command(async () =>
        {
            if (CanGoPrevious)
            {
                CurrentPage--;
                await LoadAsync();
            }
        }, () => CanGoPrevious && !IsLoading);
        NextCommand = new Command(async () =>
        {
            if (CanGoNext)
            {
                CurrentPage++;
                await LoadAsync();
            }
        }, () => CanGoNext && !IsLoading);
        AddToCartCommand = new Command<StockProductView>(item =>
        {
            if (item is not null)
                AddToCartRequested?.Invoke(this, item.Product);
        });
        SelectProductCommand = new Command<StockProductView>(item =>
        {
            if (item is not null)
                ProductSelected?.Invoke(this, item.Product);
        });
        AddProductCommand = new Command(() => AddProductRequested?.Invoke(this, EventArgs.Empty), () => IsAdmin);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public string UserRole { get => (string)GetValue(UserRoleProperty); set => SetValue(UserRoleProperty, value); }
    public bool IsAdmin { get => (bool)GetValue(IsAdminProperty); set => SetValue(IsAdminProperty, value); }
    public string CategoryFilter { get => (string)GetValue(CategoryFilterProperty); set => SetValue(CategoryFilterProperty, value); }
    public string ConcernFilter { get => (string)GetValue(ConcernFilterProperty); set => SetValue(ConcernFilterProperty, value); }
    public string BrandFilter { get => (string)GetValue(BrandFilterProperty); set => SetValue(BrandFilterProperty, value); }
    public string SearchFilter { get => (string)GetValue(SearchFilterProperty); set => SetValue(SearchFilterProperty, value); }
    public bool IsFeatured { get => (bool)GetValue(IsFeaturedProperty); set => SetValue(IsFeaturedProperty, value); }
    public bool IsDiscounted { get => (bool)GetValue(IsDiscountedProperty); set => SetValue(IsDiscountedProperty, value); }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); private set => SetValue(IsLoadingProperty, value); }
    public bool HasStatus { get => (bool)GetValue(HasStatusProperty); private set => SetValue(HasStatusProperty, value); }
    public string StatusMessage { get => (string)GetValue(StatusMessageProperty); private set => SetValue(StatusMessageProperty, value); }
    public int CurrentPage { get => (int)GetValue(CurrentPageProperty); private set => SetValue(CurrentPageProperty, value); }
    public int TotalProducts { get => (int)GetValue(TotalProductsProperty); private set => SetValue(TotalProductsProperty, value); }
    public double CardWidth { get => (double)GetValue(CardWidthProperty); private set => SetValue(CardWidthProperty, value); }
    public int ColumnCount { get => (int)GetValue(ColumnCountProperty); private set => SetValue(ColumnCountProperty, value); }
    public string CardOrientation
    {
        get
        {
            var windowWidth = Application.Current?.Windows.FirstOrDefault()?.Width ?? 0;
            var viewportWidth = windowWidth > 0 ? windowWidth : Width;
            return viewportWidth < TailwindScale.BreakpointMd
                && string.Equals(AppSettings.StoreCardLayout, "Horizontal", StringComparison.Ordinal)
                    ? "Horizontal"
                    : "Vertical";
        }
    }
    public View? HeaderContent { get => (View?)GetValue(HeaderContentProperty); set => SetValue(HeaderContentProperty, value); }
    public bool HasLoaded { get => (bool)GetValue(HasLoadedProperty); private set => SetValue(HasLoadedProperty, value); }
    public bool CanGoPrevious => CurrentPage > 1;
    public bool CanGoNext => CurrentPage < TotalPages;
    public bool ShowNoProducts => HasLoaded && !IsLoading && Products.Count == 0;
    public bool IsVerticalCardLayout => string.Equals(CardOrientation, "Vertical", StringComparison.Ordinal);
    public bool IsHorizontalCardLayout => string.Equals(CardOrientation, "Horizontal", StringComparison.Ordinal);
    public double SkeletonCardHeight => IsHorizontalCardLayout ? Math.Max(190, CardWidth * 0.72) : CardWidth + 190;
    public IReadOnlyList<int> SkeletonCardSlots { get; } = [1, 2, 3, 4, 5, 6];
    public int TotalPages => Math.Max(1, (int)Math.Ceiling((double)TotalProducts / PageSize));
    public string PageText => $"{CurrentPage} / {TotalPages}";
    public ObservableCollection<StockProductView> Products { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ApplyFiltersCommand { get; }
    public ICommand PreviousCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand AddToCartCommand { get; }
    public ICommand SelectProductCommand { get; }
    public ICommand AddProductCommand { get; }
    public event Action<object?, DiscoveryProduct>? AddToCartRequested;
    public event Action<object?, DiscoveryProduct>? ProductSelected;
    public event EventHandler? AddProductRequested;
    public event Action<object?, Exception>? RequestFailed;

    void IRouteActivationAware.SetRouteActive(bool isActive)
    {
        _routeActive = isActive;
        if (_routeActive && IsLoaded)
            _ = LoadAsync();
    }

    public Task RefreshAsync() => LoadAsync(force: true);

    private async void OnLoaded(object? sender, EventArgs args)
    {
        AppSettings.Changed += OnAppSettingsChanged;
        UtilityApi.ApiResponseCacheRefreshed += OnApiResponseCacheRefreshed;
        await LoadAsync();
    }

    private void OnUnloaded(object? sender, EventArgs args)
    {
        AppSettings.Changed -= OnAppSettingsChanged;
        UtilityApi.ApiResponseCacheRefreshed -= OnApiResponseCacheRefreshed;
    }

    private void OnApiResponseCacheRefreshed(string requestUri)
    {
        if (string.IsNullOrWhiteSpace(ApiBaseUrl))
            return;
        var currentRequest = UtilityApi.CreateUri(ApiBaseUrl, BuildProductPath()).AbsoluteUri;
        if (!_routeActive || !IsLoaded || !HasLoaded
            || !string.Equals(requestUri, currentRequest, StringComparison.Ordinal))
            return;

        if (IsLoading)
        {
            _refreshAfterCurrentLoad = true;
            return;
        }
        MainThread.BeginInvokeOnMainThread(() => _ = LoadAsync(force: true));
    }

    private void OnAppSettingsChanged(object? sender, EventArgs args) =>
        UpdateResponsiveLayout(Width);

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        UpdateResponsiveLayout(width);
    }

    private void UpdateResponsiveLayout(double width)
    {
        if (width <= 0)
            return;

        var windowWidth = Application.Current?.Windows.FirstOrDefault()?.Width ?? 0;
        var viewportWidth = windowWidth > 0 ? windowWidth : width;
        var widthIsMobile = viewportWidth < TailwindScale.BreakpointMd;
        var columns = widthIsMobile
            ? (string.Equals(AppSettings.StoreCardLayout, "Vertical", StringComparison.Ordinal) ? 2 : 1)
            : viewportWidth >= TailwindScale.BreakpointXl ? 4
            : viewportWidth >= TailwindScale.BreakpointLg ? 3
            : 2;
        var availableWidth = Math.Max(1, width - 28);
        var cardWidth = Math.Max(1, (availableWidth - (columns - 1) * 12) / columns);
        if (ColumnCount != columns)
            ColumnCount = columns;
        if (Math.Abs(CardWidth - cardWidth) > 1)
            CardWidth = cardWidth;
        OnPropertyChanged(nameof(CardOrientation));
        OnPropertyChanged(nameof(IsVerticalCardLayout));
        OnPropertyChanged(nameof(IsHorizontalCardLayout));
        OnPropertyChanged(nameof(SkeletonCardHeight));
    }

    public async Task ApplyFiltersAsync()
    {
        CurrentPage = 1;
        await LoadAsync(force: true);
    }

    private static void OnApiChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (Stocks)bindable;
        if (ReferenceEquals(oldValue, newValue) || Equals(oldValue, newValue))
            return;
        _ = control.LoadAsync();
    }

    private async Task LoadAsync(bool force = false, bool bypassProductCache = false)
    {
        if (!_routeActive)
            return;
        using var requestScope = UtilityApi.BeginRequestScope();
        if (string.IsNullOrWhiteSpace(ApiBaseUrl))
            return;
        var requestUri = UtilityApi.CreateUri(ApiBaseUrl, BuildProductPath());
        var requestKey = requestUri.AbsoluteUri;
        if (IsLoading)
        {
            if (!string.Equals(requestKey, _inFlightRequest, StringComparison.Ordinal))
                _queuedRequest = requestKey;
            return;
        }
        if (!force && string.Equals(requestKey, _lastSuccessfulRequest, StringComparison.Ordinal))
            return;

        IsLoading = true;
        OnPropertyChanged(nameof(ShowNoProducts));
        _inFlightRequest = requestKey;
        HasStatus = false;
        UpdateCommands();
        try
        {
            await LoadPageAsync(requestUri, bypassProductCache);
            _lastSuccessfulRequest = requestKey;
            HasLoaded = true;
            OnPropertyChanged(nameof(ShowNoProducts));
            OnPropertyChanged(nameof(PageText));
            OnPropertyChanged(nameof(CanGoPrevious));
            OnPropertyChanged(nameof(CanGoNext));
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetError(exception);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(ShowNoProducts));
            _inFlightRequest = null;
            UpdateCommands();
            if (_queuedRequest is not null)
            {
                _queuedRequest = null;
                await LoadAsync();
            }
            else if (_refreshAfterCurrentLoad)
            {
                _refreshAfterCurrentLoad = false;
                await LoadAsync(force: true);
            }
        }
    }

    private async Task LoadPageAsync(Uri requestUri, bool bypassProductCache)
    {
        var result = await FetchAsync<StockPageResponse>(requestUri, bypassProductCache);
        TotalProducts = result.Total;
        SetProducts(result.Data);
    }

    private string BuildProductPath()
    {
        var parameters = new List<string>
        {
            "model=product",
            "card=true",
            "include=category,brand,stock",
            $"limit={PageSize}"
        };
        if (!string.IsNullOrWhiteSpace(BrandFilter))
            parameters.Add($"brand={Uri.EscapeDataString(BrandFilter.Trim())}");
        if (!string.IsNullOrWhiteSpace(CategoryFilter))
            parameters.Add($"categoryName={Uri.EscapeDataString(CategoryFilter.Trim())}");
        if (!string.IsNullOrWhiteSpace(ConcernFilter))
            parameters.Add($"concern={Uri.EscapeDataString(ConcernFilter.Trim())}");
        if (!string.IsNullOrWhiteSpace(SearchFilter))
            parameters.Add($"query={Uri.EscapeDataString(SearchFilter.Trim())}");
        if (IsFeatured)
            parameters.Add("featured=true");
        if (IsDiscounted)
            parameters.Add("discounted=true");
        if (!IsAdmin)
        {
            parameters.Add("requireImages=true");
            parameters.Add("requirePrice=true");
        }
        parameters.Add("pagination=true");
        parameters.Add($"offset={(CurrentPage - 1) * PageSize}");
        return "api/dbhandler?" + string.Join("&", parameters);
    }

    private async Task<T> FetchAsync<T>(Uri requestUri, bool bypassProductCache)
    {
        using var response = await UtilityApi.SendAsync(
            HttpMethod.Get, requestUri, (object?)null, useLocalData: false, bypassCache: bypassProductCache);
        return await EEE.Components.Utility.UtilityApi.ReadJsonAsync<T>(response.Content, JsonOptions)
            ?? throw new JsonException($"The product endpoint returned an empty response for '{requestUri}'.");
    }

    private void SetProducts(IEnumerable<DiscoveryProduct> products)
    {
        Products.Clear();
        foreach (var product in products)
            Products.Add(new StockProductView(product, UserRole));
        OnPropertyChanged(nameof(ShowNoProducts));
    }

    private void UpdateCommands()
    {
        (RefreshCommand as Command)?.ChangeCanExecute();
        (ApplyFiltersCommand as Command)?.ChangeCanExecute();
        (PreviousCommand as Command)?.ChangeCanExecute();
        (NextCommand as Command)?.ChangeCanExecute();
        (AddProductCommand as Command)?.ChangeCanExecute();
    }

    private void SetError(Exception exception)
    {
        HasStatus = true;
        StatusMessage = exception.Message;
        RequestFailed?.Invoke(this, exception);
    }

    private sealed class StockPageResponse
    {
        public List<DiscoveryProduct> Data { get; set; } = [];
        public int Total { get; set; }
    }

}

public sealed class StockProductView
{
    public StockProductView(DiscoveryProduct product, string role)
    {
        Product = product;
        Name = product.Name;
        ImageUrl = product.ImageUrl;
        PriceText = product.PriceText(role);
    }

    public DiscoveryProduct Product { get; }
    public string Name { get; }
    public string ImageUrl { get; }
    public string PriceText { get; }
}
