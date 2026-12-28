using System.Collections.ObjectModel;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Maui.ApplicationModel;

namespace EEE.Components.Utility;

public partial class ProductImageManager : ContentView
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private CancellationTokenSource? _searchCancellation;
    private string _productId = string.Empty;
    private string _productName = string.Empty;

    public ProductImageManager()
    {
        InitializeComponent();
        LegacyResults.ItemsSource = Products;
        IsVisible = false;
        InputTransparent = true;
        LegacyImageDialog.Dismissed += (_, _) => HideLegacyDialog();
    }

    private ObservableCollection<LegacyProductImage> Products { get; } = [];

    public Task OpenForProductAsync(string productId, string productName)
    {
        if (string.IsNullOrWhiteSpace(productName))
        {
            ShowFailure("Product image unavailable", "Select a product before adding an image.");
            return Task.CompletedTask;
        }

        _productId = productId?.Trim() ?? string.Empty;
        _productName = productName;
        IsVisible = true;
        InputTransparent = false;
        ImageOptionsBackdrop.IsVisible = true;
        ImageSourceDropdown.IsOpen = true;
        return Task.CompletedTask;
    }

    private void OnSearchOldDatabaseClicked(object? sender, EventArgs args)
    {
        ImageSourceDropdown.IsOpen = false;
        ImageOptionsBackdrop.IsVisible = false;
        LegacySearchEntry.Text = string.Empty;
        LegacySearchStatus.IsVisible = false;
        Products.Clear();
        CopyLegacyProperties.IsChecked = false;
        LegacyImageDialog.IsOpen = true;
        LegacySearchEntry.Focus();
    }

    private async void OnTakeProductPhotoClicked(object? sender, EventArgs args)
    {
        ImageSourceDropdown.IsOpen = false;
        ImageOptionsBackdrop.IsVisible = false;
        IsVisible = false;
        InputTransparent = true;
        await CaptureAndSaveAsync();
    }

    private void OnCloseImageOptionsClicked(object? sender, EventArgs args)
    {
        ImageSourceDropdown.IsOpen = false;
        ImageOptionsBackdrop.IsVisible = false;
        IsVisible = false;
        InputTransparent = true;
    }

    private async void OnLegacySearchTextChanged(object? sender, TextChangedEventArgs args)
    {
        var query = args.NewTextValue?.Trim() ?? string.Empty;
        _searchCancellation?.Cancel();
        _searchCancellation?.Dispose();
        _searchCancellation = new CancellationTokenSource();
        var cancellationToken = _searchCancellation.Token;
        LegacySearchLoading.IsVisible = LegacySearchLoading.IsRunning = false;
        Products.Clear();
        LegacySearchStatus.IsVisible = false;

        if (query.Length < 2)
        {
            SetSearchStatus("Enter at least two letters to search.");
            return;
        }

        LegacySearchLoading.IsVisible = LegacySearchLoading.IsRunning = true;
        try
        {
            await Task.Delay(250, cancellationToken);
            var uri = UtilityApi.CreateUri(
                AppEnvironment.ApiBaseUrl,
                $"api/admin/database-migration?section=legacy-image-search&page=1&limit=20&q={Uri.EscapeDataString(query)}");
            using var response = await UtilityApi.SendAsync(
                HttpMethod.Get, uri, (object?)null, cancellationToken,
                useLocalData: false, bypassCache: true);
            var result = await UtilityApi.ReadJsonAsync<LegacyProductImageSearchResponse>(
                response.Content, JsonOptions, cancellationToken);
            foreach (var product in result.Products)
            {
                product.Images = product.Images.Where(image => !string.IsNullOrWhiteSpace(image)).ToArray();
                if (product.Images.Length > 0)
                    Products.Add(product);
            }

            SetSearchStatus(Products.Count == 0
                ? "No old-database products with images matched that name."
                : $"{Products.Count} of {result.Total:N0} matching product(s).");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetSearchStatus($"Old database search failed: {exception.Message}", isError: true);
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
                LegacySearchLoading.IsVisible = LegacySearchLoading.IsRunning = false;
        }
    }

    private async void OnAttachLegacyImageClicked(object? sender, EventArgs args)
    {
        if (sender is not Button { CommandParameter: LegacyProductImage source })
            return;

        LegacySearchLoading.IsVisible = LegacySearchLoading.IsRunning = true;
        try
        {
            if (string.IsNullOrWhiteSpace(_productId))
            {
                using var createResponse = await UtilityApi.SendAsync(
                    HttpMethod.Post,
                    UtilityApi.CreateUri(AppEnvironment.ApiBaseUrl, "api/inventory/stock/product-image"),
                    new { productName = _productName, createOnly = true },
                    useLocalData: false);
                var created = await UtilityApi.ReadJsonAsync<ProductImageUpdateResponse>(createResponse.Content, JsonOptions)
                    ?? throw new JsonException("The product service returned an empty response.");
                _productId = created.Product?.Id ?? string.Empty;
                if (string.IsNullOrWhiteSpace(_productId))
                    throw new JsonException("The product service did not return a product ID.");
            }

            using var response = await UtilityApi.SendAsync(
                HttpMethod.Post,
                UtilityApi.CreateUri(AppEnvironment.ApiBaseUrl, "api/admin/database-migration?section=legacy-image"),
                new
                {
                    productId = _productId,
                    sourceProductId = source.Id,
                    includeProperties = CopyLegacyProperties.IsChecked
                },
                useLocalData: false);
            var result = await UtilityApi.ReadJsonAsync<ProductImageUpdateResponse>(response.Content, JsonOptions)
                ?? throw new JsonException("The image service returned an empty response.");
            CompleteImageUpdate(result.Product?.Images);
            HideLegacyDialog();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetSearchStatus($"Could not attach this old image: {exception.Message}", isError: true);
        }
        finally
        {
            LegacySearchLoading.IsVisible = LegacySearchLoading.IsRunning = false;
        }
    }

    private void OnCloseLegacyDialogClicked(object? sender, EventArgs args) =>
        HideLegacyDialog();

    private void HideLegacyDialog()
    {
        LegacyImageDialog.IsOpen = false;
        ImageSourceDropdown.IsOpen = false;
        ImageOptionsBackdrop.IsVisible = false;
        IsVisible = false;
        InputTransparent = true;
    }

    private async Task CaptureAndSaveAsync()
    {
        try
        {
            var permission = await Permissions.CheckStatusAsync<Permissions.Camera>();
            if (permission != PermissionStatus.Granted)
                permission = await Permissions.RequestAsync<Permissions.Camera>();
            if (permission != PermissionStatus.Granted)
                throw new PermissionException("Camera permission is required to take a product photo.");
            if (!MediaPicker.Default.IsCaptureSupported)
                throw new FeatureNotSupportedException("This device does not provide a supported camera.");

            var photo = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions
            {
                Title = $"Product image · {_productName}"
            });
            if (photo is null)
                return;

            using var response = string.IsNullOrWhiteSpace(_productId)
                ? await UtilityApi.SendFileAsync(
                    HttpMethod.Post,
                    UtilityApi.CreateUri(AppEnvironment.ApiBaseUrl, "api/inventory/stock/product-image"),
                    photo,
                    new Dictionary<string, string> { ["productName"] = _productName })
                : await UtilityApi.SendFileAsync(
                    HttpMethod.Put,
                    UtilityApi.CreateUri(AppEnvironment.ApiBaseUrl, "api/inventory/products/image"),
                    photo,
                    new Dictionary<string, string> { ["productId"] = _productId });
            var result = await UtilityApi.ReadJsonAsync<ProductImageUpdateResponse>(response.Content, JsonOptions)
                ?? throw new JsonException("The image service returned an empty response.");
            _productId = result.Product?.Id ?? _productId;
            CompleteImageUpdate(result.Product?.Images);
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or PermissionException
                                          or HttpRequestException or InvalidOperationException or JsonException
                                          or IOException or TaskCanceledException)
        {
            ShowFailure("Product photo could not be saved", exception.Message);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CompleteImageUpdate(string[]? images)
    {
        if (images?.Any(value => !string.IsNullOrWhiteSpace(value)) != true)
            throw new JsonException("The image service did not return a saved product image.");

        AppShell.Current?.SharedLayout.ShowNotification("Product image saved", _productName);
    }

    private void SetSearchStatus(string message, bool isError = false)
    {
        LegacySearchStatus.Text = message;
        LegacySearchStatus.TextColor = isError ? Colors.IndianRed : Colors.Gray;
        LegacySearchStatus.IsVisible = true;
    }

    private static void ShowFailure(string title, string message) =>
        AppShell.Current?.SharedLayout.ShowNotification(title, message);

    private sealed class ProductImageUpdateResponse
    {
        public UpdatedProduct? Product { get; set; }
    }

    private sealed class LegacyProductImageSearchResponse
    {
        public List<LegacyProductImage> Products { get; set; } = [];
        public int Total { get; set; }
    }

    private sealed class UpdatedProduct
    {
        public string Id { get; set; } = string.Empty;
        public string[] Images { get; set; } = [];
    }

    private sealed class LegacyProductImage
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string[] Images { get; set; } = [];
        public string? Description { get; set; }
        public string ImageUrl => Images.FirstOrDefault(image => !string.IsNullOrWhiteSpace(image)) ?? string.Empty;
    }
}
