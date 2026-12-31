using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using AutocompleteEntry = EEE.Components.UI.AutocompleteEntry;
using AppButton = EEE.Components.UI.Button;
using AppDropdownMenu = EEE.Components.UI.DropdownMenu;
using AppButtonSize = EEE.Components.UI.ButtonSize;
using AppButtonVariant = EEE.Components.UI.ButtonVariant;
using TailwindScale = EEE.Components.UI.TailwindScale;
using AppFlexLayout = EEE.Components.UI.TailwindFlexLayout;
using AppFlexItems = EEE.Components.UI.TailwindItems;
using AppFlexJustify = EEE.Components.UI.TailwindJustify;

namespace EEE.ClientApp.Pages;

public partial class CountPage
{

    private async Task LoadIndividualBarcodeMapAsync(int renderVersion)
    {
        try
        {
            var barcodeProducts = InventoryApi.IsOfflineInventoryMode
                ? await InventoryApi.GetOfflineCachedOrDefaultAsync<List<CountBarcodeProduct>>(
                    PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true") ?? []
                : await InventoryApi.GetAsync<List<CountBarcodeProduct>>(
                    PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true");
            if (renderVersion == _multiCountRenderVersion && _activeCountMode == "individual")
                BuildIndividualBarcodeMap(barcodeProducts);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion == _multiCountRenderVersion && _activeCountMode == "individual")
                AddLabel($"Barcode catalog unavailable: {exception.Message}", error: true);
        }
    }

    private void RebindIndividualDraftProducts()
    {
        var productsByName = _individualProducts
            .GroupBy(product => product.ProductName.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        _individualDraftLines.RemoveAll(line => !productsByName.ContainsKey(line.Product.ProductName));
        foreach (var line in _individualDraftLines)
            line.Product = productsByName[line.Product.ProductName];
        if (_selectedIndividualProduct is not null)
            _selectedIndividualProduct = productsByName.TryGetValue(_selectedIndividualProduct.ProductName, out var product)
                ? product
                : null;
    }

    private void BuildIndividualBarcodeMap(IEnumerable<CountBarcodeProduct> products)
    {
        _individualBarcodeProducts.Clear();
        foreach (var product in products)
        {
            var name = product.Name.Trim();
            var barcode = product.Barcode?.Trim();
            if (name.Length == 0 || string.IsNullOrWhiteSpace(barcode))
                continue;
            if (!_individualBarcodeProducts.TryGetValue(barcode, out var names))
                _individualBarcodeProducts[barcode] = names = [];
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                names.Add(name);
        }
    }

    private string FormatSavedTableOption(StockCountHistorySummary summary)
    {
        var name = summary.Note?.Trim() ?? "Saved table";
        return $"{name} · {summary.Date.ToLocalTime():MMM d, yyyy} · {summary.Count?.Lines ?? 0} products";
    }

    private async Task LoadCountTableTemplateAsync(StockCountHistorySummary summary)
    {
        try
        {
            _isLoadingCountTemplate = true;
            var template = await InventoryApi.GetAsync<StockCountSession>(
                PageLayout.ApiBaseUrl, $"api/inventory/count/range?id={Uri.EscapeDataString(summary.Id)}");
            _individualDraftLines.Clear();
            foreach (var line in template.Lines
                .OrderBy(item => item.CountOrder ?? int.MaxValue)
                .ThenBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase))
            {
                var product = _individualProducts.FirstOrDefault(item =>
                    string.Equals(item.ProductName, line.ProductName, StringComparison.OrdinalIgnoreCase));
                if (product is not null && !_individualDraftLines.Any(item =>
                    string.Equals(item.Product.ProductName, product.ProductName, StringComparison.OrdinalIgnoreCase)))
                    _individualDraftLines.Add(new IndividualCountDraft(product, null));
            }
            _individualTableNameValue = template.Note?.Trim() ?? string.Empty;
            if (_individualTableNameEntry is not null)
                _individualTableNameEntry.Text = _individualTableNameValue;
            _editingIndividualLine = null;
            _individualCardHasUncommittedChanges = false;
            ResetSelectedQuantity();
            _selectedIndividualProduct = _individualDraftLines.FirstOrDefault()?.Product;
            if (_selectedIndividualProduct is not null)
                _editingIndividualLine = _individualDraftLines[0];
            RenderIndividualLines();
            RenderIndividualSelectedCard();
            RefreshIndividualSaveButton();
            if (_tableTemplateDropdown is not null)
                _tableTemplateDropdown.IsOpen = false;
            if (_individualDraftLines.Count == 0)
                await DisplayAlertAsync("Saved table", "None of this table's products are available for the selected count date.", "OK");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to load saved table", exception.Message, "OK");
        }
        finally
        {
            _isLoadingCountTemplate = false;
        }
    }

    private async Task OpenCountBarcodeDialogAsync()
    {
        if (_individualBarcodeProducts.Count == 0)
        {
            await DisplayAlertAsync("Barcode unavailable", "No barcode catalog is available. You can still select a product by typing its name.", "OK");
            return;
        }
        CountBarcodeInput.Text = string.Empty;
        CountBarcodeStatus.Text = string.Empty;
        CountBarcodeStatus.IsVisible = false;
        CountBarcodeDialog.IsOpen = true;
        await Task.Delay(100);
        CountBarcodeInput.Focus();
    }

    private void OnCountBarcodeCompleted(object? sender, EventArgs args) => FindCountBarcodeProduct();

    private void OnCountBarcodeFindClicked(object? sender, EventArgs args) => FindCountBarcodeProduct();

    private void OnCountBarcodeCancelClicked(object? sender, EventArgs args) => CountBarcodeDialog.IsOpen = false;

    private void FindCountBarcodeProduct()
    {
        var barcode = CountBarcodeInput.Text?.Trim() ?? string.Empty;
        if (barcode.Length == 0)
        {
            ShowCountBarcodeError("Scan or enter a product barcode first.");
            return;
        }
        if (!_individualBarcodeProducts.TryGetValue(barcode, out var matches) || matches.Count == 0)
        {
            ShowCountBarcodeError("No database product matches this barcode.");
            return;
        }
        var countable = matches.Where(name => _individualProducts.Any(product =>
            string.Equals(product.ProductName, name, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (countable.Length != 1)
        {
            ShowCountBarcodeError(countable.Length == 0
                ? "This product is not available in the stock-count catalog."
                : "This barcode matches multiple products. Search by product name instead.");
            return;
        }
        SelectIndividualProduct(countable[0]);
        CountBarcodeDialog.IsOpen = false;
    }

    private void ShowCountBarcodeError(string message)
    {
        CountBarcodeStatus.Text = message;
        CountBarcodeStatus.IsVisible = true;
    }
}
