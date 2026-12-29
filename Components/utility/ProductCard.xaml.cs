using System.Net.Http;
using System.Net.Http.Json;
using System.Windows.Input;
using EEE.ClientApp;
using EEE.Components.UI;

namespace EEE.Components.Utility;

public partial class ProductCard : ContentView
{
    public static event Action<ProductCard>? EditRequested;
    public static event Action<object?, DiscoveryProduct>? QuickViewRequested;
    public static event Action<object?, DiscoveryProduct>? ProductOpenRequested;
    private static readonly object WishlistCacheLock = new();
    private static readonly Dictionary<string, (DateTime CachedAt, Task<HashSet<string>> Request)> WishlistCache = new(StringComparer.Ordinal);
    private bool _isLoadingWishlist;

    public static readonly BindableProperty ProductProperty = BindableProperty.Create(nameof(Product), typeof(DiscoveryProduct), typeof(ProductCard), propertyChanged: OnProductChanged);
    public static readonly BindableProperty ApiBaseUrlProperty = BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(ProductCard), string.Empty, propertyChanged: OnContextChanged);
    public static readonly BindableProperty UserIdProperty = BindableProperty.Create(nameof(UserId), typeof(string), typeof(ProductCard), string.Empty, propertyChanged: OnContextChanged);
    public static readonly BindableProperty UserRoleProperty = BindableProperty.Create(nameof(UserRole), typeof(string), typeof(ProductCard), "customer", propertyChanged: OnDisplayChanged);
    public static readonly BindableProperty IsAdminProperty = BindableProperty.Create(nameof(IsAdmin), typeof(bool), typeof(ProductCard), false, propertyChanged: OnAdminChanged);
    public static readonly BindableProperty ShowOutOfStockProperty = BindableProperty.Create(
        nameof(ShowOutOfStock), typeof(bool), typeof(ProductCard), false,
        propertyChanged: (bindable, _, _) => ((ProductCard)bindable).OnPropertyChanged(nameof(ShouldShowOutOfStock)));
    public static readonly BindableProperty IsInWishlistProperty = BindableProperty.Create(nameof(IsInWishlist), typeof(bool), typeof(ProductCard), false, BindingMode.TwoWay, propertyChanged: OnDisplayChanged);
    public static readonly BindableProperty DiscountProperty = BindableProperty.Create(nameof(Discount), typeof(double), typeof(ProductCard), 0d, propertyChanged: OnDisplayChanged);
    public static readonly BindableProperty CardClassesProperty = BindableProperty.Create(nameof(CardClasses), typeof(string), typeof(ProductCard), string.Empty);
    public static readonly BindableProperty CardOrientationProperty = BindableProperty.Create(
        nameof(CardOrientation), typeof(string), typeof(ProductCard), "Vertical", propertyChanged: OnOrientationChanged);
    public static readonly BindableProperty HasStatusProperty = BindableProperty.Create(nameof(HasStatus), typeof(bool), typeof(ProductCard), false);
    public static readonly BindableProperty IsDetailsOpenProperty = BindableProperty.Create(nameof(IsDetailsOpen), typeof(bool), typeof(ProductCard), false);
    public static readonly BindableProperty StatusMessageProperty = BindableProperty.Create(nameof(StatusMessage), typeof(string), typeof(ProductCard), string.Empty);

    public ProductCard()
    {
        InitializeComponent();
        UpdateOrientationClasses();
        AddToCartCommand = new Command(async () => await AddToCartAsync(), () => CanAddToCart);
        WishlistCommand = new Command(async () => await ToggleWishlistAsync(), () => Product is not null);
        DetailsCommand = new Command(() =>
        {
            if (Product is null)
                return;
            if (EEE.AppShell.Current?.SharedLayout is { } layout)
                layout.ShowProductQuickView(Product);
            else
                QuickViewRequested?.Invoke(this, Product);
        });
        OpenProductCommand = new Command(() =>
        {
            if (Product is not null)
                ProductOpenRequested?.Invoke(this, Product);
        });
        DeleteCommand = new Command(async () => await DeleteAsync(), () => IsAdmin && Product is not null);
        EditCommand = new Command(RequestEdit, () => IsAdmin && Product is not null);
    }

    public DiscoveryProduct? Product { get => (DiscoveryProduct?)GetValue(ProductProperty); set => SetValue(ProductProperty, value); }
    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public string UserId { get => (string)GetValue(UserIdProperty); set => SetValue(UserIdProperty, value); }
    public string UserRole { get => (string)GetValue(UserRoleProperty); set => SetValue(UserRoleProperty, value); }
    public bool IsAdmin { get => (bool)GetValue(IsAdminProperty); set => SetValue(IsAdminProperty, value); }
    public bool ShowOutOfStock { get => (bool)GetValue(ShowOutOfStockProperty); set => SetValue(ShowOutOfStockProperty, value); }
    public bool IsInWishlist { get => (bool)GetValue(IsInWishlistProperty); set => SetValue(IsInWishlistProperty, value); }
    public double Discount { get => (double)GetValue(DiscountProperty); set => SetValue(DiscountProperty, value); }
    public string CardClasses { get => (string)GetValue(CardClassesProperty); set => SetValue(CardClassesProperty, value); }
    public string CardOrientation { get => (string)GetValue(CardOrientationProperty); set => SetValue(CardOrientationProperty, value); }
    public bool IsHorizontalLayout => string.Equals(CardOrientation, "Horizontal", StringComparison.OrdinalIgnoreCase);
    public bool IsVerticalLayout => !IsHorizontalLayout;
    public bool HasStatus { get => (bool)GetValue(HasStatusProperty); private set => SetValue(HasStatusProperty, value); }
    public bool IsDetailsOpen { get => (bool)GetValue(IsDetailsOpenProperty); set => SetValue(IsDetailsOpenProperty, value); }
    public string StatusMessage { get => (string)GetValue(StatusMessageProperty); private set => SetValue(StatusMessageProperty, value); }
    public string CategoryName => Product?.Category?.Name ?? "Pharmacy";
    public bool IsInStock => Product?.InStock == true;
    public bool IsOutOfStock => Product is not null && !Product.InStock;
    public bool ShouldShowOutOfStock => ShowOutOfStock && IsOutOfStock;
    public bool HasBasePrice => Product is not null && double.IsFinite(Product.Price) && Product.Price > 0;
    public bool CanAddToCart => Product is not null && (IsControlled || HasBasePrice);
    public bool IsPrescription => IsClassification("Prescription Medicine", "prescription");
    public bool IsControlled => IsClassification("Controlled Medicine", "controlled");
    public string AddToCartText => IsControlled ? "Speak to Rep" : "Add to Cart";
    public string AddToCartDisplayText => IsControlled ? AddToCartText : string.Empty;
    public bool IsNotControlled => !IsControlled;
    public bool HasNoProductImage => string.IsNullOrWhiteSpace(ProductImageUrl);
    public string ProductImageUrl
    {
        get
        {
            var imageUrl = Product?.ImageUrl;
            if (string.IsNullOrWhiteSpace(imageUrl))
                return string.Empty;
            if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var absoluteUri)
                && (absoluteUri.Scheme == Uri.UriSchemeHttps || absoluteUri.Scheme == Uri.UriSchemeHttp))
                return absoluteUri.ToString();
            if (Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out var baseUri)
                && (baseUri.Scheme == Uri.UriSchemeHttps || baseUri.Scheme == Uri.UriSchemeHttp))
                return new Uri(baseUri, imageUrl).ToString();
            return imageUrl;
        }
    }
    public ImageSource? ProductImageSource
    {
        get
        {
            var imageUrl = ProductImageUrl;
            if (string.IsNullOrWhiteSpace(imageUrl))
                return null;

            if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            {
                return CachedImage.CreateUriSource(uri);
            }

            return ImageSource.FromFile(imageUrl);
        }
    }
    public string PriceText
    {
        get
        {
            if (Product is null)
                return string.Empty;
            var bulkPrice = string.Equals(UserRole, "wholesaler", StringComparison.OrdinalIgnoreCase)
                ? Product.BulkPrices.FirstOrDefault()
                : null;
            var price = bulkPrice is null
                ? Product.PriceForRole(UserRole)
                : bulkPrice.Price * (UserRole.Equals("wholesaler", StringComparison.OrdinalIgnoreCase) ? 1.1 : 1);
            var priceText = $"₦{Math.Ceiling(price * (1 - Math.Clamp(Discount, 0, 100) / 100) / 5) * 5:N0}";
            return bulkPrice is null ? priceText : $"{priceText}/{bulkPrice.Name}";
        }
    }
    public string WishlistButtonText => IsInWishlist ? "♥" : "♡";
    public string RatingText => "5.0";
    public string DetailsTitle => Product?.Name ?? "Product details";
    public ICommand AddToCartCommand { get; }
    public ICommand WishlistCommand { get; }
    public ICommand DetailsCommand { get; }
    public ICommand OpenProductCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand EditCommand { get; }
    public event Action<object?, DiscoveryProduct>? AddToCartRequested;
    public event Action<object?, DiscoveryProduct?>? ToggleWishlistRequested;
    public event Action<object?, DiscoveryProduct>? ProductSelected;
    public event Action<object?, DiscoveryProduct?>? ProductDeleted;
    public event Action<object?, Exception>? RequestFailed;

    private static void OnOrientationChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (ProductCard)bindable;
        control.OnPropertyChanged(nameof(IsHorizontalLayout));
        control.OnPropertyChanged(nameof(IsVerticalLayout));
        control.UpdateOrientationClasses();
    }

    private void UpdateOrientationClasses()
    {
        var classes = IsHorizontalLayout
            ? "w-full max-w-[560px] md:max-w-[256px]"
            : "w-full max-w-[320px] md:max-w-[256px]";
        TailwindStyle.SetClasses(this, classes);
    }

    private static void OnProductChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (ProductCard)bindable;
        control.OnPropertyChanged(nameof(CategoryName));
        control.OnPropertyChanged(nameof(IsInStock));
        control.OnPropertyChanged(nameof(IsOutOfStock));
        control.OnPropertyChanged(nameof(ShouldShowOutOfStock));
        control.OnPropertyChanged(nameof(HasBasePrice));
        control.OnPropertyChanged(nameof(CanAddToCart));
        control.OnPropertyChanged(nameof(IsPrescription));
        control.OnPropertyChanged(nameof(IsControlled));
        control.OnPropertyChanged(nameof(AddToCartText));
        control.OnPropertyChanged(nameof(AddToCartDisplayText));
        control.OnPropertyChanged(nameof(IsNotControlled));
        control.OnPropertyChanged(nameof(ProductImageUrl));
        control.OnPropertyChanged(nameof(ProductImageSource));
        control.OnPropertyChanged(nameof(HasNoProductImage));
        control.OnPropertyChanged(nameof(PriceText));
        control.OnPropertyChanged(nameof(RatingText));
        control.OnPropertyChanged(nameof(DetailsTitle));
        (control.DeleteCommand as Command)?.ChangeCanExecute();
        (control.EditCommand as Command)?.ChangeCanExecute();
        (control.WishlistCommand as Command)?.ChangeCanExecute();
        (control.AddToCartCommand as Command)?.ChangeCanExecute();
        _ = control.LoadWishlistStatusAsync();
    }

    private static void OnContextChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (ProductCard)bindable;
        control.OnPropertyChanged(nameof(ProductImageUrl));
        control.OnPropertyChanged(nameof(ProductImageSource));
        control.OnPropertyChanged(nameof(HasNoProductImage));
        _ = control.LoadWishlistStatusAsync();
    }

    private static void OnAdminChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (ProductCard)bindable;
        (control.DeleteCommand as Command)?.ChangeCanExecute();
        (control.EditCommand as Command)?.ChangeCanExecute();
    }

    private void RequestEdit()
    {
        if (IsAdmin && Product is not null)
            EditRequested?.Invoke(this);
    }

    public void RefreshProductDisplay()
    {
        OnPropertyChanged(nameof(CategoryName));
        OnPropertyChanged(nameof(ProductImageUrl));
        OnPropertyChanged(nameof(ProductImageSource));
        OnPropertyChanged(nameof(HasNoProductImage));
        OnPropertyChanged(nameof(HasBasePrice));
        OnPropertyChanged(nameof(CanAddToCart));
        OnPropertyChanged(nameof(PriceText));
        OnPropertyChanged(nameof(DetailsTitle));
        (AddToCartCommand as Command)?.ChangeCanExecute();
    }

    private static void OnDisplayChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (ProductCard)bindable;
        control.OnPropertyChanged(nameof(PriceText));
        control.OnPropertyChanged(nameof(WishlistButtonText));
        control.OnPropertyChanged(nameof(AddToCartText));
    }

    private bool IsClassification(string fullName, string shortName) =>
        string.Equals(Product?.RegulatoryClassification, fullName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(Product?.RegulatoryClassification, shortName, StringComparison.OrdinalIgnoreCase);

    private async Task AddToCartAsync()
    {
        if (Product is null)
            return;

        if (IsControlled)
        {
            var message = Uri.EscapeDataString(
                $"Hello, I'd like to consult on the controlled medicine: {Product.Name}. Please guide me on how to proceed.");
            try
            {
                await Launcher.Default.OpenAsync($"{AppEnvironment.WhatsAppUrl}?text={message}");
            }
            catch (Exception exception) when (exception is FeatureNotSupportedException or UriFormatException or InvalidOperationException)
            {
                SetError(exception);
            }
            return;
        }

        if (!HasBasePrice)
        {
            SetError(new InvalidOperationException("This product cannot be purchased until a price is set."));
            return;
        }

        if (AddToCartRequested is { } addToCartRequested)
            addToCartRequested(this, Product);
        else
            CommerceCartState.Shared.Add(Product);

        EEE.AppShell.Current?.SharedLayout.ShowNotification("Added to cart", Product.Name);
    }

    private async Task DeleteAsync()
    {
        if (!IsAdmin || Product is null || string.IsNullOrWhiteSpace(ApiBaseUrl))
            return;
        try
        {
            using var response = await UtilityApi.SendAsync(HttpMethod.Delete,
                UtilityApi.CreateUri(ApiBaseUrl, $"api/dbhandler?model=product&id={Uri.EscapeDataString(Product.Id)}"), (object?)null);
            ProductDeleted?.Invoke(this, Product);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            SetError(exception);
        }
    }

    private async Task ToggleWishlistAsync()
    {
        if (Product is null)
            return;
        if (string.IsNullOrWhiteSpace(ApiBaseUrl))
        {
            SetError(new InvalidOperationException("Set ApiBaseUrl to update the wishlist."));
            return;
        }

        try
        {
            using var response = await UtilityApi.SendAsync(HttpMethod.Post,
                UtilityApi.CreateUri(ApiBaseUrl, "api/wishlist"),
                new { productId = Product.Id });
            var result = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<WishlistToggleResult>(response.Content)
                ?? throw new System.Text.Json.JsonException("The wishlist endpoint returned an empty response.");
            IsInWishlist = result.Added;
            UpdateWishlistCache(ApiBaseUrl, UserId, Product.Id, result.Added);
            ToggleWishlistRequested?.Invoke(this, Product);
            HasStatus = false;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or TaskCanceledException)
        {
            SetError(exception);
        }
    }

    private async Task LoadWishlistStatusAsync()
    {
        if (_isLoadingWishlist || Product is null || string.IsNullOrWhiteSpace(ApiBaseUrl) || string.IsNullOrWhiteSpace(UserId))
            return;
        var productId = Product.Id;
        var apiBaseUrl = ApiBaseUrl;
        var userId = UserId;
        var cacheKey = $"{apiBaseUrl.TrimEnd('/')}|{userId}";
        Task<HashSet<string>>? request = null;
        _isLoadingWishlist = true;
        try
        {
            request = GetWishlistRequest(cacheKey, apiBaseUrl);
            var productIds = await request;
            if (Product?.Id == productId && ApiBaseUrl == apiBaseUrl && UserId == userId)
                IsInWishlist = productIds.Contains(productId);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or TaskCanceledException)
        {
            lock (WishlistCacheLock)
            {
                if (request is not null && WishlistCache.TryGetValue(cacheKey, out var cached)
                    && ReferenceEquals(cached.Request, request))
                    WishlistCache.Remove(cacheKey);
            }
            SetError(exception);
        }
        finally
        {
            _isLoadingWishlist = false;
        }
    }

    private static async Task<HashSet<string>> FetchWishlistProductIdsAsync(string apiBaseUrl)
    {
        using var response = await UtilityApi.SendAsync(HttpMethod.Get,
            UtilityApi.CreateUri(apiBaseUrl, "api/wishlist"), (object?)null);
        var result = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<WishlistProducts>(response.Content)
            ?? throw new System.Text.Json.JsonException("The wishlist endpoint returned an empty response.");
        return result.ProductIds.ToHashSet(StringComparer.Ordinal);
    }

    private static Task<HashSet<string>> GetWishlistRequest(string key, string apiBaseUrl)
    {
        lock (WishlistCacheLock)
        {
            if (WishlistCache.TryGetValue(key, out var existing)
                && DateTime.UtcNow - existing.CachedAt <= TimeSpan.FromMinutes(2))
                return existing.Request;

            var request = FetchWishlistProductIdsAsync(apiBaseUrl);
            WishlistCache[key] = (DateTime.UtcNow, request);
            return request;
        }
    }

    private static void UpdateWishlistCache(string apiBaseUrl, string userId, string productId, bool isInWishlist)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return;
        var key = $"{apiBaseUrl.TrimEnd('/')}|{userId}";
        lock (WishlistCacheLock)
        {
            if (!WishlistCache.TryGetValue(key, out var existing) || !existing.Request.IsCompletedSuccessfully)
                return;
            var productIds = new HashSet<string>(existing.Request.Result, StringComparer.Ordinal);
            if (isInWishlist)
                productIds.Add(productId);
            else
                productIds.Remove(productId);
            WishlistCache[key] = (DateTime.UtcNow, Task.FromResult(productIds));
        }
    }

    private void SetError(Exception exception)
    {
        HasStatus = true;
        StatusMessage = exception.Message;
        RequestFailed?.Invoke(this, exception);
    }

    private sealed class WishlistToggleResult
    {
        public bool Added { get; set; }
    }

    private sealed class WishlistProducts
    {
        public List<string> ProductIds { get; set; } = [];
    }
}
