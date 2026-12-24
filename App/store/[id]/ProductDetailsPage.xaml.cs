using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Input;
using EEE.Components.Utility;
using EEE.Components.UI;
using EEE.ClientApp;
using Microsoft.Maui.ApplicationModel;

namespace EEE.ClientApp.Pages;

public partial class ProductDetailsPage : RoutedView, IQueryAttributable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private string? _productId;
    private bool _descriptionExpanded;
    private int _selectedBulkPriceIndex;
    private int _selectedImageIndex;
    private bool? _isCompactLayout;
    private bool? _isWideLayout;

    public ProductDetailsPage()
    {
        InitializeComponent();
        BindingContext = this;
        ManageInitialLoad();
        AddToCartCommand = new Command(async () => await AddToCartAsync());
        WhatsAppCommand = new Command(async () => await OpenWhatsAppAsync());
        PreviousImageCommand = new Command(() => ChangeProductImage(-1));
        NextImageCommand = new Command(() => ChangeProductImage(1));
        ToggleDescriptionCommand = new Command(() =>
        {
            _descriptionExpanded = !_descriptionExpanded;
            NotifyProductChanged();
        });
        SimilarProducts.ProductSelected += async (_, product) => await OpenProductAsync(product.Id);
        SimilarProducts.AddToCartRequested += (_, product) => CommerceCartState.Shared.Add(product);
        Reviews.RequestFailed += async (_, exception) =>
            await DisplayAlertAsync("Reviews unavailable", exception.Message, "OK");
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        Loaded += OnProductLoaded;
        Unloaded += OnProductUnloaded;
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0)
            return;

        var isCompact = width < TailwindScale.BreakpointSm;
        if (_isCompactLayout != isCompact)
        {
            _isCompactLayout = isCompact;
            ActionGrid.ColumnDefinitions.Clear();
            ActionGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            if (!isCompact)
                ActionGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            ActionGrid.RowDefinitions.Clear();
            ActionGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            if (isCompact)
                ActionGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            NotifyProductChanged();
        }

        var isWide = width >= TailwindScale.BreakpointLg;
        if (_isWideLayout != isWide)
        {
            _isWideLayout = isWide;
            var imageHeight = TailwindScale.Space(isWide ? 120 : 72);
            ProductImagePanel.HeightRequest = imageHeight;
        }
    }

    public DiscoveryProduct? Product { get; private set; }
    public bool IsLoading { get; private set; }
    public bool HasStatus { get; private set; }
    public string StatusMessage { get; private set; } = string.Empty;
    public string ProductPriceText => Product?.PriceText(CommerceSessionState.CurrentUser?.Role ?? "visitor") ?? string.Empty;
    public string DescriptionText => string.IsNullOrWhiteSpace(Product?.Description)
        ? "No description available."
        : Product.Description;
    public string CurrentUserId => CommerceSessionState.CurrentUser?.Id ?? string.Empty;
    public bool HasIngredients => Product?.ActiveIngredients.Count > 0;
    public bool HasImages => GetProductImages().Count > 0;
    public bool HasMultipleImages => GetProductImages().Count > 1;
    public string CurrentProductImageUrl => GetProductImages().ElementAtOrDefault(_selectedImageIndex) ?? string.Empty;
    public string ProductImagePositionText => $"{_selectedImageIndex + 1} / {GetProductImages().Count}";
    public bool HasLongDescription => !string.IsNullOrWhiteSpace(Product?.Description) && Product.Description.Length > 220;
    public bool DescriptionExpanded => _descriptionExpanded;
    public int DescriptionMaxLines => DescriptionExpanded ? 20 : 4;
    public string DescriptionToggleText => DescriptionExpanded ? "Read less" : "Read more";
    public bool IsControlledMedicine => string.Equals(Product?.RegulatoryClassification, "controlled",
        StringComparison.OrdinalIgnoreCase)
        || string.Equals(Product?.RegulatoryClassification, "prescription",
        StringComparison.OrdinalIgnoreCase);
    public bool CanAddToCart => Product is not null && !IsControlledMedicine;
    public string WhatsAppButtonText => IsControlledMedicine ? "Consult via WhatsApp" : "Order via WhatsApp";
    public int WhatsAppButtonRow => _isCompactLayout == true && CanAddToCart ? 1 : 0;
    public int WhatsAppButtonColumn => _isCompactLayout == true ? 0 : CanAddToCart ? 1 : 0;
    public int WhatsAppButtonColumnSpan => CanAddToCart ? 1 : _isCompactLayout == true ? 1 : 2;
    public bool HasBulkPrices => Product?.BulkPrices.Count > 0;
    public IReadOnlyList<string> BulkPriceNames => Product?.BulkPrices
        .Select(price => $"{price.Name} ({price.Quantity})")
        .ToList() ?? [];
    public int SelectedBulkPriceIndex
    {
        get => _selectedBulkPriceIndex;
        set
        {
            _selectedBulkPriceIndex = value;
            OnPropertyChanged(nameof(BulkPriceText));
        }
    }
    public string BulkPriceText
    {
        get
        {
            if (Product is null || Product.BulkPrices.Count == 0)
                return string.Empty;
            var index = Math.Clamp(SelectedBulkPriceIndex, 0, Product.BulkPrices.Count - 1);
            var bulk = Product.BulkPrices[index];
            return $"₦{bulk.Price:N0} · {bulk.Quantity} units";
        }
    }
    public ICommand AddToCartCommand { get; }
    public ICommand WhatsAppCommand { get; }
    public ICommand ToggleDescriptionCommand { get; }
    public ICommand PreviousImageCommand { get; }
    public ICommand NextImageCommand { get; }

    private void OnProductLoaded(object? sender, EventArgs args)
    {
        CommerceSessionState.CurrentUserChanged += OnCurrentUserChanged;
        UpdateSessionBindings();
    }

    private void OnProductUnloaded(object? sender, EventArgs args) =>
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;

    private void OnCurrentUserChanged() =>
        MainThread.BeginInvokeOnMainThread(UpdateSessionBindings);

    private void UpdateSessionBindings()
    {
        SimilarProducts.UserRole = CommerceSessionState.CurrentUser?.Role ?? "visitor";
        OnPropertyChanged(nameof(CurrentUserId));
        OnPropertyChanged(nameof(ProductPriceText));
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue("id", out var value))
        {
            CompleteInitialLoad();
            return;
        }

        _productId = Convert.ToString(value);
        if (!string.IsNullOrWhiteSpace(_productId))
        {
            var productId = _productId;
            _ = RunInitialLoadAsync(() => LoadProductAsync(productId));
        }
        else
            CompleteInitialLoad();
    }

    private async Task LoadProductAsync(string productId)
    {
        IsLoading = true;
        HasStatus = false;
        NotifyProductChanged();
        try
        {
            var path = $"api/dbhandler?model=product&id={Uri.EscapeDataString(productId)}";
            using var response = await UtilityApi.SendAsync(HttpMethod.Get,
                UtilityApi.CreateUri(PageLayout.ApiBaseUrl, path), (object?)null, useLocalData: false);
            Product = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<DiscoveryProduct>(response.Content, JsonOptions)
                ?? throw new JsonException("The product endpoint returned an empty response.");
            _selectedImageIndex = 0;

            var categoryId = Product.Category?.Id;
            var similarPath = categoryId is null
                ? "api/dbhandler?model=product&card=true&include=category,brand,stock&limit=11"
                : $"api/dbhandler?model=product&card=true&categoryId={Uri.EscapeDataString(categoryId)}&include=category,brand,stock&limit=11";
            using var similarResponse = await UtilityApi.SendAsync(HttpMethod.Get,
                UtilityApi.CreateUri(PageLayout.ApiBaseUrl, similarPath), (object?)null, useLocalData: false);
            var similarProducts = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<List<DiscoveryProduct>>(similarResponse.Content, JsonOptions)
                ?? throw new JsonException("The similar products endpoint returned an empty response.");
            SimilarProducts.Products = similarProducts
                .Where(item => !string.Equals(item.Id, Product.Id, StringComparison.Ordinal))
                .Take(10)
                .ToList();
            Title = Product.Name;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            StatusMessage = exception.Message;
            HasStatus = true;
        }
        finally
        {
            IsLoading = false;
            NotifyProductChanged();
            CompleteInitialLoad();
        }
    }

    private async Task AddToCartAsync()
    {
        if (Product is null)
            return;
        if (IsControlledMedicine)
        {
            await DisplayAlertAsync(
                "Pharmacy verification required",
                "This medicine cannot be added directly to your cart. Contact a pharmacy representative for assistance.",
                "OK");
            return;
        }

        if (SelectedBulkPriceIndex >= 0 && Product.BulkPrices.Count > SelectedBulkPriceIndex)
        {
            var bulk = Product.BulkPrices[SelectedBulkPriceIndex];
            CommerceCartState.Shared.Add(new CommerceCartItem
            {
                ProductId = Product.Id,
                Product = new CommerceProduct
                {
                    Id = Product.Id,
                    Name = Product.Name,
                    Description = Product.Description ?? string.Empty,
                    Price = bulk.Price,
                    Images = Product.Images,
                    BulkPrices = Product.BulkPrices
                },
                Name = Product.Name,
                ImageUrl = Product.ImageUrl,
                Price = bulk.Price,
                BulkPriceId = bulk.Id,
                BulkName = bulk.Name,
                Category = Product.Category?.Name ?? "Medical"
            });
        }
        else
        {
            CommerceCartState.Shared.Add(Product);
        }
        await DisplayAlertAsync("Added to cart", $"{Product.Name} was added to your cart.", "Continue");
    }

    private async Task OpenWhatsAppAsync()
    {
        if (Product is null)
            return;
        var messageText = IsControlledMedicine
            ? $"Hello, I'd like to consult on the controlled/prescription medicine: {Product.Name}. Please guide me on how to proceed."
            : $"Hello, I would like to order: {Product.Name}.";
        var message = Uri.EscapeDataString(messageText);
        try
        {
            await Launcher.Default.OpenAsync($"{AppEnvironment.WhatsAppUrl}?text={message}");
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or UriFormatException or InvalidOperationException)
        {
            StatusMessage = exception.Message;
            HasStatus = true;
            NotifyProductChanged();
        }
    }

    private async Task OpenProductAsync(string productId)
    {
        if (!string.IsNullOrWhiteSpace(productId))
            await PageLayout.NavigateToAsync($"/products/{Uri.EscapeDataString(productId)}");
    }

    private IReadOnlyList<string> GetProductImages() =>
        Product?.Images?.Where(image => !string.IsNullOrWhiteSpace(image)).ToArray() ?? [];

    private void ChangeProductImage(int direction)
    {
        var imageCount = GetProductImages().Count;
        if (imageCount <= 1)
            return;

        _selectedImageIndex = (_selectedImageIndex + direction + imageCount) % imageCount;
        OnPropertyChanged(nameof(CurrentProductImageUrl));
        OnPropertyChanged(nameof(ProductImagePositionText));
    }

    private void NotifyProductChanged()
    {
        OnPropertyChanged(nameof(Product));
        OnPropertyChanged(nameof(ProductPriceText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(DescriptionMaxLines));
        OnPropertyChanged(nameof(DescriptionToggleText));
        OnPropertyChanged(nameof(HasLongDescription));
        OnPropertyChanged(nameof(HasIngredients));
        OnPropertyChanged(nameof(HasImages));
        OnPropertyChanged(nameof(HasMultipleImages));
        OnPropertyChanged(nameof(CurrentProductImageUrl));
        OnPropertyChanged(nameof(ProductImagePositionText));
        OnPropertyChanged(nameof(IsControlledMedicine));
        OnPropertyChanged(nameof(CanAddToCart));
        OnPropertyChanged(nameof(WhatsAppButtonText));
        OnPropertyChanged(nameof(WhatsAppButtonRow));
        OnPropertyChanged(nameof(WhatsAppButtonColumn));
        OnPropertyChanged(nameof(WhatsAppButtonColumnSpan));
        OnPropertyChanged(nameof(HasBulkPrices));
        OnPropertyChanged(nameof(BulkPriceNames));
        OnPropertyChanged(nameof(BulkPriceText));
        OnPropertyChanged(nameof(IsLoading));
        OnPropertyChanged(nameof(HasStatus));
        OnPropertyChanged(nameof(StatusMessage));
    }
}
