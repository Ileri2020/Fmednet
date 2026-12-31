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

public partial class SalesPage
{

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
            FontSize = EEE.Components.UI.TailwindScale.Text("lg"),
            CornerRadius = 6,
            MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44),
            WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44),
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44),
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
}
