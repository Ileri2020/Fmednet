using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows.Input;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace EEE.Components.Utility;

public partial class CommonMedications : DeferredContentView
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim CacheGate = new(1, 1);
    private static int _refreshScheduled;
    private readonly Dictionary<string, string> _featuredIds = [];
    private bool _hasLoaded;
    public static readonly BindableProperty ApiBaseUrlProperty = BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(CommonMedications), string.Empty, propertyChanged: OnApiBaseUrlChanged);
    public static readonly BindableProperty IsAdminProperty = BindableProperty.Create(nameof(IsAdmin), typeof(bool), typeof(CommonMedications), false, propertyChanged: OnAdminChanged);
    public static readonly BindableProperty IsLoadingProperty = BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(CommonMedications), false, propertyChanged: OnLoadingChanged);
    public static readonly BindableProperty HasStatusProperty = BindableProperty.Create(nameof(HasStatus), typeof(bool), typeof(CommonMedications), false);
    public static readonly BindableProperty HasProductsProperty = BindableProperty.Create(nameof(HasProducts), typeof(bool), typeof(CommonMedications), false);
    public static readonly BindableProperty ShowSkeletonProperty = BindableProperty.Create(nameof(ShowSkeleton), typeof(bool), typeof(CommonMedications), true);
    public static readonly BindableProperty StatusMessageProperty = BindableProperty.Create(nameof(StatusMessage), typeof(string), typeof(CommonMedications), string.Empty);
    public CommonMedications()
    {
        Products = [];
        ManageProducts = [];
        InitializeComponent();
        RefreshCommand = new Command(async () => await LoadAsync(force: true), () => !IsLoading);
        ExploreCommand = new Command(() => NavigationRequested?.Invoke(this, "/store?featured=true"));
        OpenManagementCommand = new Command(OpenManagement);
        AddToCartCommand = new Command<CommerceProduct>(AddToCart);
        ToggleFeaturedCommand = new Command<CommerceProduct>(async product => await ToggleFeaturedAsync(product), product => IsAdmin && !IsLoading);
        Loaded += async (_, _) => await LoadAsync();
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public bool IsAdmin { get => (bool)GetValue(IsAdminProperty); set => SetValue(IsAdminProperty, value); }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); private set => SetValue(IsLoadingProperty, value); }
    public bool HasStatus { get => (bool)GetValue(HasStatusProperty); private set => SetValue(HasStatusProperty, value); }
    public bool HasProducts { get => (bool)GetValue(HasProductsProperty); private set => SetValue(HasProductsProperty, value); }
    public bool ShowSkeleton { get => (bool)GetValue(ShowSkeletonProperty); private set => SetValue(ShowSkeletonProperty, value); }
    public string StatusMessage { get => (string)GetValue(StatusMessageProperty); private set => SetValue(StatusMessageProperty, value); }
    public ObservableCollection<FeaturedProductView> Products { get; private set; }
    public ObservableCollection<FeaturedProductView> ManageProducts { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ExploreCommand { get; }
    public ICommand OpenManagementCommand { get; }
    public ICommand AddToCartCommand { get; }
    public ICommand ToggleFeaturedCommand { get; }
    public event Action<object?, CommerceProduct>? AddToCartRequested;
    public event Action<object?, string>? NavigationRequested;
    public event Action<object?, EventArgs>? ManageRequested;
    public event Action<object?, EventArgs>? FeaturedProductsChanged;
    public event Action<object?, Exception>? RequestFailed;

    public async Task ApplyHomeDataAsync(
        IEnumerable<CommerceProduct> products,
        IEnumerable<CommerceFeaturedProduct> featured)
    {
        await ApplyCatalogAsync(products, featured);
        HasStatus = false;
        ShowSkeleton = false;
        _hasLoaded = true;
#if WINDOWS
        await SaveLocalCacheAsync(CreateCacheSnapshot(), ApiBaseUrl);
#endif
    }

    private static void OnLoadingChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (CommonMedications)bindable;
        (control.RefreshCommand as Command)?.ChangeCanExecute();
        (control.ToggleFeaturedCommand as Command<CommerceProduct>)?.ChangeCanExecute();
    }

    private static void OnAdminChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((CommonMedications)bindable).UpdateCommandAvailability();

    private static void OnApiBaseUrlChanged(BindableObject bindable, object oldValue, object newValue) =>
        _ = ((CommonMedications)bindable).LoadAsync(force: true);

    private void UpdateCommandAvailability() =>
        (ToggleFeaturedCommand as Command<CommerceProduct>)?.ChangeCanExecute();

    protected override void OnLoadEnabled() => _ = LoadAsync();

    private async Task LoadAsync(bool force = false, bool allowDeferredLoad = false)
    {
        if ((!IsLoadEnabled && !allowDeferredLoad) || IsLoading || string.IsNullOrWhiteSpace(ApiBaseUrl) || (!force && _hasLoaded))
            return;
        IsLoading = true;
        ShowSkeleton = true;
        HasStatus = false;
        ScheduleDelayedRefresh();
        try
        {
#if WINDOWS
            if (!force)
            {
                HomeCatalogCache? cached = null;
                try
                {
                    cached = await ReadLocalCacheAsync(ApiBaseUrl);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
                {
                    SetError("Saved home products could not be read.");
                    RequestFailed?.Invoke(this, exception);
                }

                if (cached is not null)
                {
                    await ApplyCatalogAsync(cached.Products ?? [], cached.Featured ?? []);
                    if (Products.Count > 0)
                        ShowSkeleton = false;
                    return;
                }
            }
#endif
            var productUri = UtilityApi.CreateUri(ApiBaseUrl, "api/dbhandler?model=product&card=true&include=category&minimal=true&limit=50&requirePrice=true&requireImages=true");
            var featuredUri = UtilityApi.CreateUri(ApiBaseUrl, "api/dbhandler?model=featuredProduct&card=true&minimal=true&limit=15");
            var productsTask = UtilityApi.SendAsync(
                HttpMethod.Get, productUri, (object?)null, useLocalData: false);
            var featuredTask = UtilityApi.SendAsync(
                HttpMethod.Get, featuredUri, (object?)null, useLocalData: false);
            using var productsResponse = await productsTask;
            using var featuredResponse = await featuredTask;
            var products = await UtilityApi.ReadJsonAsync<List<CommerceProduct>>(productsResponse.Content, JsonOptions);
            var featured = await UtilityApi.ReadJsonAsync<List<CommerceFeaturedProduct>>(featuredResponse.Content, JsonOptions);
            HasStatus = false;
            await ApplyCatalogAsync(products, featured);
#if WINDOWS
            await SaveLocalCacheAsync(CreateCacheSnapshot(), ApiBaseUrl);
#endif
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetError(exception.Message);
            RequestFailed?.Invoke(this, exception);
        }
        finally
        {
            IsLoading = false;
            _hasLoaded = true;
            ShowSkeleton = false;
        }
    }

    private async Task ApplyCatalogAsync(IEnumerable<CommerceProduct> products, IEnumerable<CommerceFeaturedProduct> featured)
    {
        var featuredIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in featured)
        {
            if (!string.IsNullOrWhiteSpace(item.ProductId) && !string.IsNullOrWhiteSpace(item.Id))
                featuredIds[item.ProductId] = item.Id;
        }

        var managedProducts = products
            .Where(product => product.Price > 0 && product.Images is { Length: > 0 })
            .Select(product => new FeaturedProductView(product, featuredIds.ContainsKey(product.Id), ApiBaseUrl))
            .ToList();
        var carouselProducts = managedProducts.Take(15).ToList();

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            _featuredIds.Clear();
            foreach (var (productId, featuredId) in featuredIds)
                _featuredIds[productId] = featuredId;

            Products.Clear();
            foreach (var product in carouselProducts)
                Products.Add(product);

            ManageProducts.Clear();
            foreach (var product in managedProducts)
                ManageProducts.Add(product);

            HasProducts = Products.Count > 0;
        });
    }

    private HomeCatalogCache CreateCacheSnapshot() => new()
    {
        Products = ManageProducts.Select(item => item.Product).ToList(),
        Featured = _featuredIds.Select(item => new CommerceFeaturedProduct
        {
            Id = item.Value,
            ProductId = item.Key
        }).ToList()
    };

    private static string GetCachePath(string apiBaseUrl)
    {
        var apiHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(apiBaseUrl.TrimEnd('/'))));
        return Path.Combine(FileSystem.AppDataDirectory, $"{AppEnvironment.AppSlug}-home-common-medications-{apiHash}.json");
    }

    private void ScheduleDelayedRefresh()
    {
#if WINDOWS
        if (Interlocked.Exchange(ref _refreshScheduled, 1) == 0)
            _ = RefreshAfterStartupDelayAsync(this);
#endif
    }

    private static async Task RefreshAfterStartupDelayAsync(CommonMedications control)
    {
        await Task.Delay(TimeSpan.FromMinutes(5));
        await MainThread.InvokeOnMainThreadAsync(() =>
            control.LoadAsync(force: true, allowDeferredLoad: true));
    }

    private static async Task<HomeCatalogCache?> ReadLocalCacheAsync(string apiBaseUrl)
    {
        await CacheGate.WaitAsync();
        try
        {
            var path = GetCachePath(apiBaseUrl);
            if (!File.Exists(path))
                return null;
            var json = await File.ReadAllTextAsync(path);
            return await Task.Run(
                () => JsonSerializer.Deserialize<HomeCatalogCache>(json, JsonOptions)
                    ?? throw new JsonException("Saved home products contain invalid data."));
        }
        finally
        {
            CacheGate.Release();
        }
    }

    private async Task SaveLocalCacheAsync(HomeCatalogCache cache, string apiBaseUrl)
    {
        try
        {
            await CacheGate.WaitAsync();
            try
            {
                Directory.CreateDirectory(FileSystem.AppDataDirectory);
                var json = JsonSerializer.Serialize(cache, JsonOptions);
                await File.WriteAllTextAsync(GetCachePath(apiBaseUrl), json);
            }
            finally
            {
                CacheGate.Release();
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            SetError("Home products loaded, but could not be saved for offline use.");
            RequestFailed?.Invoke(this, exception);
        }
    }

    private void AddToCart(CommerceProduct? product)
    {
        if (product is not null)
            AddToCartRequested?.Invoke(this, product);
    }

    public void OpenManagement()
    {
        if (IsAdmin)
        {
            _ = LoadAsync(force: true);
            ManageRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task ToggleFeaturedAsync(CommerceProduct? product)
    {
        if (!IsAdmin || product is null || IsLoading)
            return;
        if (!_featuredIds.ContainsKey(product.Id) && _featuredIds.Count >= 16)
        {
            SetError("The home page can feature up to 16 products.");
            return;
        }
        IsLoading = true;
        HasStatus = false;
        try
        {
            if (_featuredIds.TryGetValue(product.Id, out var featuredId))
            {
                var uri = UtilityApi.CreateUri(ApiBaseUrl, $"api/dbhandler?model=featuredProduct&id={Uri.EscapeDataString(featuredId)}");
                using var response = await UtilityApi.SendAsync(HttpMethod.Delete, uri, (object?)null);
                _featuredIds.Remove(product.Id);
                UpdateProductView(product, false);
            }
            else
            {
                var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/dbhandler?model=featuredProduct");
                using var response = await UtilityApi.SendAsync(HttpMethod.Post, uri, new { productId = product.Id });
                var created = await UtilityApi.ReadJsonAsync<CommerceFeaturedProduct>(response.Content, JsonOptions);
                _featuredIds[product.Id] = created.Id;
                UpdateProductView(product, true);
            }
            FeaturedProductsChanged?.Invoke(this, EventArgs.Empty);
            await SaveLocalCacheAsync(CreateCacheSnapshot(), ApiBaseUrl);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetError(exception.Message);
            RequestFailed?.Invoke(this, exception);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void UpdateProductView(CommerceProduct product, bool featured)
    {
        foreach (var collection in new[] { Products, ManageProducts })
        {
            var index = -1;
            for (var itemIndex = 0; itemIndex < collection.Count; itemIndex++)
            {
                if (collection[itemIndex].Product.Id != product.Id)
                    continue;
                index = itemIndex;
                break;
            }
            if (index >= 0)
                collection[index] = new FeaturedProductView(product, featured, ApiBaseUrl);
        }
    }

    private void SetError(string message)
    {
        StatusMessage = message;
        HasStatus = true;
    }

    public sealed class FeaturedProductView
    {
        public FeaturedProductView(CommerceProduct product, bool featured, string apiBaseUrl)
        {
            Product = product;
            Name = product.Name;
            Images = product.Images;
            ImageUrl = ResolveImageUrl(apiBaseUrl, product.Images.FirstOrDefault());
            Category = product.Category;
            PriceText = $"₦{product.Price:N0}";
            IsFeatured = featured;
            CardProduct = new DiscoveryProduct
            {
                Id = product.Id,
                Name = product.Name,
                Description = product.Description,
                Price = product.Price,
                Images = product.Images,
                Category = product.Category is null ? null : new DiscoveryCategory { Id = product.Category.Id, Name = product.Category.Name }
            };
        }

        public CommerceProduct Product { get; }
        public DiscoveryProduct CardProduct { get; }
        public string Name { get; }
        public string[] Images { get; }
        public string ImageUrl { get; }
        public CommerceCategory? Category { get; }
        public string PriceText { get; }
        public bool IsFeatured { get; }
        public string FeaturedButtonText => IsFeatured ? "Remove from deals" : "Add to deals";
    }

    private sealed class HomeCatalogCache
    {
        public List<CommerceProduct>? Products { get; set; } = [];
        public List<CommerceFeaturedProduct>? Featured { get; set; } = [];
    }

    private static string ResolveImageUrl(string apiBaseUrl, string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
            return string.Empty;
        if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var absoluteUri)
            && (absoluteUri.Scheme == Uri.UriSchemeHttps || absoluteUri.Scheme == Uri.UriSchemeHttp))
            return absoluteUri.ToString();
        if (Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var baseUri)
            && (baseUri.Scheme == Uri.UriSchemeHttps || baseUri.Scheme == Uri.UriSchemeHttp))
            return new Uri(baseUri, imageUrl).ToString();
        return imageUrl;
    }
}
