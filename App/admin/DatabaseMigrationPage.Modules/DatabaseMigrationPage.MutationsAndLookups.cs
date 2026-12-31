using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Maui.ApplicationModel;
using EEE.Components.Utility;
using Microsoft.Maui.Storage;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class DatabaseMigrationPage
{

    private async Task SaveQualityProductAsync(MigrationItem item, string? imageUrl, string? priceText)
    {
        var body = new Dictionary<string, object?>
        {
            ["action"] = "update-quality-product",
            ["productId"] = item.Id,
            ["imageUrl"] = imageUrl ?? string.Empty
        };
        if (!string.IsNullOrWhiteSpace(priceText))
        {
            if (!double.TryParse(priceText, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
            {
                SetStatus("Enter a non-negative price.", error: true);
                return;
            }
            body["price"] = price;
        }
        await PostActionAsync(body, $"{item.DisplayName} updated.", refresh: true);
    }

    private async Task ImportSelectedAsync()
    {
        if (_selectedIds.Count == 0)
        {
            SetStatus("Select at least one item.", error: true);
            return;
        }
        var (action, idKey) = _section switch
        {
            "products" => ("import-products", "sourceProductIds"),
            "categories" => ("import-categories", "sourceCategoryIds"),
            "doYouKnow" => ("import-do-you-knows", "sourceDoYouKnowIds"),
            "packs" => ("import-packs", "sourcePackIds"),
            _ => (string.Empty, string.Empty)
        };
        var body = new Dictionary<string, object?>
        {
            ["action"] = action,
            [idKey] = _selectedIds.ToArray()
        };
        if (_section == "products")
            AddTransferOptions(body);
        SetBusy(true);
        try
        {
            var result = await PostJsonAsync(body);
            var imported = GetCount(result, "imported");
            var skipped = GetCount(result, "skipped");
            var message = $"Imported {imported}; skipped {skipped}.";
            if (TryGetStrings(result, "errors", out var errors) && errors.Length > 0)
                message += $" {string.Join(" ", errors.Take(3))}";
            _selectedIds.Clear();
            SetStatus(message, error: TryGetStrings(result, "errors", out errors) && errors.Length > 0);
            await LoadRecordsAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Import failed: {exception.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task SubmitProductLinksAsync()
    {
        if (_selectedLinks.Count == 0)
        {
            SetStatus("Choose a legacy match for at least one product first.", error: true);
            return;
        }
        var links = _selectedLinks.Select(pair => new { targetProductId = pair.Key, sourceProductId = pair.Value }).ToArray();
        var body = new Dictionary<string, object?>
        {
            ["action"] = "link-products",
            ["links"] = links
        };
        AddTransferOptions(body);
        SetBusy(true);
        try
        {
            var result = await PostJsonAsync(body);
            var linked = GetCount(result, "linked");
            var errorsExist = TryGetProperty(result, "errors", out var errorsElement) && errorsElement.ValueKind == JsonValueKind.Array && errorsElement.GetArrayLength() > 0;
            _selectedLinks.Clear();
            SetStatus(errorsExist
                ? $"Linked {linked}; some products could not be linked: {string.Join(" ", ReadErrorMessages(errorsElement).Take(3))}"
                : $"Linked {linked} product(s).", error: errorsExist);
            await LoadRecordsAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Product linkage failed: {exception.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task PostActionAsync(Dictionary<string, object?> body, string successMessage, bool refresh)
    {
        SetBusy(true);
        try
        {
            var result = await PostJsonAsync(body);
            if (TryGetProperty(result, "success", out var success) && success.ValueKind == JsonValueKind.False)
                throw new InvalidOperationException("The server did not complete the requested update.");
            SetStatus(successMessage);
            if (refresh)
                await LoadRecordsAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Update failed: {exception.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task<JsonElement> PostJsonAsync(object body)
    {
        using var response = await UtilityApi.SendAsync(
            HttpMethod.Post,
            UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/admin/database-migration"),
            body,
            useLocalData: false);
        return await UtilityApi.ReadJsonAsync<JsonElement>(response.Content, JsonOptions);
    }

    private void AddTransferOptions(IDictionary<string, object?> body)
    {
        foreach (var option in _transferOptions)
            body[option.Key] = option.Value;
    }

    private async Task LoadLookupsAsync()
    {
        using var response = await UtilityApi.SendAsync(
            HttpMethod.Get,
            UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/admin/database-migration?section=lookups"),
            (object?)null,
            useLocalData: false,
            bypassCache: true);
        var payload = await UtilityApi.ReadJsonAsync<LookupResponse>(response.Content, JsonOptions);
        _categories = payload.Categories;
        _legacyCategories = payload.LegacyCategories;
    }

    private async Task LoadLookupsForFiltersAsync()
    {
        if (_lookupsLoaded || _lookupsLoading)
            return;
        _lookupsLoading = true;
        try
        {
            await LoadLookupsAsync();
            _lookupsLoaded = true;
            var categoryOptions = _section == "quality" ? _categories : _legacyCategories;
            if (_categoryPicker is not null && _section is "products" or "quality")
            {
                _categoryPicker.ItemsSource = categoryOptions.Select(item => item.Name).Prepend("All categories").ToList();
                var selectedIndex = categoryOptions.FindIndex(item => item.Id == _categoryId);
                _categoryPicker.SelectedIndex = selectedIndex + 1;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Could not load category filters: {exception.Message}", error: true);
        }
        finally
        {
            _lookupsLoading = false;
        }
    }

    private void UpdateSelectionCount()
    {
        if (_selectionCount is not null)
            _selectionCount.Text = _section == "linkage"
                ? $"{_selectedLinks.Count} product match(es) selected."
                : $"{_selectedIds.Count} selected.";
        if (_importButton is not null)
            _importButton.IsEnabled = _selectedIds.Count > 0 && !_busy;
    }
}
