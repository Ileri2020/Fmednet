using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using EEE.Components.Utility;

namespace EEE.ClientApp.Pages;

internal static class InventoryApi
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string PendingSalesModel = "pendingInventorySale";

    public static bool IsOfflineInventoryMode
    {
        get
        {
#if INVENTORY_LOCAL_DB
            return DesktopDataModeState.Mode == DesktopDataMode.Offline;
#else
            return false;
#endif
        }
    }

    public static async Task<T> GetAsync<T>(string baseUrl, string path, CancellationToken cancellationToken = default)
    {
        using var response = await UtilityApi.SendAsync(HttpMethod.Get, UtilityApi.CreateUri(baseUrl, path), (object?)null, cancellationToken);
        return await EEE.Components.Utility.UtilityApi.ReadJsonAsync<T>(response.Content, JsonOptions, cancellationToken)
            ?? throw new JsonException($"The inventory endpoint returned an empty response for '{path}'.");
    }

    public static async Task<T?> GetOfflineCachedOrDefaultAsync<T>(string baseUrl, string path)
    {
        try
        {
            return await GetAsync<T>(baseUrl, path);
        }
        catch (HttpRequestException) when (IsOfflineInventoryMode)
        {
            return default;
        }
        catch (InvalidOperationException) when (IsOfflineInventoryMode)
        {
            return default;
        }
    }

    public static async Task<List<InventoryProductSnapshot>> GetImportedProductSnapshotsAsync()
    {
#if INVENTORY_LOCAL_DB
        var records = await DesktopSyncDatabase.GetModelRecordsAsync("product");
        var products = new List<InventoryProductSnapshot>();
        foreach (var record in records)
        {
            if (record.SyncState == "deleted" || record.BaseJson is null)
                continue;

            using var baseline = JsonDocument.Parse(record.BaseJson);
            if (ReadString(baseline.RootElement, "id") != record.RecordId)
                continue;

            using var current = JsonDocument.Parse(record.CurrentJson);
            if (ReadString(current.RootElement, "id") != record.RecordId)
                continue;

            var name = ReadString(current.RootElement, "name")?.Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            products.Add(new InventoryProductSnapshot
            {
                Id = record.RecordId,
                Name = name,
                Price = ReadNumber(current.RootElement, "price"),
                Barcode = ReadString(current.RootElement, "barcode"),
            });
        }
        return products;
#else
        return [];
#endif
    }

    public static async Task<string> QueueOfflineSaleAsync(object payload)
    {
#if INVENTORY_LOCAL_DB
        if (!IsOfflineInventoryMode)
            throw new InvalidOperationException("Offline sales can only be queued while the inventory app is in Offline mode.");

        var sale = JsonNode.Parse(JsonSerializer.Serialize(payload, JsonOptions)) as JsonObject
            ?? throw new JsonException("The offline sale payload must be a JSON object.");
        if (sale["sections"] is not JsonArray { Count: > 0 })
            throw new InvalidOperationException("An offline sale must contain at least one product section.");

        var localSaleId = Guid.NewGuid().ToString("N");
        sale["localSaleId"] = localSaleId;
        await DesktopSyncDatabase.SaveAsync(new DesktopSyncRecord
        {
            ModelName = PendingSalesModel,
            RecordId = localSaleId,
            CurrentJson = sale.ToJsonString(JsonOptions),
            SyncState = "dirty",
        });
        return localSaleId;
#else
        throw new InvalidOperationException("Offline sale recording is available in the inventory app only.");
#endif
    }

    public static async Task<int> SyncPendingSalesAsync(string baseUrl)
    {
#if INVENTORY_LOCAL_DB
        if (IsOfflineInventoryMode)
            return 0;

        var pendingSales = await DesktopSyncDatabase.GetModelRecordsAsync(PendingSalesModel);
        foreach (var pending in pendingSales)
        {
            var sale = JsonNode.Parse(pending.CurrentJson) as JsonObject
                ?? throw new JsonException($"The saved offline sale '{pending.RecordId}' is invalid.");
            sale["localSaleId"] = pending.RecordId;
            using var response = await UtilityApi.SendAsync(
                HttpMethod.Post,
                UtilityApi.CreateUri(baseUrl, "api/inventory/sales/sync"),
                sale,
                useLocalData: false);
            response.EnsureSuccessStatusCode();
            await DesktopSyncDatabase.DeleteModelRecordAsync(PendingSalesModel, pending.RecordId);
        }
        return pendingSales.Count;
#else
        return 0;
#endif
    }

    public static async Task<T> SendAsync<T>(
        string baseUrl,
        HttpMethod method,
        string path,
        object body,
        CancellationToken cancellationToken = default)
    {
        using var response = await UtilityApi.SendAsync(method, UtilityApi.CreateUri(baseUrl, path), body, cancellationToken);
        return await EEE.Components.Utility.UtilityApi.ReadJsonAsync<T>(response.Content, JsonOptions, cancellationToken)
            ?? throw new JsonException($"The inventory endpoint returned an empty response for '{path}'.");
    }

    public static async Task SendAsync(
        string baseUrl,
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken = default)
    {
        using var response = await UtilityApi.SendAsync(method, UtilityApi.CreateUri(baseUrl, path), body, cancellationToken);
    }

    public static string DateText(DateTime? date) => date?.ToLocalTime().ToString("MMM d, yyyy") ?? "—";
    public static string MoneyText(double? amount) => $"₦{amount.GetValueOrDefault():N0}";

    private static string? ReadString(JsonElement record, string propertyName) =>
        record.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? ReadNumber(JsonElement record, string propertyName)
    {
        if (!record.TryGetProperty(propertyName, out var value))
            return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
            return number;
        return value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out number)
                ? number
                : null;
    }
}

