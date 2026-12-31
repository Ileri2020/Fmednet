using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using AppButton = EEE.Components.UI.Button;
using AppButtonSize = EEE.Components.UI.ButtonSize;
using AppButtonVariant = EEE.Components.UI.ButtonVariant;
using AutocompleteEntry = EEE.Components.UI.AutocompleteEntry;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage
{

    private async Task LoadIndividualStockReferenceDataInBackgroundAsync(int renderVersion)
    {
        try
        {
            await LoadIndividualStockReferenceDataAsync(renderVersion);
            if (renderVersion != _renderVersion)
                return;
            _individualStockCompanyAutocomplete?.SetSuggestions(_stockCompanies.Select(company => company.CompanyName));
            _individualStockSearch?.SetSuggestions(_stockProductNames);
            if (_individualStockEntry is not null)
                RenderIndividualStockSelectedCard();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion == _renderVersion)
                AddMessage($"Stock products, pricing, or supplier suggestions could not be loaded: {exception.Message}", true);
        }
    }

    private async Task LoadIndividualStockReferenceDataAsync(int renderVersion)
    {
        var productsTask = InventoryApi.GetAsync<List<StockBarcodeProduct>>(
            PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true");
        var availabilityTask = InventoryApi.GetAsync<List<InventoryProductAvailability>>(
            PageLayout.ApiBaseUrl, "api/inventory/products/availability");
        var pricingTask = InventoryApi.GetAsync<List<InventoryStockPrice>>(
            PageLayout.ApiBaseUrl, "api/inventory/stock");
        var companiesTask = InventoryApi.GetAsync<List<InventoryCompany>>(
            PageLayout.ApiBaseUrl, "api/inventory/companies");
        var shelvesTask = InventoryApi.GetAsync<List<InventoryShelf>>(
            PageLayout.ApiBaseUrl, "api/inventory/shelves");
        await Task.WhenAll(productsTask, availabilityTask, pricingTask, companiesTask, shelvesTask);
        if (renderVersion != _renderVersion)
            return;

        var products = await productsTask;
        _individualStockProductIds.Clear();
        foreach (var product in products.Where(product =>
                     !string.IsNullOrWhiteSpace(product.Id) && !string.IsNullOrWhiteSpace(product.Name)))
            _individualStockProductIds[product.Name!.Trim()] = product.Id!;
        _stockProductNames = products
            .Select(product => product.Name?.Trim() ?? string.Empty)
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _individualStockAvailability.Clear();
        _individualStockAvailability.AddRange(await availabilityTask);
        _stockPricing.Clear();
        foreach (var pricing in await pricingTask)
            if (!string.IsNullOrWhiteSpace(pricing.ProductName))
                _stockPricing[pricing.ProductName.Trim()] = pricing;
        _stockCompanies = await companiesTask;
        _individualStockShelves.Clear();
        _individualStockShelves.AddRange(await shelvesTask);
        BuildIndividualStockBarcodeMap(products);
    }

    private void BuildIndividualStockBarcodeMap(IEnumerable<StockBarcodeProduct> products)
    {
        _individualStockBarcodes.Clear();
        foreach (var product in products)
        {
            var name = product.Name?.Trim() ?? string.Empty;
            var barcode = product.Barcode?.Trim();
            if (name.Length == 0 || string.IsNullOrWhiteSpace(barcode))
                continue;
            if (!_individualStockBarcodes.TryGetValue(barcode, out var names))
                _individualStockBarcodes[barcode] = names = [];
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                names.Add(name);
        }
    }

    private void SelectIndividualStockProduct(string productName)
    {
        var catalogName = _stockProductNames.FirstOrDefault(name =>
            string.Equals(name, productName, StringComparison.OrdinalIgnoreCase));
        if (catalogName is null)
            return;

        _editingIndividualStockLine = _individualStockDrafts.FirstOrDefault(line =>
            string.Equals(line.ProductName, catalogName, StringComparison.OrdinalIgnoreCase));
        _individualStockEntry = _editingIndividualStockLine?.Copy() ?? CreateIndividualStockDraft(catalogName);
        if (_individualStockSearch is not null)
        {
            _isUpdatingIndividualStockSearch = true;
            _individualStockSearch.Input.Text = string.Empty;
            _individualStockSearch.DismissOptions();
            _isUpdatingIndividualStockSearch = false;
        }
        RenderIndividualStockSelectedCard();
    }

    private IndividualStockDraft CreateIndividualStockDraft(string productName)
    {
        _stockPricing.TryGetValue(productName, out var pricing);
        var availability = FindIndividualStockAvailability(productName);
        return new IndividualStockDraft
        {
            ProductName = productName,
            PacksPerCarton = NumberText(pricing?.PacksPerCarton ?? availability?.PacksPerCarton),
            PiecesPerPack = NumberText(pricing?.PcsCount ?? availability?.PiecesPerPack),
            UnitCostPrice = NumberText(pricing?.PcsCostPrice),
            IsUnitCostManual = pricing?.PcsCostPrice is > 0,
            RetailPiecesPrice = NumberText(pricing?.PcsSalesPrice),
            RetailPackPrice = NumberText(pricing?.PackSalesPrice),
            RetailCartonPrice = NumberText(pricing?.CartonSalesPrice),
            WholesalePiecesPrice = NumberText(pricing?.WholesalePcsSalesPrice),
            WholesalePackPrice = NumberText(pricing?.WholesalePackSalesPrice),
            WholesaleCartonPrice = NumberText(pricing?.WholesaleCartonSalesPrice)
        };
    }
}
