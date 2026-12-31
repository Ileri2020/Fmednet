using System.Windows.Input;
using EEE.Components.Utility;
using EEE.ViewModels;
using EEE.ClientApp;
using Microsoft.Maui.ApplicationModel;
using System.Net.Http;
using System.Text.Json;

namespace EEE.ClientApp.Pages;

public partial class HomePage : RoutedView
{
    private readonly HashSet<DeferredContentView> _homeSectionsApplying = [];
    private readonly Dictionary<DeferredContentView, int> _appliedHomeDataVersions = [];
    private DeferredContentView[] _deferredHomeSections = [];
    private bool _sectionActivationQueued;
    private bool _homeDataLoaded;
    private HomePageData? _homePageData;
    private int _homeDataVersion;

    public HomePage() : this(new MainViewModel())
    {
    }

    public HomePage(MainViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(LoadHomeDataAsync);
        _deferredHomeSections =
        [
            HomeCommonMedications,
            HomeDiscounted,
            HomePartnerBrands,
            HomeCategories,
            HomeIngredients,
            HomeProducts
        ];
        ContactCommand = new Command(async () => await PageLayout.NavigateToAsync("/contact"));

        HomeHero.NavigationRequested += async (_, path) => await PageLayout.NavigateToAsync(path);
        HomeHero.ProductSelected += async (_, product) => await OpenProductAsync(product.Id);
        HomeHero.PrescriptionRequested += (_, _) => SnapPrescription.RequestOpen();
        HomeHero.SearchFailed += (_, _) =>
            PageLayout.ShowNotification("Search unavailable", "Search results couldn't be loaded. Please try again.");
        HomeHero.ActionFailed += async (_, exception) =>
            await DisplayAlertAsync("Action unavailable", exception.Message, "OK");

        HomeCommonMedications.AddToCartRequested += (_, product) => CommerceCartState.Shared.Add(product);
        HomeCommonMedications.NavigationRequested += async (_, path) => await PageLayout.NavigateToAsync(path);
        HomeCommonMedications.ManageRequested += (_, _) => HomeSectionsForm.IsOpen = true;
        HomeCommonMedications.FeaturedProductsChanged += (_, _) => HomeProducts.RefreshCommand.Execute(null);
        HomeCommonMedications.RequestFailed += (_, _) =>
            PageLayout.ShowNotification("Home products unavailable", "Saved home products couldn't be refreshed or stored. Please try again.");

        HomeDiscounted.NavigationRequested += async (_, path) => await PageLayout.NavigateToAsync(path);
        HomeDiscounted.ProductSelected += async (_, product) => await OpenProductAsync(product.Id);

        HomePartnerBrands.BrandSelected += async (_, brand) =>
            await OpenStoreAsync($"brand={Uri.EscapeDataString(brand.Name)}");

        HomeConcerns.ConcernSelected += async (_, concern) =>
            await OpenStoreAsync($"concern={Uri.EscapeDataString(concern.Category)}");

        HomeCategories.CategorySelected += async (_, category) =>
            await OpenStoreAsync($"categoryName={Uri.EscapeDataString(category.Name)}");

        HomeIngredients.IngredientSelected += async (_, ingredient) =>
            await OpenStoreAsync($"query={Uri.EscapeDataString(ingredient)}");

        HomeProducts.NavigationRequested += async (_, path) => await PageLayout.NavigateToAsync(path);
        HomeProducts.ManageSectionsRequested += (_, _) => HomeCommonMedications.OpenManagement();
        HomeProducts.RequestFailed += (_, _) =>
            PageLayout.ShowNotification("Home products unavailable", "Some home page sections couldn't be loaded. Please try again.");

        PageLayout.CategorySelected += async (_, category) =>
            await OpenStoreAsync($"categoryName={Uri.EscapeDataString(category.Name)}");

        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");

        Loaded += OnHomeLoaded;
        Unloaded += OnHomeUnloaded;
    }

    public ICommand ContactCommand { get; }

