using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Input;
using EEE.Components.Utility;
using EEE.Components.UI;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp;

public partial class RootLayout
{

    private void OnProductQuickViewRequested(object? sender, DiscoveryProduct product) =>
        ShowProductQuickView(product);

    internal void ShowProductQuickView(DiscoveryProduct product) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            QuickViewProduct = product;
            QuickViewPriceFeedback.Reset();
            IsProductQuickViewOpen = true;
        });

    private async void OnProductOpenRequested(object? sender, DiscoveryProduct product)
    {
        if (string.IsNullOrWhiteSpace(product.Id))
            return;
        IsProductQuickViewOpen = false;
        await NavigateToAsync($"/products/{Uri.EscapeDataString(product.Id)}");
    }

    private async Task OpenQuickViewProductAsync()
    {
        var productId = QuickViewProduct?.Id;
        if (string.IsNullOrWhiteSpace(productId))
            return;
        IsProductQuickViewOpen = false;
        await NavigateToAsync($"/products/{Uri.EscapeDataString(productId)}");
    }

    private async Task AddQuickViewProductAsync()
    {
        var product = QuickViewProduct;
        if (product is null || !CanOrderQuickViewProduct)
            return;
        if (IsControlledProduct(product))
        {
            var message = Uri.EscapeDataString(
                $"Hello, I'd like to consult on the controlled medicine: {product.Name}. Please guide me on how to proceed.");
            try
            {
                await Launcher.Default.OpenAsync($"{AppEnvironment.WhatsAppUrl}?text={message}");
            }
            catch (Exception exception) when (exception is FeatureNotSupportedException or UriFormatException or InvalidOperationException)
            {
                ShowNotification("Contact unavailable", exception.Message);
            }
            return;
        }
        CommerceCartState.Shared?.Add(product);
        IsProductQuickViewOpen = false;
        ShowNotification("Added to cart", product.Name);
    }

    private static bool IsControlledProduct(DiscoveryProduct? product) =>
        string.Equals(product?.RegulatoryClassification, "Controlled Medicine", StringComparison.OrdinalIgnoreCase)
        || string.Equals(product?.RegulatoryClassification, "controlled", StringComparison.OrdinalIgnoreCase);

    private void OnProductEditRequested(ProductCard card)
    {
        if (!IsAdminUser || card.Product is null)
            return;

        _editingProductCard = card;
        _editingProductApiBaseUrl = card.ApiBaseUrl;
        EditProductName = card.Product.Name;
        EditProductDescription = card.Product.Description ?? string.Empty;
        EditProductPrice = card.Product.Price.ToString(CultureInfo.InvariantCulture);
        IsProductEditOpen = true;
    }

    private bool CanSaveProductEdit() =>
        IsAdminUser && _editingProductCard?.Product is not null && !IsSavingProductEdit;

    private async Task SaveProductEditAsync()
    {
        var product = _editingProductCard?.Product;
        if (!IsAdminUser || product is null || IsSavingProductEdit)
            return;
        if (string.IsNullOrWhiteSpace(_editingProductApiBaseUrl))
        {
            ShowNotification("Product update failed", "The API address is not configured.");
            return;
        }
        if (string.IsNullOrWhiteSpace(EditProductName))
        {
            ShowNotification("Product update failed", "Product name is required.");
            return;
        }
        if (!double.TryParse(EditProductPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
        {
            ShowNotification("Product update failed", "Enter a valid product price.");
            return;
        }

        IsSavingProductEdit = true;
        (SaveProductEditCommand as Command)?.ChangeCanExecute();
        try
        {
            using var response = await UtilityApi.SendAsync(
                HttpMethod.Put,
                UtilityApi.CreateUri(_editingProductApiBaseUrl, $"api/dbhandler?model=product&id={Uri.EscapeDataString(product.Id)}"),
                new
                {
                    name = EditProductName.Trim(),
                    description = EditProductDescription,
                    price
                });
            product.Name = EditProductName.Trim();
            product.Description = EditProductDescription;
            product.Price = price;
            _editingProductCard?.RefreshProductDisplay();
            IsProductEditOpen = false;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            ShowNotification("Product update failed", exception.Message);
        }
        finally
        {
            IsSavingProductEdit = false;
            (SaveProductEditCommand as Command)?.ChangeCanExecute();
        }
    }
}
