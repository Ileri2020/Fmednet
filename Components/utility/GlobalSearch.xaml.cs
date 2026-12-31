using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Input;
using EEE.ClientApp;

namespace EEE.Components.Utility;

public partial class GlobalSearch : ContentView, IRouteActivationAware
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Shadow NoShadow = new()
    {
        Brush = new SolidColorBrush(Colors.Transparent),
        Opacity = 0,
        Radius = 0,
        Offset = Point.Zero
    };
    private CancellationTokenSource? _searchCancellation;
    private bool _routeActive = true;
    private bool _filtersLoaded;
    public static readonly BindableProperty ApiBaseUrlProperty = BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(GlobalSearch), string.Empty, propertyChanged: OnApiBaseUrlChanged);
    public static readonly BindableProperty UseOnlineDataProperty = BindableProperty.Create(nameof(UseOnlineData), typeof(bool), typeof(GlobalSearch), false, propertyChanged: OnDataSourceChanged);
    public static readonly BindableProperty PlaceholderProperty = BindableProperty.Create(nameof(Placeholder), typeof(string), typeof(GlobalSearch), "Search products...");
    public static readonly BindableProperty ClassNameProperty = BindableProperty.Create(nameof(ClassName), typeof(string), typeof(GlobalSearch), string.Empty);
    public static readonly BindableProperty ShowOuterBorderProperty = BindableProperty.Create(nameof(ShowOuterBorder), typeof(bool), typeof(GlobalSearch), true, propertyChanged: OnOuterBorderChanged);
    public static readonly BindableProperty ShowFiltersProperty = BindableProperty.Create(nameof(ShowFilters), typeof(bool), typeof(GlobalSearch), true, propertyChanged: OnShowFiltersChanged);
    public static readonly BindableProperty UserRoleProperty = BindableProperty.Create(nameof(UserRole), typeof(string), typeof(GlobalSearch), "customer", propertyChanged: OnFilterChanged);
    public static readonly BindableProperty SearchTextProperty = BindableProperty.Create(nameof(SearchText), typeof(string), typeof(GlobalSearch), string.Empty, BindingMode.TwoWay, propertyChanged: OnSearchTextChanged);
    public static readonly BindableProperty SelectedCategoryProperty = BindableProperty.Create(nameof(SelectedCategory), typeof(string), typeof(GlobalSearch), "All", BindingMode.TwoWay, propertyChanged: OnFilterChanged);
    public static readonly BindableProperty SelectedBrandProperty = BindableProperty.Create(nameof(SelectedBrand), typeof(string), typeof(GlobalSearch), "All", BindingMode.TwoWay, propertyChanged: OnFilterChanged);
    public static readonly BindableProperty SelectedPriceRangeProperty = BindableProperty.Create(nameof(SelectedPriceRange), typeof(string), typeof(GlobalSearch), "All", BindingMode.TwoWay, propertyChanged: OnFilterChanged);
    public static readonly BindableProperty IsLoadingProperty = BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(GlobalSearch), false,
        propertyChanged: (bindable, _, _) => ((GlobalSearch)bindable).OnPropertyChanged(nameof(IsIndicatorVisible)));
    public static readonly BindableProperty ShowLoadingIndicatorProperty = BindableProperty.Create(nameof(ShowLoadingIndicator), typeof(bool), typeof(GlobalSearch), true,
        propertyChanged: (bindable, _, _) => ((GlobalSearch)bindable).OnPropertyChanged(nameof(IsIndicatorVisible)));
    public static readonly BindableProperty ShowResultsProperty = BindableProperty.Create(nameof(ShowResults), typeof(bool), typeof(GlobalSearch), false);

    public GlobalSearch()
    {
        Categories = ["All"];
        Brands = ["All"];
        PriceRanges = ["All", "Under ₦5,000", "₦5,000–₦20,000", "Over ₦20,000"];
        Results = [];
        InitializeComponent();
        SearchCommand = new Command(async () => await SearchAsync());
        SelectProductCommand = new Command<DiscoveryProduct>(SelectProduct);
        Loaded += async (_, _) => await LoadFiltersAsync();
        Unloaded += (_, _) => _searchCancellation?.Cancel();
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public bool UseOnlineData { get => (bool)GetValue(UseOnlineDataProperty); set => SetValue(UseOnlineDataProperty, value); }
    public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public string ClassName { get => (string)GetValue(ClassNameProperty); set => SetValue(ClassNameProperty, value); }
    public bool ShowOuterBorder { get => (bool)GetValue(ShowOuterBorderProperty); set => SetValue(ShowOuterBorderProperty, value); }
    public bool ShowFilters { get => (bool)GetValue(ShowFiltersProperty); set => SetValue(ShowFiltersProperty, value); }
    public string UserRole { get => (string)GetValue(UserRoleProperty); set => SetValue(UserRoleProperty, value); }
    public string SearchText { get => (string)GetValue(SearchTextProperty); set => SetValue(SearchTextProperty, value); }
    public string SelectedCategory { get => (string)GetValue(SelectedCategoryProperty); set => SetValue(SelectedCategoryProperty, value); }
    public string SelectedBrand { get => (string)GetValue(SelectedBrandProperty); set => SetValue(SelectedBrandProperty, value); }
    public string SelectedPriceRange { get => (string)GetValue(SelectedPriceRangeProperty); set => SetValue(SelectedPriceRangeProperty, value); }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); private set => SetValue(IsLoadingProperty, value); }
    public bool ShowLoadingIndicator { get => (bool)GetValue(ShowLoadingIndicatorProperty); set => SetValue(ShowLoadingIndicatorProperty, value); }
    public bool IsIndicatorVisible => IsLoading && ShowLoadingIndicator;
    public bool ShowResults { get => (bool)GetValue(ShowResultsProperty); private set => SetValue(ShowResultsProperty, value); }
    public ObservableCollection<string> Categories { get; }
    public ObservableCollection<string> Brands { get; }
    public ObservableCollection<string> PriceRanges { get; }
    public ObservableCollection<SearchProductView> Results { get; }
    public ICommand SearchCommand { get; }
    public ICommand SelectProductCommand { get; }
    public event Action<object?, DiscoveryProduct>? ProductSelected;
    public event Action<object?, Exception>? SearchFailed;

    public void FocusSearchInput() => SearchEntry.Focus();

    public void ApplyHomeFilters(IEnumerable<DiscoveryCategory> categories, IEnumerable<DiscoveryBrand> brands)
    {
        SetFilterOptions(categories.Select(item => item.Name), brands.Select(item => item.Name));
    }

    void IRouteActivationAware.SetRouteActive(bool isActive)
    {
        _routeActive = isActive;
        if (_routeActive && IsLoaded && ShowFilters && !_filtersLoaded)
            _ = LoadFiltersAsync();
    }

    private void SetFilterOptions(IEnumerable<string> categories, IEnumerable<string> brands)
    {
        Categories.Clear();
        Categories.Add("All");
        foreach (var category in categories
                     .Where(name => !string.IsNullOrWhiteSpace(name))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(name => name))
            Categories.Add(category);

        Brands.Clear();
        Brands.Add("All");
        foreach (var brand in brands
                     .Where(name => !string.IsNullOrWhiteSpace(name))
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(name => name))
            Brands.Add(brand);
        _filtersLoaded = true;
    }

    private static void OnShowFiltersChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (GlobalSearch)bindable;
        var visible = (bool)newValue;
        control.FilterPanel.IsVisible = visible;
        control.PriceRangePicker.IsVisible = visible;
        if (visible && control.IsLoaded)
            _ = control.LoadFiltersAsync();
    }

    private static void OnOuterBorderChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not GlobalSearch control || control.SearchFrame is null) return;
        var visible = (bool)newValue;
        control.SearchFrame.StrokeThickness = visible ? 1 : 0;
        control.SearchFrame.Padding = visible ? new Thickness(8, 4, 6, 4) : new Thickness(0);
        if (!visible)
        {
            control.SearchFrame.Shadow = NoShadow;
            return;
        }

        var shadowBrush = new SolidColorBrush();
        shadowBrush.SetAppThemeColor(
            SolidColorBrush.ColorProperty,
            (Color)Application.Current!.Resources["ThemeShadowLight"],
            (Color)Application.Current.Resources["ThemeShadowDark"]);
        control.SearchFrame.Shadow = new Shadow
        {
            Brush = shadowBrush,
            Opacity = 0.08f,
            Radius = 8,
            Offset = new Point(0, 2)
        };
    }

    private static void OnApiBaseUrlChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (GlobalSearch)bindable;
        if (control.IsLoaded)
            _ = LoadFiltersIfVisibleAsync(control);
    }

    private static async Task LoadFiltersIfVisibleAsync(GlobalSearch control)
    {
        if (control.IsLoaded && control.ShowFilters)
            await control.LoadFiltersAsync();
    }

    private static void OnDataSourceChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (GlobalSearch)bindable;
        if (control.IsLoaded)
            _ = control.LoadFiltersAsync();
    }

    private static void OnSearchTextChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (GlobalSearch)bindable;
        control.ShowResults = !string.IsNullOrWhiteSpace((string)newValue);
        _ = control.DebouncedSearchAsync();
    }

    private static void OnFilterChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (GlobalSearch)bindable;
        if (control.IsLoaded)
            _ = control.SearchAsync();
    }

    private async Task LoadFiltersAsync()
    {
        if (!ShowFilters || !_routeActive || _filtersLoaded || string.IsNullOrWhiteSpace(ApiBaseUrl) || IsLoading)
            return;
        IsLoading = true;
        try
        {
            var categoriesUri = UtilityApi.CreateUri(ApiBaseUrl, "api/dbhandler?model=category&limit=200");
            var brandsUri = UtilityApi.CreateUri(ApiBaseUrl, "api/dbhandler?model=brand&limit=200");
            var categoriesTask = UtilityApi.SendAsync(
                HttpMethod.Get, categoriesUri, (object?)null, useLocalData: !UseOnlineData);
            var brandsTask = UtilityApi.SendAsync(
                HttpMethod.Get, brandsUri, (object?)null, useLocalData: !UseOnlineData);
            using var categoriesResponse = await categoriesTask;
            using var brandsResponse = await brandsTask;
            var categories = await UtilityApi.ReadJsonAsync<List<DiscoveryCategory>>(categoriesResponse.Content, JsonOptions);
            var brands = await UtilityApi.ReadJsonAsync<List<DiscoveryBrand>>(brandsResponse.Content, JsonOptions);
            SetFilterOptions(categories.Select(item => item.Name), brands.Select(item => item.Name));
            if (!string.IsNullOrWhiteSpace(SearchText))
                await SearchAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetError(exception);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task DebouncedSearchAsync()
    {
        _searchCancellation?.Cancel();
        _searchCancellation?.Dispose();
        _searchCancellation = new CancellationTokenSource();
        var token = _searchCancellation.Token;
        try
        {
            await Task.Delay(300, token);
            await SearchAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private async Task SearchAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ApiBaseUrl))
            return;
        var query = SearchText.Trim();
        if (query.Length > 0 && (query.Length < 3 || !query.Any(char.IsLetter)))
        {
            Results.Clear();
            return;
        }
        if (query.Length == 0)
        {
            Results.Clear();
            return;
        }

        IsLoading = true;
        try
        {
            var path = "api/dbhandler?model=product&card=true&include=category,brand,stock&limit=8";
            if (query.Length >= 3)
                path += $"&query={Uri.EscapeDataString(query)}";
            if (SelectedCategory != "All")
                path += $"&categoryName={Uri.EscapeDataString(SelectedCategory)}";
            if (SelectedBrand != "All")
                path += $"&brand={Uri.EscapeDataString(SelectedBrand)}";
            var uri = UtilityApi.CreateUri(ApiBaseUrl, path);
            using var response = await UtilityApi.SendAsync(
                HttpMethod.Get, uri, (object?)null, cancellationToken, useLocalData: !UseOnlineData);
            var products = await UtilityApi.ReadJsonAsync<List<DiscoveryProduct>>(response.Content, JsonOptions, cancellationToken);
            Results.Clear();
            foreach (var product in products.Where(product => MatchesPrice(product)).Take(8))
                Results.Add(new SearchProductView(product, UserRole));
            ShowResults = query.Length > 0;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (exception is not TaskCanceledException || !cancellationToken.IsCancellationRequested)
                SetError(exception);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private bool MatchesPrice(DiscoveryProduct product)
    {
        var price = product.PriceForRole(UserRole);
        return SelectedPriceRange switch
        {
            "Under ₦5,000" => price < 5000,
            "₦5,000–₦20,000" => price is >= 5000 and <= 20000,
            "Over ₦20,000" => price > 20000,
            _ => true
        };
    }

    private void SelectProduct(DiscoveryProduct? product)
    {
        if (product is not null)
        {
            ShowResults = false;
            ProductSelected?.Invoke(this, product);
        }
    }

    private void SetError(Exception exception)
    {
        Results.Clear();
        ShowResults = false;
        SearchFailed?.Invoke(this, exception);
    }

    public sealed class SearchProductView
    {
        public SearchProductView(DiscoveryProduct product, string role)
        {
            Product = product;
            Name = product.Name;
            ImageUrl = product.ImageUrl;
            Category = product.Category;
            PriceLabel = product.PriceText(role);
        }
        public DiscoveryProduct Product { get; }
        public string Name { get; }
        public string ImageUrl { get; }
        public DiscoveryCategory? Category { get; }
        public string PriceLabel { get; }
    }
}
