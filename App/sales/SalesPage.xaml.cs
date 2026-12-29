using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using EEE.Components.Utility;
using AutocompleteEntry = EEE.Components.UI.AutocompleteEntry;
using TailwindScale = EEE.Components.UI.TailwindScale;
using AppButton = EEE.Components.UI.Button;
using AppButtonSize = EEE.Components.UI.ButtonSize;
using AppButtonVariant = EEE.Components.UI.ButtonVariant;
using AppFlexLayout = EEE.Components.UI.TailwindFlexLayout;
using AppFlexItems = EEE.Components.UI.TailwindItems;
using AppFlexJustify = EEE.Components.UI.TailwindJustify;

namespace EEE.ClientApp.Pages;

public partial class SalesPage : RoutedView
{
    private const string ShowRemainingStorageKey = "futuremed-sales-show-remaining-stock";
    private const double ReceiptTableWidth = 760;
    private readonly Dictionary<string, InventorySalePricing> _stockPricing = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _catalogPrices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _productIdsByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SalesAvailabilityItem> _availability = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _barcodeProducts = new(StringComparer.Ordinal);
    private readonly List<SalesOrderLine> _orderItems = [];
    private List<string> _productNames = [];
    private List<string> _customerNames = [];
    private AutocompleteEntry? _productAutocomplete;
    private AutocompleteEntry? _customerAutocomplete;
    private Border? _selectedProductCard;
    private Border? _productSearchCard;
    private Label? _selectedProductName;
    private Label? _selectedUnitPrice;
    private Label? _selectedTotalPrice;
    private Label? _remainingStockText;
    private Button? _remainingStockButton;
    private Entry? _quantityEntry;
    private Button? _addToSalesButton;
    private Border? _receiptCard;
    private VerticalStackLayout? _receiptRows;
    private Label? _grandTotalLabel;
    private Label? _orderStatus;
    private DatePicker? _saleDate;
    private Picker? _paymentMethod;
    private Entry? _cashPaid;
    private Entry? _posPaid;
    private Entry? _change;
    private Button? _saveOrderButton;
    private Button? _newOrderButton;
    private Button? _quickSalesTabButton;
    private Button? _multiSalesTabButton;
    private MultiSalesPage? _multiSalesTab;
    private string? _selectedProduct;
    private SalesOrderLine? _editingOrderLine;
    private string? _savedReceiptNumber;
    private bool _isMultisalesTabActive;
    private bool _isSalesRouteActive;
    private bool _showRemainingStock = Preferences.Default.Get(ShowRemainingStorageKey, true);
    private bool _isSaving;
    private bool _isSaved;
    private bool _isSubmitting;
    private bool _catalogLoaded;
    private bool _isUpdatingProductSearch;
    private bool _isRefreshingAfterSignIn;
    private bool _refreshAfterSignInRequested;

    public SalesPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ReceiptPreview.Navigated += (_, args) =>
        {
            ReceiptPrintButton.IsEnabled = args.Result == WebNavigationResult.Success;
            if (args.Result != WebNavigationResult.Success)
            {
                ReceiptPrintStatus.Text = "The receipt preview could not be loaded.";
                ReceiptPrintStatus.IsVisible = true;
            }
        };
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    protected override void OnRouteActivated()
    {
        _isSalesRouteActive = true;
        _multiSalesTab?.SetEmbeddedActive(_isMultisalesTabActive);
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
        CommerceSessionState.CurrentUserChanged += OnCurrentUserChanged;
        if (SignInRequiredPrompt.IsVisible && CommerceSessionState.CurrentUser is not null)
            _ = RefreshAfterSignInAsync();
    }

    protected override void OnRouteDeactivated()
    {
        _isSalesRouteActive = false;
        _multiSalesTab?.SetEmbeddedActive(false);
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
    }

    private async Task RenderAsync()
    {
        SalesScroll.IsVisible = true;
        SalesTabTriggerScroll.IsVisible = false;
        SalesTabTriggers.IsVisible = false;
        MultiSalesHost.IsVisible = false;
        _multiSalesTab?.SetEmbeddedActive(false);
        SignInRequiredPrompt.IsVisible = false;
        AccessLoading.IsVisible = true;
        Workspace.Children.Clear();
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (user is null)
            {
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute("/sales"));
                return;
            }

            if (!HasSalesAccess(user.Role))
            {
                AccessLoading.IsVisible = false;
                SetHeading("Access restricted", $"You are signed in as {user.Role}, but Quick sales is limited to staff and administrators.");
                Workspace.Children.Add(CreateActionButton("Open my account", async () =>
                    await PageLayout.NavigateToAsync("/account"), outline: true));
                return;
            }