    private async Task LoadHomeDataAsync()
    {
        if (!_homeDataLoaded)
        {
            HomeLoadError.IsVisible = false;
            HomeLoadingShell.IsVisible = true;
        }
        try
        {
            var uri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/homepage");
            using var response = await UtilityApi.SendAsync(
                HttpMethod.Get, uri, (object?)null, useLocalData: false);
            var data = await UtilityApi.ReadJsonAsync<HomePageData>(response.Content);
            await MainThread.InvokeOnMainThreadAsync(() =>
            {
                HomeHero.ApplyHomeSearchFilters(
                    data.Categories,
                    data.Brands.Select(brand => new DiscoveryBrand { Id = brand.Id, Name = brand.Name }));
                _homePageData = data;
                _homeDataVersion++;
                _homeDataLoaded = true;
                HomeLoadingShell.IsVisible = false;
                HomeLoadError.IsVisible = false;
            });
            QueueNearbySectionActivation();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (!_homeDataLoaded)
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    HomeLoadingShell.IsVisible = false;
                    HomeLoadError.IsVisible = true;
                });
            PageLayout.ShowNotification(
                "Home content unavailable",
                "Homepage content could not be loaded. Please try again.");
            throw;
        }
    }

    private async void OnRetryHomeLoadClicked(object? sender, EventArgs args)
    {
        try
        {
            await LoadHomeDataAsync();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"Unable to retry homepage content: {exception.Message}");
        }
    }

    private void OnHomeLoaded(object? sender, EventArgs args)
    {
        CommerceSessionState.CurrentUserChanged += OnCurrentUserChanged;
        UtilityApi.ApiResponseCacheRefreshed += OnApiResponseCacheRefreshed;
        HomeScroll.Scrolled += OnHomeScrolled;
        HomeScroll.SizeChanged += OnHomeLayoutChanged;
        UpdateSessionBindings();
        QueueNearbySectionActivation();
    }

    private void OnHomeUnloaded(object? sender, EventArgs args)
    {
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
        UtilityApi.ApiResponseCacheRefreshed -= OnApiResponseCacheRefreshed;
        HomeScroll.Scrolled -= OnHomeScrolled;
        HomeScroll.SizeChanged -= OnHomeLayoutChanged;
    }

    private void OnApiResponseCacheRefreshed(string requestUri)
    {
        if (string.IsNullOrWhiteSpace(PageLayout.ApiBaseUrl) || !_homeDataLoaded || !IsLoaded
            || (PageLayout.CurrentPath != "/"
                && !NavigationUtility.IsActiveRoute(PageLayout.CurrentPath, "/home")))
            return;

        var homeRequest = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/homepage").AbsoluteUri;
        if (!string.Equals(requestUri, homeRequest, StringComparison.Ordinal))
            return;

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await LoadHomeDataAsync();
            }
            catch (Exception exception) when (
                exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
            {
                System.Diagnostics.Debug.WriteLine($"Unable to refresh cached homepage content: {exception.Message}");
            }
        });
    }

    private void OnHomeScrolled(object? sender, ScrolledEventArgs args) =>
        QueueNearbySectionActivation();

    private void OnHomeLayoutChanged(object? sender, EventArgs args) =>
        QueueNearbySectionActivation();

    private void QueueNearbySectionActivation()
    {
        if (_sectionActivationQueued || !IsLoaded) return;
        _sectionActivationQueued = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () =>
        {
            _sectionActivationQueued = false;
            if (IsLoaded) ActivateNearbySections();
        });
    }

    private void ActivateNearbySections()
    {
#if ANDROID
        if (UiIdle.Busy(300))
        {
            QueueNearbySectionActivation();
            return;
        }
#endif
        if (!_homeDataLoaded || _homePageData is null)
            return;

        var viewportHeight = HomeScroll.Height;
        if (viewportHeight <= 0)
            return;
        if (_homeSectionsApplying.Count > 0)
            return;

        var scrollTop = HomeScroll.ScrollY;
        var prefetchDistance = viewportHeight * 0.3;
        var activationTop = Math.Max(0, scrollTop - prefetchDistance);
        var activationBottom = scrollTop + viewportHeight + prefetchDistance;

        foreach (var section in _deferredHomeSections)
        {
            if (!section.IsVisible)
                continue;

            var sectionTop = GetVerticalOffset(section, HomeContent);
            if (sectionTop is null)
                continue;
            var sectionBottom = sectionTop.Value + section.Bounds.Height;
            var isNearViewport = sectionBottom >= activationTop && sectionTop.Value <= activationBottom;
            if (!isNearViewport)
                continue;

            if (_appliedHomeDataVersions.TryGetValue(section, out var appliedVersion)
                && appliedVersion == _homeDataVersion)
                continue;

            _homeSectionsApplying.Add(section);
            _ = ApplyHomeSectionDataAsync(section, _homePageData, _homeDataVersion);
            return;
        }
    }

    private async Task ApplyHomeSectionDataAsync(DeferredContentView section, HomePageData data, int version)
    {
        var applied = false;
        try
        {
            if (ReferenceEquals(section, HomeCommonMedications))
            {
                await HomeCommonMedications.ApplyHomeDataAsync(
                    data.Products,
                    data.FeaturedProducts.Select(item => new CommerceFeaturedProduct
                    {
                        Id = item.Id,
                        ProductId = item.ProductId
                    }));
            }
            else if (ReferenceEquals(section, HomeDiscounted))
                HomeDiscounted.ApplyHomeData(data.DiscountedProducts);
            else if (ReferenceEquals(section, HomePartnerBrands))
                HomePartnerBrands.ApplyHomeData(data.Brands);
            else if (ReferenceEquals(section, HomeCategories))
                HomeCategories.ApplyHomeData(data.Categories);
            else if (ReferenceEquals(section, HomeIngredients))
                HomeIngredients.ApplyHomeData(data.Ingredients);
            else if (ReferenceEquals(section, HomeProducts))
                HomeProducts.ApplyHomeData(data.FeaturedProducts);

            section.IsLoadEnabled = true;
            _appliedHomeDataVersions[section] = version;
            applied = true;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException or JsonException
                or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Unable to populate a homepage section: {exception.Message}");
            PageLayout.ShowNotification(
                "Home section unavailable",
                "This homepage section couldn't be displayed. Scroll back to try again.");
        }
        finally
        {
            _homeSectionsApplying.Remove(section);
            if ((applied || version != _homeDataVersion) && IsLoaded)
                QueueNearbySectionActivation();
        }
    }

    private static double? GetVerticalOffset(VisualElement element, VisualElement ancestor)
    {
        var offset = 0d;
        Element? current = element;
        while (current is VisualElement visual && !ReferenceEquals(visual, ancestor))
        {
            offset += visual.Bounds.Y;
            current = visual.Parent;
        }

        return ReferenceEquals(current, ancestor) ? offset : null;
    }

    private void OnCurrentUserChanged() =>
        MainThread.BeginInvokeOnMainThread(UpdateSessionBindings);

    private void UpdateSessionBindings()
    {
        var user = CommerceSessionState.CurrentUser;
        var role = user?.Role ?? "visitor";
        var isAdmin = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase);

        HomeHero.UserRole = role;
        HomeHero.IsAuthenticated = user is not null;

        HomeCommonMedications.IsAdmin = isAdmin;
        HomePartnerBrands.IsAdmin = isAdmin;
        HomeCategories.IsAdmin = isAdmin;

        HomeDiscounted.UserId = user?.Id ?? string.Empty;
        HomeDiscounted.UserRole = role;

        HomeProducts.UserRole = role;
        HomeProducts.IsAdmin = isAdmin;
    }

    private async Task OpenStoreAsync(string query) =>
        await PageLayout.NavigateToAsync($"/store?{query}");

    private async Task OpenProductAsync(string productId)
    {
        if (!string.IsNullOrWhiteSpace(productId))
            await PageLayout.NavigateToAsync($"/products/{Uri.EscapeDataString(productId)}");
    }

    private sealed class HomePageData
    {
        public List<CommerceProduct> Products { get; set; } = [];
        public List<DiscoveryFeaturedProduct> FeaturedProducts { get; set; } = [];
        public List<HeavilyDiscountedProduct> DiscountedProducts { get; set; } = [];
        public List<PartnerBrand> Brands { get; set; } = [];
        public List<DiscoveryCategory> Categories { get; set; } = [];
        public List<DiscoveryIngredientGroup> Ingredients { get; set; } = [];
    }
}
