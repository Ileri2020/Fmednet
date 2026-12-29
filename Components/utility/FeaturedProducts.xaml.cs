using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Input;
using Microsoft.Maui.ApplicationModel;

namespace EEE.Components.Utility;

public partial class FeaturedProducts : DeferredContentView
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private bool _hasLoaded;
    private bool _errorReported;

    public static readonly BindableProperty ApiBaseUrlProperty =
        BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(FeaturedProducts), string.Empty, propertyChanged: OnApiBaseUrlChanged);
    public static readonly BindableProperty UserRoleProperty =
        BindableProperty.Create(nameof(UserRole), typeof(string), typeof(FeaturedProducts), "customer");
    public static readonly BindableProperty IsAdminProperty =
        BindableProperty.Create(nameof(IsAdmin), typeof(bool), typeof(FeaturedProducts), false, propertyChanged: OnStateChanged);
    public static readonly BindableProperty IsLoadingProperty =
        BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(FeaturedProducts), false, propertyChanged: OnStateChanged);
    public static readonly BindableProperty ShowSkeletonProperty =
        BindableProperty.Create(nameof(ShowSkeleton), typeof(bool), typeof(FeaturedProducts), true, propertyChanged: OnStateChanged);
    public static readonly BindableProperty HasProductsProperty =
        BindableProperty.Create(nameof(HasProducts), typeof(bool), typeof(FeaturedProducts), false, propertyChanged: OnStateChanged);
    public static readonly BindableProperty HasStatusProperty =
        BindableProperty.Create(nameof(HasStatus), typeof(bool), typeof(FeaturedProducts), false, propertyChanged: OnStateChanged);
    public static readonly BindableProperty StatusMessageProperty =
        BindableProperty.Create(nameof(StatusMessage), typeof(string), typeof(FeaturedProducts), string.Empty);

    public FeaturedProducts()
    {
        Products = [];
        InitializeComponent();
        RefreshCommand = new Command(async () => await LoadAsync(force: true), () => !IsLoading);
        NavigateCommand = new Command<string>(path =>
        {
            if (!string.IsNullOrWhiteSpace(path))
                NavigationRequested?.Invoke(this, path);
        });
        ManageSectionsCommand = new Command(() => ManageSectionsRequested?.Invoke(this, EventArgs.Empty));
        Loaded += async (_, _) => await LoadAsync();
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public string UserRole { get => (string)GetValue(UserRoleProperty); set => SetValue(UserRoleProperty, value); }
    public bool IsAdmin { get => (bool)GetValue(IsAdminProperty); set => SetValue(IsAdminProperty, value); }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); private set => SetValue(IsLoadingProperty, value); }
    public bool ShowSkeleton { get => (bool)GetValue(ShowSkeletonProperty); private set => SetValue(ShowSkeletonProperty, value); }
    public bool HasProducts { get => (bool)GetValue(HasProductsProperty); private set => SetValue(HasProductsProperty, value); }
    public bool HasStatus { get => (bool)GetValue(HasStatusProperty); private set => SetValue(HasStatusProperty, value); }
    public string StatusMessage { get => (string)GetValue(StatusMessageProperty); private set => SetValue(StatusMessageProperty, value); }
    public bool ShouldShow => ShowSkeleton || HasProducts || HasStatus || IsAdmin;
    public bool ShowEmptyState => !ShowSkeleton && !HasProducts && !HasStatus;
    public ObservableCollection<DiscoveryProduct> Products { get; private set; }
    public ICommand RefreshCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand ManageSectionsCommand { get; }
    public event Action<object?, string>? NavigationRequested;
    public event Action<object?, EventArgs>? ManageSectionsRequested;
    public event Action<object?, Exception>? RequestFailed;

    public void ApplyHomeData(IEnumerable<DiscoveryFeaturedProduct> featured)
    {
        Products.Clear();
        foreach (var item in featured
                     .Select(item => item.Product)
                     .OfType<DiscoveryProduct>()
                     .Where(product => product.Price > 0
                         && !string.IsNullOrWhiteSpace(product.Id)
                         && !string.IsNullOrWhiteSpace(product.ImageUrl)))
            Products.Add(item);
        HasStatus = false;
        HasProducts = Products.Count > 0;
        ShowSkeleton = false;
        _hasLoaded = true;
    }

    private static void OnApiBaseUrlChanged(BindableObject bindable, object oldValue, object newValue) =>
        _ = ((FeaturedProducts)bindable).LoadAsync(force: true);

    private static void OnStateChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (FeaturedProducts)bindable;
        (control.RefreshCommand as Command)?.ChangeCanExecute();
        control.OnPropertyChanged(nameof(ShouldShow));
        control.OnPropertyChanged(nameof(ShowEmptyState));
    }

    protected override void OnLoadEnabled() => _ = LoadAsync();

    private async Task LoadAsync(bool force = false)
    {
        if (!IsLoadEnabled || IsLoading || string.IsNullOrWhiteSpace(ApiBaseUrl) || (!force && _hasLoaded))
            return;

        IsLoading = true;
        ShowSkeleton = true;
        HasStatus = false;
        _errorReported = false;
        try
        {
            var uri = UtilityApi.CreateUri(
                ApiBaseUrl,
                "api/dbhandler?model=featuredProduct&card=true&minimal=true&limit=15");
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null, useLocalData: false);
            var featured = await UtilityApi.ReadJsonAsync<List<DiscoveryFeaturedProduct>>(response.Content, JsonOptions);

            var products = featured
                .Select(item => item.Product)
                .OfType<DiscoveryProduct>()
                .Where(product => product.Price > 0
                    && !string.IsNullOrWhiteSpace(product.Id)
                    && !string.IsNullOrWhiteSpace(product.ImageUrl))
                .ToList();

            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                Products.Clear();
                foreach (var product in products)
                    Products.Add(product);
                HasProducts = Products.Count > 0;
            });
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetError(exception);
        }
        finally
        {
            IsLoading = false;
            ShowSkeleton = false;
            _hasLoaded = true;
        }
    }

    private void SetError(Exception exception)
    {
        StatusMessage = "Featured products couldn't be loaded. Please try again.";
        HasStatus = true;
        if (_errorReported)
            return;
        _errorReported = true;
        RequestFailed?.Invoke(this, exception);
    }
}