            AccessLoading.IsVisible = false;
            SetHeading(string.Empty, string.Empty);
            BuildQuickSalesWorkspace();
            await LoadCatalogAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            Workspace.Children.Clear();
            var isForbidden = exception is HttpRequestException { StatusCode: HttpStatusCode.Forbidden };
            var isUnauthorized = exception is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized };
            SetHeading(
                isForbidden ? "Access denied" : "Quick sales unavailable",
                GetSignInFailureMessage(exception));
            if (isUnauthorized)
            {
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute("/sales"));
            }
            else if (isForbidden)
                Workspace.Children.Add(CreateActionButton("Open my account", async () =>
                    await PageLayout.NavigateToAsync("/account"), outline: true));
            else
                Workspace.Children.Add(CreateActionButton("Retry", async () =>
                {
                    CommerceSessionState.ResetFailedSessionCheck();
                    await RunInitialLoadAsync(RenderAsync);
                }, outline: true));
        }
        finally
        {
            AccessLoading.IsVisible = false;
        }
    }

    private void ShowSignInPrompt()
    {
        SalesTabTriggerScroll.IsVisible = false;
        SalesTabTriggers.IsVisible = false;
        MultiSalesHost.IsVisible = false;
        _multiSalesTab?.SetEmbeddedActive(false);
        SalesScroll.IsVisible = false;
        SignInRequiredPrompt.IsVisible = true;
    }

    private void OnSignInRequiredClicked(object? sender, EventArgs args)
    {
        _ = PageLayout.NavigateToAsync(CreateAccountSignInRoute("/sales"));
    }

    private void OnCurrentUserChanged()
    {
        if (CommerceSessionState.CurrentUser is null)
            return;

        Dispatcher.Dispatch(() =>
        {
            if (SignInRequiredPrompt.IsVisible || AccessLoading.IsVisible)
                _ = RefreshAfterSignInAsync();
        });
    }

    private async Task RefreshAfterSignInAsync()
    {
        _refreshAfterSignInRequested = true;
        if (_isRefreshingAfterSignIn)
            return;

        _isRefreshingAfterSignIn = true;
        try
        {
            while (_refreshAfterSignInRequested)
            {
                _refreshAfterSignInRequested = false;
                await RunInitialLoadAsync(RenderAsync, force: true);
            }
        }
        finally
        {
            _isRefreshingAfterSignIn = false;
        }
    }

    private static bool HasSalesAccess(string role) =>
        string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
        || string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase);

    private static string GetSignInFailureMessage(Exception exception) =>
        exception switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } =>
                "You are not signed in or your session expired. Sign in with a staff or administrator account.",
            HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
                "You are signed in, but this account is not authorized to use Quick sales. Contact an administrator.",
            JsonException =>
                "We couldn't verify your sign-in because the session service returned invalid data. Check your connection and try again.",
            TaskCanceledException =>
                "We couldn't verify your sign-in because the service timed out. Check your connection and try again.",
            HttpRequestException =>
                "We couldn't verify your sign-in because the service is unreachable. Check your connection and try again.",
            _ =>
                "We couldn't verify your sign-in status. Please try again.",
        };

    private static string GetSalesOperationFailureMessage(Exception exception, string operation) =>
        exception switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } =>
                $"Your session expired. Sign in again to {operation}.",
            HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
                $"You are signed in, but your account isn't authorized to {operation}. Contact an administrator.",
            JsonException =>
                $"The server returned invalid data while trying to {operation}. Please retry.",
            TaskCanceledException =>
                $"The request to {operation} timed out. Check your connection and retry.",
            HttpRequestException =>
                $"Unable to connect to the service to {operation}. Check your network and retry.",
            _ =>
                $"Unable to {operation}. Please try again.",
        };

    private void BuildQuickSalesWorkspace()
    {
        BuildSalesTabTriggers();
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                CreateLabel($"{AppEnvironment.Name} · Point of sale", 12, true),
                CreateLabel("Quick sales", 24, true),
                CreateLabel("Only products in the online database can be sold.", 13)
            }
        }));

        _productAutocomplete = new AutocompleteEntry("Type a product name from the database");
        _productAutocomplete.MinimumQueryLength = 1;
        _productAutocomplete.SuggestionLabelSelector = GetProductSuggestionLabel;
        _productAutocomplete.SuggestionSelected += (_, name) => SelectProduct(name);
        _productAutocomplete.Input.TextChanged += (_, args) =>
        {
            if (!_isUpdatingProductSearch
                && _selectedProduct is not null
                && !string.Equals(args.NewTextValue?.Trim(), _selectedProduct, StringComparison.OrdinalIgnoreCase))
            {
                _selectedProduct = null;
                UpdateSelectedProductCard();
            }
        };
        _productAutocomplete.WidthRequest = 300;
        _productAutocomplete.MinimumWidthRequest = 300;
        var searchRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Justify = AppFlexJustify.Center,
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        searchRow.Children.Add(_productAutocomplete);
        var scanButton = new AppButton
        {
            Text = "Scan barcode",
            Variant = AppButtonVariant.Outline,
            Size = AppButtonSize.Small,
            CornerRadius = 0,
            ButtonPadding = new Thickness(12, 6),
            HorizontalOptions = LayoutOptions.Start,
            Command = new Command(async () => await OpenBarcodeDialog())
        };
        scanButton.MinimumWidthRequest = 110;
        searchRow.Children.Add(scanButton);
        _productSearchCard = CreateCard(new VerticalStackLayout
        {
            Spacing = 10,
            Children = { searchRow }
        });
        Workspace.Children.Add(_productSearchCard);

        _selectedProductName = CreateLabel(string.Empty, 20, true);
        _selectedUnitPrice = CreateLabel(string.Empty, 20, true);
        _selectedTotalPrice = CreateLabel(string.Empty, 24, true);
        _remainingStockText = CreateLabel(string.Empty, 13);
        _quantityEntry = CreateEntry("1", Keyboard.Numeric);
        _quantityEntry.HorizontalTextAlignment = TextAlignment.Center;
        _quantityEntry.HeightRequest = 40;
        _quantityEntry.Margin = 0;
        _quantityEntry.TextChanged += (_, _) => UpdateSelectedProductCard();
        _quantityEntry.Completed += (_, _) => NormalizeQuantity();
        _remainingStockButton = new Button
        {
            Text = _showRemainingStock ? "◉" : "○",
            Style = (Style)Application.Current!.Resources["ThemeButtonGhost"],
            WidthRequest = 38,
            HeightRequest = 38,
            Padding = 0,
            Margin = 0,
            CornerRadius = 19,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center
        };
        SemanticProperties.SetDescription(
            _remainingStockButton,
            _showRemainingStock ? "Hide remaining stock" : "Show remaining stock");
        _remainingStockButton.Clicked += (_, _) =>
        {
            _showRemainingStock = !_showRemainingStock;
            Preferences.Default.Set(ShowRemainingStorageKey, _showRemainingStock);
            UpdateSelectedProductCard();
        };
        _addToSalesButton = CreateActionButton("Add to sales list", AddSelectedProductToOrder);
        var decreaseQuantity = CreateActionButton("−", () => AdjustQuantity(-1), outline: true);
        decreaseQuantity.WidthRequest = 36;
        decreaseQuantity.MinimumWidthRequest = 32;
        decreaseQuantity.Padding = 0;
        decreaseQuantity.Margin = 0;
        var quantityControls = new Grid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(36),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(36)
            ],
            ColumnSpacing = 4,
            HorizontalOptions = LayoutOptions.Fill
        };
        quantityControls.Children.Add(decreaseQuantity);
        Grid.SetColumn(_quantityEntry, 1);
        quantityControls.Children.Add(_quantityEntry);
        var increaseQuantity = CreateActionButton("+", () => AdjustQuantity(1), outline: true);
        increaseQuantity.WidthRequest = 36;
        increaseQuantity.MinimumWidthRequest = 32;
        increaseQuantity.Padding = 0;
        increaseQuantity.Margin = 0;
        Grid.SetColumn(increaseQuantity, 2);
        quantityControls.Children.Add(increaseQuantity);

        var priceField = new VerticalStackLayout
        {
            MinimumWidthRequest = 110,
            Spacing = 2,
            Children = { CreateLabel("Unit sale price", 12), _selectedUnitPrice }
        };
        var quantityField = new VerticalStackLayout
        {
            MinimumWidthRequest = 170,
            Spacing = 2,
            Children = { CreateLabel("Quantity", 12, true), quantityControls }
        };
        var totalField = new VerticalStackLayout
        {
            MinimumWidthRequest = 110,
            Spacing = 2,
            HorizontalOptions = LayoutOptions.End,
            Children = { CreateLabel("Total price", 12, true), _selectedTotalPrice }
        };
        FlexLayout.SetGrow(priceField, 1);
        FlexLayout.SetGrow(quantityField, 1);
        FlexLayout.SetGrow(totalField, 1);
        var priceAndQuantityRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(3),
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { priceField, quantityField, totalField }
        };
        var remainingStockRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { _remainingStockText, _remainingStockButton }
        };
        _remainingStockText.MinimumWidthRequest = 150;
        FlexLayout.SetGrow(_remainingStockText, 1);
        var selectedHeader = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = 8
        };
        var productImageButton = CreateProductImageButton();
        selectedHeader.Children.Add(_selectedProductName);
        Grid.SetColumn(productImageButton, 1);
        selectedHeader.Children.Add(productImageButton);
        var selectedLayout = new VerticalStackLayout
        {
            Spacing = 10,
            Children = { selectedHeader, priceAndQuantityRow, remainingStockRow, _addToSalesButton }
        };
        _selectedProductCard = CreateCard(selectedLayout);
        _selectedProductCard.IsVisible = false;
        UpdateSelectedProductCard();
    }

    private void BuildSalesTabTriggers()
    {
        SalesTabTriggers.Children.Clear();
        _quickSalesTabButton = CreateSalesTabButton("Quick sales", isMultisales: false);
        _multiSalesTabButton = CreateSalesTabButton("Multisales", isMultisales: true);
        SalesTabTriggers.Children.Add(_quickSalesTabButton);
        SalesTabTriggers.Children.Add(_multiSalesTabButton);
        AddSalesActionButton("Today's sales", $"/multisales/daily?date={DateTime.Today:yyyy-MM-dd}");
        AddSalesActionButton("View sales", "/multisales/all");
        AddSalesActionButton("Unstocked", "/multisales/unstocked");
        SalesTabTriggerScroll.IsVisible = true;
        SalesTabTriggers.IsVisible = true;

        _multiSalesTab ??= new MultiSalesPage();
        _multiSalesTab.ConfigureEmbeddedNavigation(NavigateSalesTabAsync);
        if (!ReferenceEquals(MultiSalesHost.Content, _multiSalesTab))
            MultiSalesHost.Content = _multiSalesTab;

        SetActiveSalesTab(_isMultisalesTabActive);
    }

    private void AddSalesActionButton(string text, string path)
    {
        var button = CreateActionButton(text, async () => await NavigateSalesTabAsync(path));
        button.MinimumWidthRequest = 112;
        button.HeightRequest = 40;
        SalesTabTriggers.Children.Add(button);
    }

    private Button CreateSalesTabButton(string text, bool isMultisales)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[
                _isMultisalesTabActive == isMultisales ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            MinimumWidthRequest = 112,
            HeightRequest = 40,
            CornerRadius = 8
        };
        button.Clicked += (_, _) => SetActiveSalesTab(isMultisales);
        return button;
    }

    private void SetActiveSalesTab(bool showMultisales)
    {
        _isMultisalesTabActive = showMultisales;
        SalesScroll.IsVisible = !showMultisales;
        MultiSalesHost.IsVisible = showMultisales;
        _multiSalesTab?.SetEmbeddedActive(showMultisales && _isSalesRouteActive);
        if (_quickSalesTabButton is not null)
            _quickSalesTabButton.Style = (Style)Application.Current!.Resources[
                showMultisales ? "ThemeButtonPrimary" : "ThemeButtonOutline"];
        if (_multiSalesTabButton is not null)
            _multiSalesTabButton.Style = (Style)Application.Current!.Resources[
                showMultisales ? "ThemeButtonOutline" : "ThemeButtonPrimary"];
    }

    private async Task NavigateSalesTabAsync(string path)
    {
        var querySeparator = path.IndexOf('?');
        var route = (querySeparator >= 0 ? path[..querySeparator] : path).Trim('/');
        if (string.Equals(route, "sales", StringComparison.OrdinalIgnoreCase))
        {
            SetActiveSalesTab(false);
            return;
        }

        if (string.Equals(route, "multisales", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("multisales/", StringComparison.OrdinalIgnoreCase))
        {
            var query = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var subPath = route.Length > "multisales".Length
                ? route["multisales/".Length..]
                : string.Empty;
            if (subPath.Length > 0)
                query["path"] = WebUtility.UrlDecode(subPath);

            if (querySeparator >= 0)
            {
                foreach (var part in path[(querySeparator + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var pair = part.Split('=', 2);
                    query[WebUtility.UrlDecode(pair[0])] =
                        pair.Length > 1 ? WebUtility.UrlDecode(pair[1]) : string.Empty;
                }
            }

            _multiSalesTab?.ApplyQueryAttributes(query);
            SetActiveSalesTab(true);
            return;
        }

        await PageLayout.NavigateToAsync(path);
    }

    private async Task LoadCatalogAsync()
    {
        _catalogLoaded = false;
        try
        {
            var syncStatus = string.Empty;
            if (!InventoryApi.IsOfflineInventoryMode)
            {
                try
                {
                    var syncedCount = await InventoryApi.SyncPendingSalesAsync(PageLayout.ApiBaseUrl);
                    if (syncedCount > 0)
                        syncStatus = $"Synced {syncedCount} offline sale(s).";
                }
                catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
                {
                    syncStatus = GetSalesOperationFailureMessage(exception, "sync pending sales");
                }
            }

            InventorySalesCatalog catalog;
            List<SalesCatalogProduct> products;
            List<SalesAvailabilityItem> availability;
            List<string> customers;
            List<InventoryProductSnapshot> importedProducts = [];
            var missingOfflineCache = false;
            if (InventoryApi.IsOfflineInventoryMode)
            {
                importedProducts = await InventoryApi.GetImportedProductSnapshotsAsync();
                if (importedProducts.Count == 0)
                    throw new InvalidOperationException("No server-imported products are available locally. Go online and sync the Products database before recording offline sales.");

                var catalogTask = InventoryApi.GetOfflineCachedOrDefaultAsync<InventorySalesCatalog>(
                    PageLayout.ApiBaseUrl, "api/inventory/sales/catalog");
                var productsTask = InventoryApi.GetOfflineCachedOrDefaultAsync<List<SalesCatalogProduct>>(
                    PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true");
                var availabilityTask = InventoryApi.GetOfflineCachedOrDefaultAsync<List<SalesAvailabilityItem>>(
                    PageLayout.ApiBaseUrl, "api/inventory/products/availability");
                var customersTask = InventoryApi.GetOfflineCachedOrDefaultAsync<List<string>>(
                    PageLayout.ApiBaseUrl, "api/inventory/customers");
                await Task.WhenAll(catalogTask, productsTask, availabilityTask, customersTask);

                catalog = catalogTask.Result ?? new InventorySalesCatalog();
                products = productsTask.Result ?? importedProducts.Select(product => new SalesCatalogProduct
                {
                    Id = product.Id,
                    Name = product.Name,
                    Price = product.Price.GetValueOrDefault(),
                    Barcode = product.Barcode
                }).ToList();
                availability = availabilityTask.Result ?? [];
                customers = customersTask.Result ?? [];
                missingOfflineCache = catalogTask.Result is null
                    || productsTask.Result is null
                    || availabilityTask.Result is null
                    || customersTask.Result is null;
            }
            else
            {
                var catalogTask = InventoryApi.GetAsync<InventorySalesCatalog>(
                    PageLayout.ApiBaseUrl, "api/inventory/sales/catalog");
                var productsTask = InventoryApi.GetAsync<List<SalesCatalogProduct>>(
                    PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true");
                var availabilityTask = InventoryApi.GetAsync<List<SalesAvailabilityItem>>(
                    PageLayout.ApiBaseUrl, "api/inventory/products/availability");
                var customersTask = InventoryApi.GetAsync<List<string>>(
                    PageLayout.ApiBaseUrl, "api/inventory/customers");
                await Task.WhenAll(catalogTask, productsTask, availabilityTask, customersTask);
                catalog = catalogTask.Result;
                products = productsTask.Result;
                availability = availabilityTask.Result;
                customers = customersTask.Result;
            }

            var importedNames = importedProducts.Select(product => product.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _productNames = catalog.ProductNames
                .Concat(products.Select(product => product.Name))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Where(name => !InventoryApi.IsOfflineInventoryMode || importedNames.Contains(name.Trim()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _productIdsByName.Clear();
            foreach (var product in products.Where(product =>
                         !string.IsNullOrWhiteSpace(product.Id) && !string.IsNullOrWhiteSpace(product.Name)))
                _productIdsByName[product.Name.Trim()] = product.Id;
            foreach (var product in importedProducts.Where(product =>
                         !string.IsNullOrWhiteSpace(product.Id) && !string.IsNullOrWhiteSpace(product.Name)))
                _productIdsByName.TryAdd(product.Name.Trim(), product.Id);
            if (InventoryApi.IsOfflineInventoryMode && _productNames.Count == 0)
                _productNames = importedProducts.Select(product => product.Name)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            _stockPricing.Clear();
            foreach (var (name, pricing) in catalog.StockPricing)
                _stockPricing[name.Trim()] = pricing;
            _catalogPrices.Clear();
            _barcodeProducts.Clear();
            foreach (var product in products)
            {
                var name = product.Name.Trim();
                if (name.Length == 0)
                    continue;
                _catalogPrices[name] = product.Price;
                var barcode = product.Barcode?.Trim();
                if (string.IsNullOrEmpty(barcode))
                    continue;
                if (!_barcodeProducts.TryGetValue(barcode, out var names))
                    _barcodeProducts[barcode] = names = [];
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    names.Add(name);
            }
            if (InventoryApi.IsOfflineInventoryMode)
            {
                foreach (var product in importedProducts)
                {
                    if (!_catalogPrices.ContainsKey(product.Name))
                        _catalogPrices[product.Name] = product.Price.GetValueOrDefault();
                    var barcode = product.Barcode?.Trim();
                    if (string.IsNullOrEmpty(barcode))
                        continue;
                    if (!_barcodeProducts.TryGetValue(barcode, out var names))
                        _barcodeProducts[barcode] = names = [];
                    if (!names.Contains(product.Name, StringComparer.OrdinalIgnoreCase))
                        names.Add(product.Name);
                }
            }
            _availability.Clear();
            foreach (var item in availability)
                _availability[item.ProductName.Trim()] = item;
            _customerNames = customers
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            _productAutocomplete?.SetSuggestions(_productNames);
            _catalogLoaded = true;
            UpdateSelectedProductCard();
            if (missingOfflineCache)
                AddStatus("Offline catalog details are incomplete; locally synced products are available, with cached pricing and stock shown where available.");
            if (!string.IsNullOrWhiteSpace(syncStatus))
                AddStatus(syncStatus);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddStatus(GetSalesOperationFailureMessage(exception, "load sales data"), true);
        }
    }

    private string GetProductSuggestionLabel(string productName)
    {
        var price = GetProductPrices(productName).SalePrice;
        var remaining = _availability.TryGetValue(productName, out var stock)
            ? stock.AvailablePieces
            : 0;
        return $"{productName} · Sale {FormatMoney(price)} · {remaining:N0} pcs";
    }

    private Microsoft.Maui.Controls.Button CreateProductImageButton()
    {
        var button = new Microsoft.Maui.Controls.Button
        {
            Text = "📷",
            Style = (Style)Application.Current!.Resources["ThemeButtonOutline"],
            Padding = Thickness.Zero,
            FontSize = 18,
            CornerRadius = 6,
            MinimumWidthRequest = 44,
            WidthRequest = 44,
            HeightRequest = 44,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center
        };
        button.Clicked += async (_, _) => await OpenSelectedProductImageAsync();
        SemanticProperties.SetDescription(button, "Add an image to the selected product");
        return button;
    }

    private async Task OpenSelectedProductImageAsync()
    {
        if (string.IsNullOrWhiteSpace(_selectedProduct))
            return;
        _productIdsByName.TryGetValue(_selectedProduct, out var productId);
        if (AppShell.Current?.SharedLayout is not { } sharedLayout)
        {
            AddStatus("Product image options are unavailable right now.", true);
            return;
        }

        try
        {
            await sharedLayout.OpenProductImageManagerAsync(productId ?? string.Empty, _selectedProduct);
        }
        catch (Exception exception) when (exception is HttpRequestException
            or InvalidOperationException or FeatureNotSupportedException or TaskCanceledException or JsonException)
        {
            AddStatus($"Unable to open product image options: {exception.Message}", true);
        }
    }

    private void SelectProduct(string productName)
    {
        var canonical = _productNames.FirstOrDefault(name =>
            string.Equals(name, productName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (canonical is null)
        {
            AddStatus("Select a product from the database suggestions.", true);
            return;
        }

        _selectedProduct = canonical;
        _editingOrderLine = null;
        _productAutocomplete?.DismissOptions();
        _productAutocomplete?.Input.Unfocus();
        SetProductSearchText(string.Empty);
        if (_quantityEntry is not null)
            _quantityEntry.Text = "1";
        UpdateSelectedProductCard();
    }

    private void SetProductSearchText(string value)
    {
        if (_productAutocomplete is null)
            return;

        _isUpdatingProductSearch = true;
        try
        {
            _productAutocomplete.Input.Text = value;
        }
        finally
        {
            _isUpdatingProductSearch = false;
        }
    }

    private void UpdateSelectedProductCard()
    {
        if (_selectedProductCard is null)
            return;
        var hasProduct = !string.IsNullOrWhiteSpace(_selectedProduct);
        if (!hasProduct)
        {
            Workspace.Children.Remove(_selectedProductCard);
            _selectedProductCard.IsVisible = false;
            return;
        }
        if (!Workspace.Children.Contains(_selectedProductCard))
        {
            var receiptIndex = _receiptCard is null ? -1 : Workspace.Children.IndexOf(_receiptCard);
            var searchIndex = _productSearchCard is null ? -1 : Workspace.Children.IndexOf(_productSearchCard);
            var insertAt = receiptIndex >= 0
                ? receiptIndex
                : searchIndex >= 0 ? searchIndex + 1 : Workspace.Children.Count;
            Workspace.Children.Insert(insertAt, _selectedProductCard);
        }
        _selectedProductCard.IsVisible = true;

        var quantity = GetSelectedQuantity();
        var pricing = GetProductPrices(_selectedProduct!);
        var unitPrice = _editingOrderLine?.UnitPrice ?? pricing.SalePrice;
        var total = quantity * unitPrice;
        var available = _availability.TryGetValue(_selectedProduct!, out var stock)
            ? stock.AvailablePieces
            : 0;
        var alreadyOrdered = _orderItems
            .Where(item => !ReferenceEquals(item, _editingOrderLine))
            .Where(item => string.Equals(item.ProductName, _selectedProduct, StringComparison.OrdinalIgnoreCase))
            .Sum(item => item.Quantity);
        var remaining = available - alreadyOrdered - quantity;

        _selectedProductName!.Text = _selectedProduct;
        _selectedUnitPrice!.Text = FormatMoney(unitPrice);
        _selectedTotalPrice!.Text = FormatMoney(total);
        _addToSalesButton!.Text = _editingOrderLine is null ? "Add to sales list" : "Update sales line";
        _remainingStockButton!.Text = _showRemainingStock ? "◉" : "○";
        SemanticProperties.SetDescription(
            _remainingStockButton,
            _showRemainingStock ? "Hide remaining stock" : "Show remaining stock");
        _remainingStockText!.Text = _showRemainingStock
            ? $"Qty left: {remaining:N0} pcs · Amount left: {FormatMoney(remaining * unitPrice)}"
            : "Remaining quantity and amount hidden";
        _addToSalesButton!.IsEnabled = _catalogLoaded && !_isSaving && !_isSaved;
    }

    private async Task AddSelectedProductToOrder()
    {
        if (_isSaving || _isSaved)
        {
            AddStatus("Start a new order before changing a saved receipt.", true);
            return;
        }
        if (string.IsNullOrWhiteSpace(_selectedProduct)
            || !_productNames.Contains(_selectedProduct, StringComparer.OrdinalIgnoreCase))
        {
            AddStatus("Select a valid product from the online database suggestions.", true);
            return;
        }

        var quantity = GetSelectedQuantity();
        if (quantity < 1)
        {
            AddStatus("Quantity must be at least one.", true);
            return;
        }

        var name = _productNames.First(product =>
            string.Equals(product, _selectedProduct, StringComparison.OrdinalIgnoreCase));
        var prices = GetProductPrices(name);
        if (_editingOrderLine is not null)
        {
            _editingOrderLine.Quantity = quantity;
            _editingOrderLine = null;
        }
        else
        {
            var existing = _orderItems.FirstOrDefault(item =>
                string.Equals(item.ProductName, name, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
                _orderItems.Add(new SalesOrderLine(name, quantity, prices.SalePrice, prices.CostPrice));
            else
                existing.Quantity += quantity;
        }

        _selectedProduct = null;
        _editingOrderLine = null;
        SetProductSearchText(string.Empty);
        if (_selectedProductCard is not null)
        {
            Workspace.Children.Remove(_selectedProductCard);
            _selectedProductCard.IsVisible = false;
        }
        _quantityEntry!.Text = "1";
        EnsureReceiptCard();
        RefreshReceiptTable();
        UpdateSelectedProductCard();
        await Task.CompletedTask;
    }

    private void EnsureReceiptCard()
    {
        if (_receiptCard is not null)
            return;

        _saleDate = new DatePicker { Date = DateTime.Today };
        _saleDate.DateSelected += (_, args) => { };
        _customerAutocomplete = new AutocompleteEntry("Walk-in Customer");
        _customerAutocomplete.MinimumQueryLength = 1;
        _customerAutocomplete.SetSuggestions(_customerNames);
        _customerAutocomplete.SetSuggestions(_customerNames);
        _customerAutocomplete.SuggestionSelected += (_, _) => _customerAutocomplete.DismissOptions();
        _paymentMethod = new Picker
        {
            Title = "Payment method",
            ItemsSource = new[] { "Cash", "POS", "Cash & POS" },
            SelectedIndex = 0
        };
        _paymentMethod.SelectedIndexChanged += (_, _) => UpdatePaymentFields();
        _cashPaid = CreateEntry("0.00", Keyboard.Numeric);
        _posPaid = CreateEntry("0.00", Keyboard.Numeric);
        _change = CreateEntry("0.00", Keyboard.Numeric);
        _change.IsReadOnly = true;
        _cashPaid.TextChanged += (_, _) => UpdateChange();
        _posPaid.TextChanged += (_, _) => UpdateChange();

        var details = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Start,
            HorizontalOptions = LayoutOptions.Fill
        };
        details.Children.Add(CreateFormField("Customer name (optional)", _customerAutocomplete));
        details.Children.Add(CreateFormField("Payment method", _paymentMethod));
        details.Children.Add(CreateFormField("Cash paid", _cashPaid));
        details.Children.Add(CreateFormField("POS payment", _posPaid));
        details.Children.Add(CreateFormField("Change", _change));

        var receiptGrid = new Grid
        {
            WidthRequest = ReceiptTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)]
        };
        receiptGrid.Children.Add(CreateReceiptTableRow(
            ["S/N", "Product", "Qty", "Unit price", "Total", ""], true));
        _receiptRows = new VerticalStackLayout { Spacing = 0 };
        var receiptRowsScroll = new ScrollView
        {
            Content = _receiptRows,
            MaximumHeightRequest = 340,
            VerticalScrollBarVisibility = ScrollBarVisibility.Always
        };
        Grid.SetRow(receiptRowsScroll, 1);
        receiptGrid.Children.Add(receiptRowsScroll);
        var receiptTable = new EEE.Components.UI.Table
        {
            BodyContent = receiptGrid,
            WidthRequest = ReceiptTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        var tableScroll = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = receiptTable,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        };

        _grandTotalLabel = CreateLabel(string.Empty, 18, true);
        _orderStatus = CreateLabel(string.Empty, 13);
        _saveOrderButton = CreateActionButton("Save", SaveOrderAsync);
        _newOrderButton = CreateActionButton("New order", StartNewOrder, outline: true);
        _newOrderButton.IsVisible = false;
        var footerActions = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center
        };
        footerActions.Children.Add(CreateActionButton("Print", () =>
        {
            PrintReceipt();
            return Task.CompletedTask;
        }, outline: true));
        footerActions.Children.Add(_newOrderButton);
        footerActions.Children.Add(_saveOrderButton);

        _receiptCard = CreateCard(new VerticalStackLayout
        {
            Spacing = 14,
            Children =
            {
                CreateLabel("Customer order receipt", 20, true),
                CreateLabel("Review the items, enter payment details, then save once.", 13),
                CreateLabel("Sale date", 12, true),
                _saleDate,
                details,
                tableScroll,
                _grandTotalLabel,
                _orderStatus,
                footerActions
            }
        });
        Workspace.Children.Add(_receiptCard);
        UpdatePaymentFields();
    }

    private void RefreshReceiptTable()
    {
        if (_receiptRows is null)
            return;
        _receiptRows.Children.Clear();
        for (var index = 0; index < _orderItems.Count; index++)
        {
            var line = _orderItems[index];
            var row = CreateReceiptTableRow(
                [
                    (index + 1).ToString(CultureInfo.InvariantCulture),
                    line.ProductName,
                    line.Quantity.ToString(CultureInfo.InvariantCulture),
                    FormatMoney(line.UnitPrice),
                    FormatMoney(line.Total),
                    ""
                ]);
            if (!_isSaved)
            {
                foreach (var cell in row.Children.Take(5).OfType<View>())
                {
                    var editLine = new TapGestureRecognizer();
                    editLine.Tapped += (_, _) => SelectSalesLineForEdit(line);
                    cell.GestureRecognizers.Add(editLine);
                }
                var remove = CreateActionButton("×", () =>
                {
                    _orderItems.Remove(line);
                    if (ReferenceEquals(_editingOrderLine, line))
                    {
                        _editingOrderLine = null;
                        _selectedProduct = null;
                        _quantityEntry!.Text = "1";
                        UpdateSelectedProductCard();
                    }
                    if (_orderItems.Count == 0)
                        RemoveReceiptCard();
                    else
                        RefreshReceiptTable();
                    UpdateSelectedProductCard();
                    return Task.CompletedTask;
                }, outline: true);
                remove.FontSize = 14;
                var removeCell = new Border
                {
                    Padding = new Thickness(4),
                    StrokeThickness = 0.5,
                    Content = remove
                };
                row.Children.Remove(row.Children.Last());
                Grid.SetColumn(removeCell, 5);
                row.Children.Add(removeCell);
            }
            _receiptRows.Children.Add(row);
        }

        _receiptRows.Children.Add(CreateReceiptTableRow(
            ["", "", "", "Grand total", FormatMoney(OrderTotal), ""], true));
        _grandTotalLabel!.Text = $"Grand total: {FormatMoney(OrderTotal)}";
        UpdateChange();
        UpdateOrderControls();
    }

    private void SelectSalesLineForEdit(SalesOrderLine line)
    {
        if (_isSaved || _isSaving)
            return;
        _editingOrderLine = line;
        _selectedProduct = line.ProductName;
        _productAutocomplete?.DismissOptions();
        SetProductSearchText(string.Empty);
        if (_quantityEntry is not null)
            _quantityEntry.Text = line.Quantity.ToString(CultureInfo.InvariantCulture);
        UpdateSelectedProductCard();
    }

    private void UpdatePaymentFields()
    {
        if (_cashPaid is null || _posPaid is null)
            return;
        var method = GetPaymentMethod();
        if (_cashPaid.Parent is VerticalStackLayout cashField)
            cashField.IsVisible = method != "pos";
        if (_posPaid.Parent is VerticalStackLayout posField)
            posField.IsVisible = method != "cash";
        UpdateChange();
    }

    private void UpdateChange()
    {
        if (_change is null)
            return;
        if (_cashPaid is null || _posPaid is null || _orderItems.Count == 0)
        {
            _change.Text = string.Empty;
            return;
        }
        var paid = (GetPaymentMethod() == "pos" ? 0 : ParseNumber(_cashPaid.Text))
            + (GetPaymentMethod() == "cash" ? 0 : ParseNumber(_posPaid.Text));
        _change.Text = paid == 0 ? string.Empty : (paid - OrderTotal).ToString("N2", CultureInfo.InvariantCulture);
    }

    private async Task SaveOrderAsync()
    {
        if (_isSubmitting || _isSaving || _isSaved)
            return;
        if (_orderItems.Count == 0)
        {
            SetOrderStatus("Add at least one product before saving.", true);
            return;
        }
        if (!_catalogLoaded)
        {
            SetOrderStatus("The online product catalog is still loading. Please wait.", true);
            return;
        }

        var knownNames = new HashSet<string>(_productNames, StringComparer.OrdinalIgnoreCase);
        var unknown = _orderItems.Where(item => !knownNames.Contains(item.ProductName)).ToArray();
        if (unknown.Length > 0)
        {
            SetOrderStatus($"Cannot sell products missing from the database: {string.Join(", ", unknown.Select(item => item.ProductName))}", true);
            return;
        }

        var method = GetPaymentMethod();
        var cash = method == "pos" ? 0 : ParseNumber(_cashPaid?.Text);
        var pos = method == "cash" ? 0 : ParseNumber(_posPaid?.Text);
        var paid = cash + pos;
        if (paid + 0.005 < OrderTotal)
        {
            SetOrderStatus($"Full payment is required. Balance due: {FormatMoney(OrderTotal - paid)}.", true);
            return;
        }

        _isSubmitting = _isSaving = true;
        UpdateOrderControls();
        var isOffline = InventoryApi.IsOfflineInventoryMode;
        SetOrderStatus(isOffline ? "Saving sale on this device…" : "Saving sale to the online database…");
        var payload = new
        {
            date = new { date = (_saleDate?.Date ?? DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
            customerName = string.IsNullOrWhiteSpace(_customerAutocomplete?.Input.Text)
                ? (string?)null
                : _customerAutocomplete.Input.Text.Trim(),
            paymentMethod = method,
            cashPaid = cash,
            posPayment = pos,
            change = Math.Max(0, paid - OrderTotal),
            rows = _orderItems.Select((item, index) => new
            {
                sn = index + 1,
                productName = item.ProductName,
                pcsQty = item.Quantity,
                totalPcs = item.Quantity,
                wholesale = false,
                salesPrice = item.UnitPrice,
                price = item.UnitPrice,
                costPrice = item.CostPrice,
                total = item.Total
            }).ToArray()
        };

        try
        {
            string savedId;
            if (isOffline)
            {
                var offlinePayload = new
                {
                    date = payload.date,
                    sections = new[]
                    {
                        new
                        {
                            rows = payload.rows,
                            customerName = payload.customerName,
                            paymentMethod = payload.paymentMethod,
                            cashPaid = payload.cashPaid,
                            posPayment = payload.posPayment,
                            change = payload.change
                        }
                    }
                };
                savedId = await InventoryApi.QueueOfflineSaleAsync(offlinePayload);
            }
            else
            {
                savedId = (await InventoryApi.SendAsync<SalesSaveResult>(
                    PageLayout.ApiBaseUrl, HttpMethod.Post, "api/inventory/sales", payload)).Id;
            }
            _savedReceiptNumber = string.IsNullOrWhiteSpace(savedId)
                ? $"FM-{DateTimeOffset.Now:yyyyMMddHHmmssfff}"
                : $"FM-{savedId[^Math.Min(8, savedId.Length)..].ToUpperInvariant()}";
            _isSaved = true;
            foreach (var item in _orderItems)
            {
                if (_availability.TryGetValue(item.ProductName, out var available))
                    available.AvailablePieces -= item.Quantity;
            }
            RefreshReceiptTable();
            SetOrderStatus(isOffline
                ? $"Sale saved on this device and will sync when online. Receipt {_savedReceiptNumber}."
                : $"Sale saved successfully. Receipt {_savedReceiptNumber}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetOrderStatus(GetSalesOperationFailureMessage(exception, "save the sale"), true);
        }
        finally
        {
            _isSubmitting = _isSaving = false;
            UpdateOrderControls();
            UpdateSelectedProductCard();
        }
    }

    private void UpdateOrderControls()
    {
        var editable = !_isSaving && !_isSaved;
        if (_saveOrderButton is not null)
        {
            _saveOrderButton.IsEnabled = editable;
            _saveOrderButton.Text = _isSaving ? "Saving…" : _isSaved ? "Saved" : "Save";
        }
        if (_newOrderButton is not null)
            _newOrderButton.IsVisible = _isSaved;
        if (_paymentMethod is not null)
            _paymentMethod.IsEnabled = editable;
        if (_cashPaid is not null)
            _cashPaid.IsEnabled = editable;
        if (_posPaid is not null)
            _posPaid.IsEnabled = editable;
        if (_customerAutocomplete is not null)
            _customerAutocomplete.Input.IsEnabled = editable;
        if (_saleDate is not null)
            _saleDate.IsEnabled = editable;
        if (_addToSalesButton is not null)
            _addToSalesButton.IsEnabled = editable && _catalogLoaded;
    }

    private void SetOrderStatus(string text, bool isError = false)
    {
        if (_orderStatus is null)
        {
            AddStatus(text, isError);
            return;
        }
        _orderStatus.Text = text;
        _orderStatus.SetAppThemeColor(
            Label.TextColorProperty,
            isError
                ? (Color)Application.Current!.Resources["ThemeDestructiveLight"]
                : (Color)Application.Current!.Resources["ThemeMutedForegroundLight"],
            isError
                ? (Color)Application.Current!.Resources["ThemeDestructiveDark"]
                : (Color)Application.Current!.Resources["ThemeMutedForegroundDark"]);
    }

    private async Task StartNewOrder()
    {
        _orderItems.Clear();
        _editingOrderLine = null;
        _savedReceiptNumber = null;
        _isSaved = _isSaving = _isSubmitting = false;
        _selectedProduct = null;
        if (_productAutocomplete is not null)
            _productAutocomplete.Input.Text = string.Empty;
        if (_quantityEntry is not null)
            _quantityEntry.Text = "1";
        if (_customerAutocomplete is not null)
            _customerAutocomplete.Input.Text = string.Empty;
        if (_cashPaid is not null)
            _cashPaid.Text = string.Empty;
        if (_posPaid is not null)
            _posPaid.Text = string.Empty;
        if (_saleDate is not null)
            _saleDate.Date = DateTime.Today;
        RemoveReceiptCard();
        UpdateSelectedProductCard();
        await Task.CompletedTask;
    }

    private void RemoveReceiptCard()
    {
        if (_receiptCard is not null)
            Workspace.Children.Remove(_receiptCard);
        _receiptCard = null;
        _receiptRows = null;
        _grandTotalLabel = null;
        _orderStatus = null;
        _saveOrderButton = null;
        _newOrderButton = null;
        _saleDate = null;
        _paymentMethod = null;
        _cashPaid = null;
        _posPaid = null;
        _change = null;
        _customerAutocomplete = null;
    }

    private async Task OpenBarcodeDialog()
    {
        if (!_catalogLoaded)
        {
            AddStatus("Wait for the online product catalog to load before scanning.", true);
            return;
        }
        BarcodeInput.Text = string.Empty;
        BarcodeStatus.Text = string.Empty;
        BarcodeStatus.IsVisible = false;
        BarcodeDialog.IsOpen = true;
        await Task.Delay(100);
        BarcodeInput.Focus();
    }

    private void OnBarcodeCompleted(object? sender, EventArgs args) => FindBarcodeProduct();
    private void OnBarcodeFindClicked(object? sender, EventArgs args) => FindBarcodeProduct();
    private void OnBarcodeCancelClicked(object? sender, EventArgs args) => BarcodeDialog.IsOpen = false;

    private void FindBarcodeProduct()
    {
        var barcode = BarcodeInput.Text?.Trim() ?? string.Empty;
        if (barcode.Length == 0)
        {
            ShowBarcodeError("Scan or enter a product barcode first.");
            return;
        }
        if (!_barcodeProducts.TryGetValue(barcode, out var matches) || matches.Count == 0)
        {
            ShowBarcodeError("No product in the online database matches this barcode.");
            return;
        }
        if (matches.Count > 1)
        {
            ShowBarcodeError("This barcode belongs to multiple products. Search by product name instead.");
            return;
        }

        SelectProduct(matches[0]);
        BarcodeDialog.IsOpen = false;
    }

    private void ShowBarcodeError(string message)
    {
        BarcodeStatus.Text = message;
        BarcodeStatus.IsVisible = true;
    }

    private async void OnHistoryAllClicked(object? sender, EventArgs args)
    {
        HistoryDialog.IsOpen = false;
        await NavigateSalesTabAsync("/multisales/all");
    }

    private async void OnHistoryApplyClicked(object? sender, EventArgs args)
    {
        HistoryDialog.IsOpen = false;
        var from = HistoryFromDate.Date.GetValueOrDefault().Date;
        var to = HistoryToDate.Date.GetValueOrDefault().Date;
        if (from != to)
        {
            if (from > to)
            {
                (from, to) = (to, from);
            }
            await NavigateSalesTabAsync($"/multisales/{from:yyyy-MM-dd}_to_{to:yyyy-MM-dd}");
        }
        else
        {
            await NavigateSalesTabAsync($"/multisales/{HistoryDate.Date.GetValueOrDefault():yyyy-MM-dd}");
        }
    }

    private async void OnPrintReceiptClicked(object? sender, EventArgs args)
    {
        try
        {
            await ReceiptPreview.EvaluateJavaScriptAsync("window.print()");
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            ReceiptPrintStatus.Text = $"The system print dialog could not be opened: {exception.Message}";
            ReceiptPrintStatus.IsVisible = true;
        }
    }

    private void OnReceiptDoneClicked(object? sender, EventArgs args) => ReceiptDialog.IsOpen = false;

    private void PrintReceipt()
    {
        if (_orderItems.Count == 0)
        {
            SetOrderStatus("Add products to the sales list before printing.", true);
            return;
        }
        var cash = GetPaymentMethod() == "pos" ? 0 : ParseNumber(_cashPaid?.Text);
        var pos = GetPaymentMethod() == "cash" ? 0 : ParseNumber(_posPaid?.Text);
        ReceiptPrintStatus.IsVisible = false;
        ReceiptPrintButton.IsEnabled = false;
        ReceiptPreview.Source = new HtmlWebViewSource
        {
            Html = BuildReceiptHtml(
                _savedReceiptNumber ?? $"FM-{DateTimeOffset.Now:yyyyMMddHHmmssfff}",
                _customerAutocomplete?.Input.Text ?? string.Empty,
                (_saleDate?.Date ?? DateTime.Today).ToString("MMM d, yyyy", CultureInfo.InvariantCulture),
                _orderItems,
                cash,
                pos,
                Math.Max(0, cash + pos - OrderTotal),
                OrderTotal)
        };
        ReceiptDialog.IsOpen = true;
    }

    private static string BuildReceiptHtml(
        string receiptNumber,
        string customerName,
        string date,
        IReadOnlyList<SalesOrderLine> rows,
        double cashPaid,
        double posPayment,
        double change,
        double total)
    {
        static string Encode(string value) => System.Net.WebUtility.HtmlEncode(value);
        static string Money(double value) => $"₦{value.ToString("N2", CultureInfo.GetCultureInfo("en-NG"))}";
        var rowMarkup = new StringBuilder();
        foreach (var row in rows)
        {
            rowMarkup.Append("<tr><td>").Append(Encode(row.ProductName))
                .Append("<small>").Append(row.Quantity.ToString(CultureInfo.InvariantCulture)).Append(" pcs</small></td><td>")
                .Append(Money(row.UnitPrice)).Append("</td><td>").Append(Money(row.Total)).Append("</td></tr>");
        }
        var customerMarkup = string.IsNullOrWhiteSpace(customerName)
            ? string.Empty
            : $"<div class=\"customer\">Customer: {Encode(customerName.Trim())}</div>";
        var balance = Math.Max(0, total - cashPaid - posPayment + change);
        return $$$"""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>{{{Encode(AppEnvironment.Name)}}} receipt</title>
            <style>
            *{box-sizing:border-box}body{margin:0;background:{{{TailwindScale.ThemeHex("ThemeMutedLight")}}};color:{{{TailwindScale.ThemeHex("ThemeForegroundLight")}}};font:13px/1.45 Arial,sans-serif}
            article{width:80mm;max-width:100%;margin:10px auto;padding:4mm;background:{{{TailwindScale.ThemeHex("ThemeSurfaceLight")}}};border:1px solid {{{TailwindScale.ThemeHex("ThemeBorderLight")}}}}
            header{padding-bottom:7px;border-bottom:1px dashed {{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}}}
            .brand{display:flex;align-items:center;justify-content:center;gap:3mm}
            .brand img{display:block;width:9mm;height:9mm;object-fit:contain}
            .brand-name{font-size:13px;font-weight:700;color:{{{TailwindScale.ThemeHex("ThemeAccentLight")}}}}
            .meta{display:flex;justify-content:space-between;margin:8px 0;font-size:10px}
            .customer{margin:7px 0;padding:4px 6px;background:{{{TailwindScale.ThemeHex("ThemeFeatureTileLight")}}};border-radius:5px;font-size:9px;font-weight:600;overflow-wrap:anywhere}
            table{width:100%;margin-top:8px;border-collapse:collapse;font-size:10px}
            th,td{padding:5px 2px;border-bottom:1px solid {{{TailwindScale.ThemeHex("ThemeBorderLight")}}};text-align:left}th:last-child,td:last-child{text-align:right}
            small{display:block;color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}}}.total{display:flex;justify-content:space-between;margin-top:8px;font-size:14px;font-weight:bold}
            footer{margin-top:10px;padding-top:7px;border-top:1px dashed {{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};text-align:center;color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};font-size:8px}
            footer p{margin:2px 0}
            @page{size:80mm auto;margin:0}@media print{body{background:{{{TailwindScale.ThemeHex("ThemeBackgroundLight")}}}}.receipt{margin:0;border:0}}
            </style></head><body><article class="receipt">
            <header><div class="brand"><img src="{{{Encode(AppEnvironment.LogoUrl)}}}" alt="">
            <strong class="brand-name">{{{Encode(AppEnvironment.Name)}}}</strong></div></header>
            <div class="meta"><span>Receipt {{{Encode(receiptNumber)}}}</span><span>{{{Encode(date)}}}</span></div>
            {{{customerMarkup}}}
            <table><thead><tr><th>Product</th><th>Price</th><th>Total</th></tr></thead><tbody>{{{rowMarkup}}}</tbody></table>
            <div class="total"><span>Total</span><span>{{{Money(total)}}}</span></div>
            <p>Cash: {{{Money(cashPaid)}}} · POS: {{{Money(posPayment)}}}</p>
            <p>Change: {{{Money(change)}}} · Balance due: {{{Money(balance)}}}</p>
            <footer><p>{{{Encode(AppEnvironment.PharmacyAddress)}}}</p>
            <p>{{{Encode(AppEnvironment.SupportPhoneDisplay)}}} · {{{Encode(AppEnvironment.SecondarySupportPhoneDisplay)}}}</p>
            <p>{{{Encode(AppEnvironment.DisplayDomain)}}}</p>
            <p>Thank you for patronizing {{{Encode(AppEnvironment.Name)}}}.</p></footer>
            </article></body></html>
            """;
    }

    private (double SalePrice, double? CostPrice) GetProductPrices(string productName)
    {
        _stockPricing.TryGetValue(productName.Trim(), out var pricing);
        var salePrice = pricing?.PcsSalesPrice ?? pricing?.PackSalesPrice ?? pricing?.CartonSalesPrice
            ?? (_catalogPrices.TryGetValue(productName, out var productPrice) ? productPrice : 0);
        return (salePrice, pricing?.CostPrice);
    }

    private int GetSelectedQuantity() =>
        int.TryParse(_quantityEntry?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? Math.Max(1, value)
            : 1;

    private void NormalizeQuantity()
    {
        if (_quantityEntry is not null)
            _quantityEntry.Text = GetSelectedQuantity().ToString(CultureInfo.InvariantCulture);
    }

    private Task AdjustQuantity(int delta)
    {
        if (_quantityEntry is not null)
            _quantityEntry.Text = Math.Max(1, GetSelectedQuantity() + delta).ToString(CultureInfo.InvariantCulture);
        return Task.CompletedTask;
    }

    private double OrderTotal => _orderItems.Sum(item => item.Total);

    private string GetPaymentMethod() => _paymentMethod?.SelectedIndex switch
    {
        1 => "pos",
        2 => "cash&pos",
        _ => "cash"
    };

    private void SetHeading(string title, string subtitle)
    {
        WorkspaceTitle.Text = title;
        WorkspaceSubtitle.Text = subtitle;
        WorkspaceTitle.IsVisible = !string.IsNullOrWhiteSpace(title);
        WorkspaceSubtitle.IsVisible = !string.IsNullOrWhiteSpace(subtitle);
    }

    private void AddStatus(string text, bool isError = false)
    {
        var label = CreateLabel(text, 13, false, isError);
        Workspace.Children.Add(label);
    }

    private static Border CreateCard(View content)
    {
        var border = new Border
        {
            Padding = 18,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Content = content
        };
        border.SetAppThemeColor(
            Border.BackgroundColorProperty,
            (Color)Application.Current!.Resources["ThemeSurfaceLight"],
            (Color)Application.Current.Resources["ThemeSurfaceDark"]);
        var borderStroke = new SolidColorBrush();
        borderStroke.SetAppThemeColor(
            SolidColorBrush.ColorProperty,
            (Color)Application.Current!.Resources["ThemeBorderLight"],
            (Color)Application.Current.Resources["ThemeBorderDark"]);
        border.Stroke = borderStroke;
        border.Shadow = new Shadow
        {
            Brush = new SolidColorBrush(TailwindScale.ThemeColor("ThemeShadowLight", "ThemeShadowDark", Colors.Transparent)),
            Radius = 10,
            Offset = new Point(0, 4),
            Opacity = 1
        };
        EEE.Components.UI.TailwindStyle.SetClasses(
            border,
            "rounded-2xl border border-accent/20 bg-gradient-to-br from-background/5 via-accent/10 to-accent-secondary/20 shadow-md shadow-accent/20");
        return border;
    }

    private static Label CreateLabel(string text, double size = 14, bool bold = false, bool isError = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            LineBreakMode = LineBreakMode.WordWrap
        };
        label.SetAppThemeColor(
            Label.TextColorProperty,
            (Color)Application.Current!.Resources[isError ? "ThemeDestructiveLight" : "ThemeForegroundLight"],
            (Color)Application.Current.Resources[isError ? "ThemeDestructiveDark" : "ThemeForegroundDark"]);
        return label;
    }

    private static Entry CreateEntry(string placeholder, Keyboard keyboard)
    {
        var entry = new Entry
        {
            Placeholder = placeholder,
            Keyboard = keyboard,
            HeightRequest = 42
        };
        entry.SetAppThemeColor(
            Entry.TextColorProperty,
            (Color)Application.Current!.Resources["ThemeForegroundLight"],
            (Color)Application.Current.Resources["ThemeForegroundDark"]);
        entry.SetAppThemeColor(
            Entry.PlaceholderColorProperty,
            (Color)Application.Current.Resources["ThemeMutedForegroundLight"],
            (Color)Application.Current.Resources["ThemeMutedForegroundDark"]);
        entry.SetAppThemeColor(
            Entry.BackgroundColorProperty,
            (Color)Application.Current.Resources["ThemeBackgroundLight"],
            (Color)Application.Current.Resources["ThemeBackgroundDark"]);
        return entry;
    }

    private static Button CreateActionButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[outline ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            Padding = new Thickness(12, 8),
            Margin = new Thickness(0, 0, 8, 0),
            MinimumHeightRequest = 40
        };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }

    private static VerticalStackLayout CreateFormField(string label, View field)
    {
        return new VerticalStackLayout
        {
            Spacing = 4,
            WidthRequest = 210,
            Margin = new Thickness(0, 0, 10, 8),
            Children = { CreateLabel(label, 12, true), field }
        };
    }

    private static Grid CreateReceiptTableRow(IReadOnlyList<string> values, bool isHeader = false)
    {
        var grid = new Grid
        {
            WidthRequest = ReceiptTableWidth,
            ColumnDefinitions =
            [
                new ColumnDefinition(44),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(60),
                new ColumnDefinition(125),
                new ColumnDefinition(125),
                new ColumnDefinition(54)
            ]
        };
        for (var index = 0; index < values.Count; index++)
        {
            var label = CreateLabel(values[index], isHeader ? 12 : 13, isHeader || values[index] == "Grand total");
            label.VerticalTextAlignment = TextAlignment.Center;
            label.HorizontalTextAlignment = index is 0 or 2 or 5 ? TextAlignment.Center : index > 2 ? TextAlignment.End : TextAlignment.Start;
            var cell = new Border
            {
                Padding = new Thickness(6, 8),
                StrokeThickness = 0.5,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 0 },
                Content = label
            };
            cell.SetAppThemeColor(
                Border.BackgroundColorProperty,
                (Color)Application.Current!.Resources[isHeader ? "ThemeSecondaryLight" : "ThemeSurfaceLight"],
                (Color)Application.Current.Resources[isHeader ? "ThemeSecondaryDark" : "ThemeSurfaceDark"]);
            var cellStroke = new SolidColorBrush();
            cellStroke.SetAppThemeColor(
                SolidColorBrush.ColorProperty,
                (Color)Application.Current!.Resources["ThemeBorderLight"],
                (Color)Application.Current.Resources["ThemeBorderDark"]);
            cell.Stroke = cellStroke;
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static string FormatMoney(double value) =>
        $"₦{value.ToString("N2", CultureInfo.GetCultureInfo("en-NG"))}";

    private static double ParseNumber(string? value) =>
        double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number) && number >= 0
                ? number
                : 0;

    private sealed class SalesCatalogProduct
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public double Price { get; set; }
        public string? Barcode { get; set; }
    }

    private sealed class SalesAvailabilityItem
    {
        public string ProductName { get; set; } = string.Empty;
        public double AvailablePieces { get; set; }
    }

    private sealed class SalesSaveResult
    {
        public string Id { get; set; } = string.Empty;
    }

    private sealed class SalesOrderLine(string productName, int quantity, double unitPrice, double? costPrice)
    {
        public string ProductName { get; } = productName;
        public int Quantity { get; set; } = quantity;
        public double UnitPrice { get; } = unitPrice;
        public double? CostPrice { get; } = costPrice;
        public double Total => Quantity * UnitPrice;
    }
}
