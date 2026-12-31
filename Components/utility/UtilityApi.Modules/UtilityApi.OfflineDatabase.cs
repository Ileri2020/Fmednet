using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace EEE.Components.Utility;

#if INVENTORY_LOCAL_DB
internal static partial class UtilityApi
{

    private static string GetDesktopCacheKey(Uri uri)
    {
        var userId = CommerceSessionState.CurrentUser?.Id ?? _desktopCacheIdentity ?? "public";
        return $"{userId}|{uri.AbsoluteUri}";
    }

    private static bool IsCatalogProductQuery(Uri uri)
    {
        if (!uri.AbsolutePath.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
            return false;

        var query = ParseQuery(uri.Query);
        var model = query.GetValueOrDefault("model");
        return string.Equals(model, "product", StringComparison.OrdinalIgnoreCase)
            || string.Equals(model, "featuredProduct", StringComparison.OrdinalIgnoreCase)
            || string.Equals(model, "heavilyDiscountedProduct", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsManagedDesktopDataUri(Uri uri)
    {
        var path = uri.AbsolutePath;
        return IsPathOrDescendant(path, "/api/expenses")
            || IsPathOrDescendant(path, "/api/inventory/sales")
            || IsPathOrDescendant(path, "/api/inventory/stock")
            || IsPathOrDescendant(path, "/api/inventory/stock-counts")
            || IsPathOrDescendant(path, "/api/inventory/count")
            || IsPathOrDescendant(path, "/api/inventory/products")
            || IsPathOrDescendant(path, "/api/inventory/companies")
            || IsPathOrDescendant(path, "/api/inventory/customers")
            || IsPathOrDescendant(path, "/api/inventory/shelves");
    }

    private static bool IsPathOrDescendant(string path, string root) =>
        path.Equals(root, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase);

    private static async Task<string?> GetLocalDatabaseResponseAsync(Uri uri)
    {
        if (IsCatalogProductQuery(uri))
            return null;

        if (!uri.AbsolutePath.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
            return null;

        var query = ParseQuery(uri.Query);
        if (!query.TryGetValue("model", out var requestedModel))
            return null;
        var modelName = requestedModel switch
        {
            "comments" => "comment",
            "likes" => "like",
            _ => requestedModel,
        };
        if (string.Equals(modelName, "product", StringComparison.OrdinalIgnoreCase)
            || string.Equals(modelName, "featuredProduct", StringComparison.OrdinalIgnoreCase)
            || string.Equals(modelName, "heavilyDiscountedProduct", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!await DesktopSyncDatabase.HasModelSnapshotAsync(modelName))
            return null;
        var supportedQuery = new HashSet<string>(StringComparer.Ordinal)
        {
            "model", "id", "limit", "offset", "include", "minimal", "pagination",
            "brand", "categoryId", "categoryName", "concern", "query", "requireImages",
            "requirePrice", "userId", "status", "code", "state",
        };
        if (query.Keys.Any(key => !supportedQuery.Contains(key)))
            return null;

        IReadOnlyList<DesktopSyncRecord> records = (await DesktopSyncDatabase.GetModelRecordsAsync(modelName))
            .Where(record => record.SyncState != "deleted")
            .ToArray();
        var id = query.GetValueOrDefault("id");
        var currentUserId = CommerceSessionState.CurrentUser?.Id ?? _desktopCacheIdentity;
        if (!string.IsNullOrWhiteSpace(id))
        {
            if (modelName is "comment" or "like")
            {
                var matchingRecords = records
                    .Where(record => string.Equals(ReadString(record.CurrentJson, "contentId"), id, StringComparison.Ordinal))
                    .OrderByDescending(record => ReadDate(record.CurrentJson, "createdAt"))
                    .Skip(ParseNonNegativeInt(query.GetValueOrDefault("offset"), 0))
                    .Take(ParseBoundedInt(query.GetValueOrDefault("limit"), 50, 1, 5000))
                    .Select(record => JsonNode.Parse(record.CurrentJson))
                    .Where(node => node is not null)
                    .ToList();
                return SerializeArray(matchingRecords);
            }

            var item = records.FirstOrDefault(record => string.Equals(record.RecordId, id, StringComparison.Ordinal));
            if (item is null)
                return "null";
            if (modelName == "message"
                && (string.IsNullOrWhiteSpace(currentUserId)
                    || (ReadString(item.CurrentJson, "senderId") != currentUserId
                        && ReadString(item.CurrentJson, "receiverId") != currentUserId)))
                return null;
            var node = JsonNode.Parse(item.CurrentJson);
            if (node is JsonObject itemObject)
                await HydrateLocalRecordAsync(modelName, itemObject, query);
            return node?.ToJsonString();
        }

        if (modelName == "message")
        {
            if (string.IsNullOrWhiteSpace(currentUserId))
                return null;
            records = records.Where(record =>
                ReadString(record.CurrentJson, "senderId") == currentUserId
                || ReadString(record.CurrentJson, "receiverId") == currentUserId).ToArray();
        }
        else if (modelName == "product")
            records = await FilterProductsAsync(records, query);
        else
            records = FilterByQuery(records, modelName, query);

        var limit = int.TryParse(query.GetValueOrDefault("limit"), out var requestedLimit)
            ? Math.Clamp(requestedLimit, 1, 5000)
            : 50;
        var offset = int.TryParse(query.GetValueOrDefault("offset"), out var requestedOffset)
            ? Math.Max(0, requestedOffset)
            : 0;
        var page = records.Skip(offset).Take(limit).ToList();
        var result = new JsonArray();
        foreach (var record in page)
        {
            var node = JsonNode.Parse(record.CurrentJson);
            if (node is JsonObject itemObject)
                await HydrateLocalRecordAsync(modelName, itemObject, query);
            result.Add(node);
        }
        if (string.Equals(query.GetValueOrDefault("pagination"), "true", StringComparison.OrdinalIgnoreCase))
            return new JsonObject { ["data"] = result, ["total"] = records.Count() }.ToJsonString();
        return result.ToJsonString();
    }

    private static async Task PersistSuccessfulMutationAsync(
        HttpMethod method,
        Uri uri,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (uri.AbsolutePath.EndsWith("/api/desktop-sync", StringComparison.OrdinalIgnoreCase))
            return;

        if (uri.AbsolutePath.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
        {
            var query = ParseQuery(uri.Query);
            var modelName = query.GetValueOrDefault("model") ?? string.Empty;
            var normalizedModel = modelName switch
            {
                "comments" => "comment",
                "likes" => "like",
                _ => modelName,
            };
            if (method == HttpMethod.Delete)
            {
                var id = query.GetValueOrDefault("id");
                if (!string.IsNullOrWhiteSpace(id))
                    await DesktopSyncDatabase.DeleteModelRecordAsync(normalizedModel, id);
                await DesktopSyncDatabase.InvalidateModelSnapshotsAsync([normalizedModel]);
            }
            else if (WritableDbHandlerModels.Contains(normalizedModel)
                && response.Content.Headers.ContentType?.MediaType?.Equals("application/json", StringComparison.OrdinalIgnoreCase) == true)
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                if (JsonNode.Parse(content) is JsonObject record
                    && record["id"]?.GetValue<string>() is string id
                    && !string.IsNullOrWhiteSpace(id))
                {
                    await DesktopSyncDatabase.SaveServerRecordAsync(normalizedModel, id, record.ToJsonString());
                }
                else
                {
                    await DesktopSyncDatabase.InvalidateModelSnapshotsAsync([normalizedModel]);
                }
            }
            else
            {
                await DesktopSyncDatabase.InvalidateModelSnapshotsAsync([normalizedModel]);
            }
        }
        else
        {
            await DesktopSyncDatabase.InvalidateAllModelSnapshotsAsync();
        }

        await DesktopSyncDatabase.ClearApiResponsesAsync();
    }

    private static async Task<string?> TrySaveOfflineDbHandlerMutationAsync(
        HttpMethod method,
        Uri uri,
        string? requestBody)
    {
        if ((method != HttpMethod.Post && method != HttpMethod.Put && method != HttpMethod.Delete)
            || !uri.AbsolutePath.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
            return null;

        var user = CommerceSessionState.CurrentUser;
        if (user?.Role != "admin")
            return null;

        var query = ParseQuery(uri.Query);
        var modelName = query.GetValueOrDefault("model") ?? string.Empty;
        if (!OfflineWriteFields.TryGetValue(modelName, out var fields))
            return null;

        if (!await DesktopSyncDatabase.HasModelSnapshotAsync(modelName))
            return null;

        if (method == HttpMethod.Delete)
        {
            var deleteId = query.GetValueOrDefault("id");
            if (string.IsNullOrWhiteSpace(deleteId))
                return null;
            var recordToDelete = (await DesktopSyncDatabase.GetModelRecordsAsync(modelName))
                .FirstOrDefault(record => record.RecordId == deleteId && record.SyncState != "deleted");
            if (recordToDelete is null)
                return null;
            recordToDelete.SyncState = "deleted";
            recordToDelete.RemoteJson = null;
            await DesktopSyncDatabase.SaveAsync(recordToDelete);
            return new JsonObject { ["id"] = deleteId }.ToJsonString();
        }

        if (requestBody is null)
            return null;
        if (JsonNode.Parse(requestBody) is not JsonObject payload)
            return null;

        var id = payload["id"]?.GetValue<string>() ?? query.GetValueOrDefault("id");
        if (string.IsNullOrWhiteSpace(id))
            id = null;
        var existing = string.IsNullOrWhiteSpace(id)
            ? null
            : (await DesktopSyncDatabase.GetModelRecordsAsync(modelName))
                .FirstOrDefault(record => record.RecordId == id);
        if (method == HttpMethod.Put && existing is null)
            return null;
        if (method == HttpMethod.Post && existing is not null)
            throw new InvalidOperationException($"A local {modelName} record with ID '{id}' already exists.");

        id ??= Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        var current = existing is null
            ? new JsonObject()
            : JsonNode.Parse(existing.CurrentJson) as JsonObject ?? new JsonObject();
        current["id"] = id;
        foreach (var field in fields)
        {
            if (payload.TryGetPropertyValue(field, out var value))
                current[field] = value?.DeepClone();
        }

        if (!HasRequiredFields(modelName, current))
            throw new InvalidOperationException($"Complete the required fields before saving this {modelName} record offline.");

        await DesktopSyncDatabase.SaveAsync(new DesktopSyncRecord
        {
            RowId = existing?.RowId ?? 0,
            ModelName = modelName,
            RecordId = id,
            CurrentJson = current.ToJsonString(),
            BaseJson = existing?.BaseJson,
            SyncState = "dirty",
        });
        return current.ToJsonString();
    }

    private static async Task HydrateProductAsync(JsonObject product, HashSet<string> includes)
    {
        if (includes.Contains("category") && product["categoryId"]?.GetValue<string>() is string categoryId)
            product["category"] = await FindModelRecordAsync("category", categoryId);
        if (includes.Contains("brand") && product["brandId"]?.GetValue<string>() is string brandId)
            product["brand"] = await FindModelRecordAsync("brand", brandId);
        if (includes.Contains("stock"))
            product["stock"] = await GetRelatedRecordsAsync("stock", "productId", product["id"]?.GetValue<string>());
        if (includes.Contains("activeIngredients"))
            product["activeIngredients"] = await GetIdRelatedRecordsAsync("activeIngredient", "activeIngredientIds", product);
        if (includes.Contains("healthConcerns"))
            product["healthConcerns"] = await GetIdRelatedRecordsAsync("healthConcern", "healthConcernIds", product);
        if (includes.Contains("bulkPrices"))
            product["bulkPrices"] = await GetRelatedRecordsAsync("bulkPrice", "productId", product["id"]?.GetValue<string>());
    }

    private static async Task HydrateLocalRecordAsync(
        string modelName,
        JsonObject record,
        IReadOnlyDictionary<string, string> query)
    {
        switch (modelName)
        {
            case "product":
                await HydrateProductAsync(record, GetProductIncludes(query));
                break;
            case "featuredProduct":
                if (record["productId"]?.GetValue<string>() is string productId)
                {
                    var product = await FindModelRecordAsync("product", productId);
                    if (product is JsonObject productObject)
                    {
                        await HydrateProductAsync(productObject, ["category", "stock", "brand", "activeIngredients", "healthConcerns", "bulkPrices"]);
                        record["product"] = productObject;
                    }
                }
                break;
            case "post":
                if (record["authorId"]?.GetValue<string>() is string authorId)
                    record["user"] = await ProjectUserAsync(authorId);
                break;
            case "review":
                if (record["userId"]?.GetValue<string>() is string reviewerId)
                    record["user"] = await ProjectUserAsync(reviewerId);
                break;
            case "category":
                await HydrateCategoryAsync(record);
                break;
            case "brand":
            case "activeIngredient":
            case "healthConcern":
                await HydrateProductCountAsync(modelName, record);
                break;
            case "bulkPrice":
                if (record["productId"]?.GetValue<string>() is string bulkProductId)
                {
                    var product = await FindModelRecordAsync("product", bulkProductId);
                    record["product"] = product is JsonObject productObject
                        ? new JsonObject { ["name"] = productObject["name"]?.DeepClone() }
                        : null;
                }
                break;
            case "cart":
                await HydrateCartAsync(record);
                break;
        }
    }

    private static async Task HydrateCategoryAsync(JsonObject category)
    {
        var id = category["id"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(id))
            return;
        var products = await GetRelatedRecordsAsync("product", "categoryId", id);
        category["_count"] = new JsonObject { ["products"] = products.Count };
        var preview = new JsonArray();
        foreach (var product in products.Take(3))
        {
            if (product is JsonObject productObject)
                preview.Add(new JsonObject { ["images"] = productObject["images"]?.DeepClone() });
        }
        category["products"] = preview;
    }

    private static async Task HydrateProductCountAsync(string modelName, JsonObject item)
    {
        var id = item["id"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(id))
            return;
        var products = (await DesktopSyncDatabase.GetModelRecordsAsync("product"))
            .Where(record => record.SyncState != "deleted").ToArray();
        var count = products.Count(record => modelName switch
        {
            "brand" => ReadString(record.CurrentJson, "brandId") == id,
            "activeIngredient" => HasArrayValue(record.CurrentJson, "activeIngredientIds", id),
            "healthConcern" => HasArrayValue(record.CurrentJson, "healthConcernIds", id),
            _ => false,
        });
        item["_count"] = new JsonObject { ["products"] = count };
    }

    private static async Task<JsonObject?> ProjectUserAsync(string userId)
    {
        var user = await FindModelRecordAsync("user", userId);
        if (user is not JsonObject userObject)
            return null;
        var projection = new JsonObject();
        foreach (var property in new[] { "id", "email", "name", "avatarUrl", "contact" })
            projection[property] = userObject[property]?.DeepClone();
        return projection;
    }

    private static async Task HydrateCartAsync(JsonObject cart)
    {
        var cartId = cart["id"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(cartId))
            return;
        if (cart["userId"]?.GetValue<string>() is string userId)
            cart["user"] = await ProjectUserAsync(userId);

        var items = await GetRelatedRecordsAsync("cartItem", "cartId", cartId);
        foreach (var item in items.OfType<JsonObject>())
        {
            if (item["productId"]?.GetValue<string>() is string productId)
            {
                var product = await FindModelRecordAsync("product", productId);
                if (product is JsonObject productObject)
                    await HydrateProductAsync(productObject, GetProductIncludes(new Dictionary<string, string>()));
                item["product"] = product;
            }
        }
        cart["products"] = items;

        var payment = (await DesktopSyncDatabase.GetModelRecordsAsync("payment"))
            .FirstOrDefault(record => ReadString(record.CurrentJson, "cartId") == cartId);
        cart["payment"] = payment is null ? null : JsonNode.Parse(payment.CurrentJson);
    }

    private static async Task<IReadOnlyList<DesktopSyncRecord>> FilterProductsAsync(
        IReadOnlyList<DesktopSyncRecord> products,
        IReadOnlyDictionary<string, string> query)
    {
        var brandRows = (await DesktopSyncDatabase.GetModelRecordsAsync("brand"))
            .Where(item => item.SyncState != "deleted").ToArray();
        var categoryRows = (await DesktopSyncDatabase.GetModelRecordsAsync("category"))
            .Where(item => item.SyncState != "deleted").ToArray();
        var ingredientRows = (await DesktopSyncDatabase.GetModelRecordsAsync("activeIngredient"))
            .Where(item => item.SyncState != "deleted").ToArray();
        var brand = query.GetValueOrDefault("brand")?.Trim();
        var brandId = string.IsNullOrWhiteSpace(brand)
            ? null
            : brandRows.FirstOrDefault(item => string.Equals(ReadString(item.CurrentJson, "name"), brand, StringComparison.OrdinalIgnoreCase))?.RecordId;

        var categoryName = query.GetValueOrDefault("categoryName") ?? query.GetValueOrDefault("concern");
        var categoryId = query.GetValueOrDefault("categoryId");
        if (string.IsNullOrWhiteSpace(categoryId) && !string.IsNullOrWhiteSpace(categoryName))
            categoryId = categoryRows.FirstOrDefault(item =>
                string.Equals(ReadString(item.CurrentJson, "name"), categoryName.Trim(), StringComparison.OrdinalIgnoreCase))?.RecordId;
        if (!string.IsNullOrWhiteSpace(categoryName) && string.IsNullOrWhiteSpace(categoryId))
            return Array.Empty<DesktopSyncRecord>();

        var search = query.GetValueOrDefault("query")?.Trim();
        var requireImages = string.Equals(query.GetValueOrDefault("requireImages"), "true", StringComparison.OrdinalIgnoreCase);
        var requirePrice = string.Equals(query.GetValueOrDefault("requirePrice"), "true", StringComparison.OrdinalIgnoreCase);
        var ingredientNames = ingredientRows.ToDictionary(
            item => item.RecordId,
            item => ReadString(item.CurrentJson, "name") ?? string.Empty,
            StringComparer.Ordinal);

        return products.Where(product =>
        {
            if (!string.IsNullOrWhiteSpace(brand)
                && (brandId is null || ReadString(product.CurrentJson, "brandId") != brandId))
                return false;
            if (!string.IsNullOrWhiteSpace(categoryId) && ReadString(product.CurrentJson, "categoryId") != categoryId)
                return false;
            if (requireImages && !HasNonEmptyArray(product.CurrentJson, "images"))
                return false;
            if (requirePrice && ReadNumber(product.CurrentJson, "price") <= 0)
                return false;
            if (string.IsNullOrWhiteSpace(search))
                return true;

            var searchable = new List<string>
            {
                ReadString(product.CurrentJson, "name") ?? string.Empty,
                ReadString(product.CurrentJson, "description") ?? string.Empty,
            };
            if (ReadString(product.CurrentJson, "brandId") is string productBrandId
                && brandRows.FirstOrDefault(item => item.RecordId == productBrandId) is { } productBrand)
                searchable.Add(ReadString(productBrand.CurrentJson, "name") ?? string.Empty);
            if (ReadString(product.CurrentJson, "categoryId") is string productCategoryId
                && categoryRows.FirstOrDefault(item => item.RecordId == productCategoryId) is { } productCategory)
                searchable.Add(ReadString(productCategory.CurrentJson, "name") ?? string.Empty);
            searchable.AddRange(ReadStringArray(product.CurrentJson, "activeIngredientIds")
                .Where(ingredientNames.ContainsKey)
                .Select(id => ingredientNames[id]));
            return searchable.Any(value => value.Contains(search, StringComparison.OrdinalIgnoreCase));
        }).ToArray();
    }

    private static IReadOnlyList<DesktopSyncRecord> FilterByQuery(
        IReadOnlyList<DesktopSyncRecord> records,
        string modelName,
        IReadOnlyDictionary<string, string> query)
    {
        IEnumerable<DesktopSyncRecord> filtered = records;
        if (!string.IsNullOrWhiteSpace(query.GetValueOrDefault("userId")))
            filtered = filtered.Where(record => ReadString(record.CurrentJson, "userId") == query["userId"]);
        if (!string.IsNullOrWhiteSpace(query.GetValueOrDefault("code")) && modelName == "coupon")
            filtered = filtered.Where(record => ReadString(record.CurrentJson, "code") == query["code"]);
        if (!string.IsNullOrWhiteSpace(query.GetValueOrDefault("state")) && modelName == "deliveryFee")
            filtered = filtered.Where(record => ReadString(record.CurrentJson, "state") == query["state"]);
        if (!string.IsNullOrWhiteSpace(query.GetValueOrDefault("status")) && modelName == "cart")
        {
            var statuses = query["status"].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            filtered = filtered.Where(record => statuses.Contains(ReadString(record.CurrentJson, "status"), StringComparer.Ordinal));
        }
        return filtered.ToArray();
    }

    private static IEnumerable<string> ReadStringArray(string json, string propertyName)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty(propertyName, out var value) || value.ValueKind != JsonValueKind.Array)
            return [];
        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString()!)
            .ToArray();
    }

    private static bool HasArrayValue(string json, string propertyName, string expected)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(propertyName, out var value)
            && value.ValueKind == JsonValueKind.Array
            && value.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String
                && string.Equals(item.GetString(), expected, StringComparison.Ordinal));
    }

    private static bool HasNonEmptyArray(string json, string propertyName)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(propertyName, out var value)
            && value.ValueKind == JsonValueKind.Array
            && value.GetArrayLength() > 0;
    }

