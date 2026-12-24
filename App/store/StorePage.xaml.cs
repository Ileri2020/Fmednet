using System.Windows.Input;
using EEE.Components.Utility;
using EEE.ClientApp;
using Microsoft.Maui.ApplicationModel;
using EEE.Components.UI;

namespace EEE.ClientApp.Pages;

public partial class StorePage : RoutedView, IQueryAttributable
{
    private bool _isCompactLayout;
    private bool _storeProductsLoadStarted;

    public StorePage()
    {
        InitializeComponent();
        BindingContext = this;
        ManageInitialLoad();
        SetInitialLoadRetry(() => StoreProducts.RefreshAsync());
        StoreProducts.PropertyChanged += OnStoreProductsPropertyChanged;
        ContactCommand = new Command(async () => await PageLayout.NavigateToAsync("/contact"));
        OpenSpecialOrderCommand = new Command(() => SpecialOrderForm.IsOpen = true);
        ToggleStoreCardLayoutCommand = new Command(ToggleStoreCardLayout);

        StoreSearch.ProductSelected += async (_, product) => await OpenProductAsync(product.Id);
        StoreSearch.SearchFailed += async (_, exception) =>
            await DisplayAlertAsync("Search unavailable", exception.Message, "OK");
        StoreProducts.ProductSelected += async (_, product) => await OpenProductAsync(product.Id);
        StoreProducts.AddToCartRequested += (_, product) => CommerceCartState.Shared.Add(product);
        StoreProducts.RequestFailed += async (_, exception) =>
            await DisplayAlertAsync("Store unavailable", exception.Message, "OK");
        SpecialOrderForm.AddToCartRequested += (_, item) => CommerceCartState.Shared.Add(item);
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        Loaded += OnStoreLoaded;
        Unloaded += OnStoreUnloaded;
    }

    public ICommand ContactCommand { get; }
    public ICommand OpenSpecialOrderCommand { get; }
    public ICommand ToggleStoreCardLayoutCommand { get; }
    public bool IsCompactLayout => _isCompactLayout;
    public string StoreCardLayoutIcon => AppSettings.StoreCardLayout == "Horizontal"
        ? "layout_list.svg"
        : "layout_grid.svg";
    public string StoreCardLayoutActionText => AppSettings.StoreCardLayout == "Horizontal"
        ? "Switch to vertical product cards"
        : "Switch to horizontal product cards";

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0)
            return;

        var isCompactLayout = width < TailwindScale.BreakpointMd;
        if (_isCompactLayout == isCompactLayout)
            return;
        _isCompactLayout = isCompactLayout;
        OnPropertyChanged(nameof(IsCompactLayout));
    }

    private void OnStoreLoaded(object? sender, EventArgs args)
    {
        CommerceSessionState.CurrentUserChanged += OnCurrentUserChanged;
        AppSettings.Changed += OnAppSettingsChanged;
        UpdateSessionBindings();
        if (StoreProducts.HasLoaded)
            CompleteInitialLoad();
        else if (StoreProducts.HasStatus)
            MarkInitialLoadFailed();
        else if (StoreProducts.IsLoading)
            _storeProductsLoadStarted = true;
    }

    private void OnStoreProductsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(Stocks.IsLoading))
            return;

        if (StoreProducts.IsLoading)
            _storeProductsLoadStarted = true;
        else if (_storeProductsLoadStarted)
        {
            if (UtilityApi.CurrentRequestHasFailed || StoreProducts.HasStatus)
                MarkInitialLoadFailed();
            else
                CompleteInitialLoad();
        }
    }

    private void OnStoreUnloaded(object? sender, EventArgs args)
    {
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
        AppSettings.Changed -= OnAppSettingsChanged;
    }

    private void OnAppSettingsChanged(object? sender, EventArgs args)
    {
        OnPropertyChanged(nameof(StoreCardLayoutIcon));
        OnPropertyChanged(nameof(StoreCardLayoutActionText));
    }

    private void ToggleStoreCardLayout()
    {
        var nextLayout = AppSettings.StoreCardLayout == "Horizontal" ? "Vertical" : "Horizontal";
        AppSettings.SetStoreCardLayout(nextLayout);
    }

    private void OnCurrentUserChanged() =>
        MainThread.BeginInvokeOnMainThread(UpdateSessionBindings);

    private void UpdateSessionBindings()
    {
        var user = CommerceSessionState.CurrentUser;
        var role = user?.Role ?? "visitor";
        StoreSearch.UserRole = role;
        StoreProducts.UserRole = role;
        StoreProducts.IsAdmin = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        var hasProductQuery = false;
        if (query.TryGetValue("brand", out var brand))
        {
            StoreProducts.BrandFilter = Convert.ToString(brand) ?? string.Empty;
            hasProductQuery = true;
        }
        if (query.TryGetValue("categoryName", out var categoryName))
        {
            StoreProducts.CategoryFilter = Convert.ToString(categoryName) ?? string.Empty;
            hasProductQuery = true;
        }
        if (query.TryGetValue("concern", out var concern))
        {
            StoreProducts.ConcernFilter = Convert.ToString(concern) ?? string.Empty;
            hasProductQuery = true;
        }
        if (query.TryGetValue("discounted", out var discounted)
            && bool.TryParse(Convert.ToString(discounted), out var isDiscounted))
        {
            StoreProducts.IsDiscounted = isDiscounted;
            hasProductQuery = true;
        }
        if (query.TryGetValue("query", out var search))
        {
            var searchText = Convert.ToString(search) ?? string.Empty;
            StoreSearch.SearchText = searchText;
            StoreProducts.SearchFilter = searchText;
            hasProductQuery = true;
        }

        if (hasProductQuery && StoreProducts.IsLoaded)
            _ = StoreProducts.ApplyFiltersAsync();
    }

    private async Task OpenProductAsync(string productId)
    {
        if (!string.IsNullOrWhiteSpace(productId))
            await PageLayout.NavigateToAsync($"/products/{Uri.EscapeDataString(productId)}");
    }
}