internal sealed class InventoryProductSnapshot
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public double? Price { get; set; }
    public string? Barcode { get; set; }
}

public sealed class InventorySaleRecord
{
    public string Id { get; set; } = string.Empty;
    public DateTime? Date { get; set; }
    public DateTime? RangeFrom { get; set; }
    public DateTime? RangeTo { get; set; }
    public string StaffName { get; set; } = string.Empty;
    public string StaffId { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string PaymentMethod { get; set; } = string.Empty;
    public double? CashPaid { get; set; }
    public double? PosPayment { get; set; }
    public double? Change { get; set; }
    public double? Total { get; set; }
    public List<string> Products { get; set; } = [];
    public List<InventorySaleLine> Rows { get; set; } = [];
    public List<InventorySaleLine> Sales { get; set; } = [];
}

public sealed class InventorySaleLine
{
    public string CustomerName { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public bool Carton { get; set; }
    public double? CartonQty { get; set; }
    public double? PacksPerCarton { get; set; }
    public bool Pack { get; set; }
    public double? PackQty { get; set; }
    public double? PcsCount { get; set; }
    public double? PcsQty { get; set; }
    public bool Wholesale { get; set; }
    public double? Qty { get; set; }
    public double? TotalPcs { get; set; }
    public double? Amount { get; set; }
    public double? Price { get; set; }
    public double? SalesPrice { get; set; }
    public double? Total { get; set; }
}

public sealed class InventorySalesCatalog
{
    public List<string> ProductNames { get; set; } = [];
    public Dictionary<string, InventorySalePricing> StockPricing { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class InventorySalePricing
{
    public double? CostPrice { get; set; }
    public double? PcsSalesPrice { get; set; }
    public double? PackSalesPrice { get; set; }
    public double? CartonSalesPrice { get; set; }
    public double? WholesalePcsSalesPrice { get; set; }
    public double? WholesalePackSalesPrice { get; set; }
    public double? WholesaleCartonSalesPrice { get; set; }
    public double? PacksPerCarton { get; set; }
    public double? PcsCount { get; set; }
}

public sealed class InventoryStockRecord
{
    public string Id { get; set; } = string.Empty;
    public string ApprovalStatus { get; set; } = "approved";
    public string? CreatedById { get; set; }
    public string? ApprovedById { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? Date { get; set; }
    public DateTime? RangeFrom { get; set; }
    public DateTime? RangeTo { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string RepName { get; set; } = string.Empty;
    public double? Total { get; set; }
    public double? AmountPaid { get; set; }
    public double? Balance { get; set; }
    public List<InventoryStockLine> Stocks { get; set; } = [];
}

public sealed class InventoryStockLine
{
    public string Id { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string RepName { get; set; } = string.Empty;
    public bool Carton { get; set; }
    public double? CartonQty { get; set; }
    public double? PacksPerCarton { get; set; }
    public bool Pack { get; set; }
    public double? PackQty { get; set; }
    public bool Wholesale { get; set; }
    public double? PcsCount { get; set; }
    public double? PcsQty { get; set; }
    public double? TotalPcs { get; set; }
    public double? CostPrice { get; set; }
    public double? PcsCostPrice { get; set; }
    public double? PackCostPrice { get; set; }
    public double? CartonCostPrice { get; set; }
    public double? CartonSalesPrice { get; set; }
    public double? PackSalesPrice { get; set; }
    public double? PcsSalesPrice { get; set; }
    public double? WholesaleCartonSalesPrice { get; set; }
    public double? WholesalePackSalesPrice { get; set; }
    public double? WholesalePcsSalesPrice { get; set; }
    public DateTime? Expiry { get; set; }
}

public sealed class InventoryStockPrice
{
    public string ProductName { get; set; } = string.Empty;
    public double? CostPrice { get; set; }
    public double? PcsCostPrice { get; set; }
    public double? CheapestRecentPcsCostPrice { get; set; }
    public double? CartonSalesPrice { get; set; }
    public double? PackSalesPrice { get; set; }
    public double? PcsSalesPrice { get; set; }
    public double? WholesaleCartonSalesPrice { get; set; }
    public double? WholesalePackSalesPrice { get; set; }
    public double? WholesalePcsSalesPrice { get; set; }
    public double? PacksPerCarton { get; set; }
    public double? PcsCount { get; set; }
}

public sealed class InventoryCompany
{
    public string CompanyName { get; set; } = string.Empty;
    public string RepName { get; set; } = string.Empty;
}

public sealed class InventoryProductAvailability
{
    public string ProductName { get; set; } = string.Empty;
    public double? AvailablePieces { get; set; }
    public DateTime? Expiry { get; set; }
    public DateTime? ShortestExpiry { get; set; }
    public double? PacksPerCarton { get; set; }
    public double? PiecesPerPack { get; set; }
    public double? AvailablePcs { get; set; }
}

public sealed class InventoryCountProductsResponse
{
    public List<InventoryCountProduct> Products { get; set; } = [];
    public List<InventoryShelf> Shelves { get; set; } = [];
}

public sealed class InventoryCountProduct
{
    public string ProductName { get; set; } = string.Empty;
    public string ProductKey { get; set; } = string.Empty;
    public double ExpectedPcs { get; set; }
    public double? CountedPcs { get; set; }
    public double? AvailablePieces { get; set; }
    public double? SavedCountedPcs { get; set; }
    public double? PacksPerCarton { get; set; }
    public double? PcsCount { get; set; }
    public double? SalesPrice { get; set; }
    public DateTime? Expiry { get; set; }
    public DateTime? SavedExpiry { get; set; }
    public string ShelfName { get; set; } = string.Empty;
    public string? ExpiryInput { get; set; }
}

public sealed class InventoryCountRecord
{
    public string Id { get; set; } = string.Empty;
    public DateTime? Date { get; set; }
    public int TotalLines { get; set; }
    public int CountedLines { get; set; }
    public InventoryShelf? Shelf { get; set; }
    public List<InventoryCountLine> Lines { get; set; } = [];
}

public sealed class InventoryCountLine
{
    public string Id { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public double ExpectedPcs { get; set; }
    public double? CountedPcs { get; set; }
    public double? DifferencePcs { get; set; }
    public double? Difference { get; set; }
}

public sealed class InventoryShelf
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public sealed class InventoryUnstockedReport
{
    public List<InventoryUnstockedSale> Rows { get; set; } = [];
    public List<InventoryUnstockedSale> LossRows { get; set; } = [];
}

public sealed class InventoryUnstockedSale
{
    public string Id { get; set; } = string.Empty;
    public string SaleId { get; set; } = string.Empty;
    public DateTime? Date { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public double? Quantity { get; set; }
    public double? Amount { get; set; }
    public double? Loss { get; set; }
}