    private static double ReadNumber(string json, string propertyName)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(propertyName, out var value) && value.TryGetDouble(out var number)
            ? number
            : 0;
    }

    private static DateTime ReadDate(string json, string propertyName)
    {
        var value = ReadString(json, propertyName);
        return DateTime.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var date)
            ? date
            : DateTime.MinValue;
    }

    private static int ParseNonNegativeInt(string? value, int fallback) =>
        int.TryParse(value, out var parsed) ? Math.Max(0, parsed) : fallback;

    private static int ParseBoundedInt(string? value, int fallback, int minimum, int maximum) =>
        int.TryParse(value, out var parsed) ? Math.Clamp(parsed, minimum, maximum) : fallback;

    private static HashSet<string> GetProductIncludes(IReadOnlyDictionary<string, string> query)
    {
        if (query.TryGetValue("include", out var rawIncludes))
            return rawIncludes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.Ordinal);
        if (string.Equals(query.GetValueOrDefault("minimal"), "true", StringComparison.OrdinalIgnoreCase))
            return [];
        return ["category", "stock", "brand", "activeIngredients", "healthConcerns", "bulkPrices"];
    }

    private static async Task<JsonNode?> FindModelRecordAsync(string modelName, string id)
    {
        var records = await DesktopSyncDatabase.GetModelRecordsAsync(modelName);
        var match = records.FirstOrDefault(record => record.SyncState != "deleted"
            && string.Equals(record.RecordId, id, StringComparison.Ordinal));
        return match is null ? null : JsonNode.Parse(match.CurrentJson);
    }

    private static async Task<JsonArray> GetRelatedRecordsAsync(string modelName, string foreignKey, string? id)
    {
        var result = new JsonArray();
        if (string.IsNullOrWhiteSpace(id))
            return result;
        var records = await DesktopSyncDatabase.GetModelRecordsAsync(modelName);
        foreach (var record in records.Where(item => item.SyncState != "deleted"
            && string.Equals(ReadString(item.CurrentJson, foreignKey), id, StringComparison.Ordinal)))
            result.Add(JsonNode.Parse(record.CurrentJson));
        return result;
    }

    private static async Task<JsonArray> GetIdRelatedRecordsAsync(string modelName, string idField, JsonObject parent)
    {
        var ids = parent[idField] is JsonArray idArray
            ? idArray.Select(node => node?.GetValue<string>()).Where(id => id is not null).ToHashSet(StringComparer.Ordinal)
            : [];
        var result = new JsonArray();
        if (ids.Count == 0)
            return result;
        var records = await DesktopSyncDatabase.GetModelRecordsAsync(modelName);
        foreach (var record in records.Where(item => item.SyncState != "deleted" && ids.Contains(item.RecordId)))
            result.Add(JsonNode.Parse(record.CurrentJson));
        return result;
    }

    private static string? ReadString(string json, string propertyName)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static string SerializeArray(IEnumerable<JsonNode?> nodes)
    {
        var array = new JsonArray();
        foreach (var node in nodes)
            array.Add(node);
        return array.ToJsonString();
    }

    private static Dictionary<string, string> ParseQuery(string queryString)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in queryString.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = item.IndexOf('=');
            var key = separator < 0 ? item : item[..separator];
            var value = separator < 0 ? string.Empty : item[(separator + 1)..];
            result[Uri.UnescapeDataString(key.Replace('+', ' '))] =
                Uri.UnescapeDataString(value.Replace('+', ' '));
        }
        return result;
    }

    private static async Task ClearDesktopUserAsync()
    {
        _desktopCacheIdentity = null;
        await DesktopSyncDatabase.ClearUserContextAsync();
    }
}
#endif
