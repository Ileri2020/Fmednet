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

internal static partial class UtilityApi
{

    internal static void InvalidateApiResponseCache()
    {
        lock (ApiResponseCacheLock)
        {
            Interlocked.Increment(ref _apiResponseCacheVersion);
            ApiResponseCache.Clear();
        }
        _ = ClearPersistentApiResponseCacheAsync();
        RouteDataChanged?.Invoke();
    }

    private static bool CanPersistPublicCatalogResponse(Uri uri)
    {
        var isHomepage = uri.AbsolutePath.EndsWith("/api/homepage", StringComparison.OrdinalIgnoreCase);
        if (!isHomepage)
        {
            if (!uri.AbsolutePath.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
                return false;

            var model = GetQueryValue(uri.Query, "model");
            var isPublicCatalogModel = new[]
                { "product", "featuredProduct", "category", "brand", "activeIngredient", "healthConcern" }
                .Any(catalogModel => string.Equals(model, catalogModel, StringComparison.OrdinalIgnoreCase));
            if (!isPublicCatalogModel)
                return false;
            if (GetQueryValue(uri.Query, "userId") is not null
                || GetQueryValue(uri.Query, "code") is not null
                || GetQueryValue(uri.Query, "ownerId") is not null
                || GetQueryValue(uri.Query, "creatorId") is not null)
                return false;
        }

        return CommerceSessionState.HasCheckedSession
            && CommerceSessionState.CurrentUser is null;
    }

    private static string GetPersistentApiResponseCachePath(string cacheKey)
    {
        var cacheKeyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey)));
        return Path.Combine(FileSystem.AppDataDirectory, AppEnvironment.AppSlug, "public-catalog-cache", $"{cacheKeyHash}.json");
    }

    private static async Task<CachedApiResponse?> TryReadPersistentApiResponseAsync(
        string cacheKey,
        CancellationToken cancellationToken)
    {
        await PersistentCacheGate.WaitAsync(cancellationToken);
        try
        {
            var path = GetPersistentApiResponseCachePath(cacheKey);
            if (!File.Exists(path))
                return null;

            var payload = await File.ReadAllTextAsync(path, cancellationToken);
            var saved = JsonSerializer.Deserialize<PersistentCachedApiResponse>(payload, JsonOptions);
            if (saved is null || saved.Body is null || saved.Body.Length == 0
                || saved.ContentHeaders is null
                || saved.StoredAtUtc + PersistentApiResponseCacheLifetime <= DateTimeOffset.UtcNow)
            {
                File.Delete(path);
                return null;
            }

            return new CachedApiResponse(
                saved.Body,
                saved.ContentHeaders,
                saved.StatusCode,
                DateTimeOffset.UtcNow.Add(ApiResponseCacheLifetime));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Debug.WriteLine($"Unable to read the saved public catalog cache: {exception.Message}");
            return null;
        }
        finally
        {
            PersistentCacheGate.Release();
        }
    }

    private static void StartPersistentApiResponseRefresh(Uri uri, string cacheKey)
    {
        if (!PersistentRefreshes.TryAdd(cacheKey, 0))
            return;
        _ = RefreshPersistentApiResponseAsync(uri, cacheKey);
    }

    private static async Task RefreshPersistentApiResponseAsync(Uri uri, string cacheKey)
    {
        try
        {
            using var response = await SendAsync(
                HttpMethod.Get, uri, (object?)null, useLocalData: false, bypassCache: true);
            ApiResponseCacheRefreshed?.Invoke(uri.AbsoluteUri);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            Debug.WriteLine($"Unable to refresh the saved public catalog cache: {exception.Message}");
        }
        finally
        {
            PersistentRefreshes.TryRemove(cacheKey, out _);
        }
    }

    private static async Task ClearPersistentApiResponseCacheAsync()
    {
        await PersistentCacheGate.WaitAsync();
        try
        {
            var directory = Path.Combine(FileSystem.AppDataDirectory, AppEnvironment.AppSlug, "public-catalog-cache");
            if (!Directory.Exists(directory))
                return;
            foreach (var path in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Unable to clear the saved public catalog cache: {exception.Message}");
        }
        finally
        {
            PersistentCacheGate.Release();
        }
    }

    private static string? GetApiResponseCacheKey(Uri uri)
    {
            var path = uri.AbsolutePath;
            var cacheable = path.EndsWith("/api/homepage", StringComparison.OrdinalIgnoreCase);
            if (!cacheable && path.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
            {
                var model = GetQueryValue(uri.Query, "model");
                cacheable = string.Equals(model, "product", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(model, "featuredProduct", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(model, "heavilyDiscountedProduct", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(model, "category", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(model, "brand", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(model, "activeIngredient", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(model, "healthConcern", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(model, "post", StringComparison.OrdinalIgnoreCase);
            }
            else if (!cacheable)
            {
                cacheable = path.EndsWith("/api/analytics", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith("/api/inventory/products", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith("/api/inventory/products/availability", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith("/api/inventory/sales/catalog", StringComparison.OrdinalIgnoreCase)
                    || (path.EndsWith("/api/inventory/stock", StringComparison.OrdinalIgnoreCase)
                        && GetQueryValue(uri.Query, "history") is null)
                    || (path.EndsWith("/api/inventory/count", StringComparison.OrdinalIgnoreCase)
                        && GetQueryValue(uri.Query, "date") is not null)
                    || (path.EndsWith("/api/inventory/stock-counts", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(GetQueryValue(uri.Query, "mode"), "products", StringComparison.OrdinalIgnoreCase));
            }

            if (!cacheable)
                return null;

            var userId = CommerceSessionState.CurrentUser?.Id ?? "anonymous";
            var userRole = CommerceSessionState.CurrentUser?.Role ?? "visitor";
#if INVENTORY_LOCAL_DB
            var dataMode = DesktopDataModeState.Mode.ToString();
#else
            const string dataMode = "online";
#endif
            return $"{userId}|{userRole}|{dataMode}|{uri.AbsoluteUri}";
    }

    private static string? GetQueryValue(string query, string key)
    {
            foreach (var parameter in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = parameter.IndexOf('=');
                var name = Uri.UnescapeDataString(separator < 0 ? parameter : parameter[..separator]);
                if (!string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                    continue;
                return Uri.UnescapeDataString(separator < 0 ? string.Empty : parameter[(separator + 1)..].Replace('+', ' '));
            }
            return null;
    }

    private static bool TryGetCachedApiResponse(string cacheKey, out CachedApiResponse cachedResponse)
    {
            lock (ApiResponseCacheLock)
            {
                if (ApiResponseCache.TryGetValue(cacheKey, out var cached)
                    && cached.ExpiresAtUtc > DateTimeOffset.UtcNow)
                {
                    cachedResponse = cached;
                    return true;
                }
                ApiResponseCache.Remove(cacheKey);
                cachedResponse = null!;
                return false;
        }
    }

    private static HttpResponseMessage CreateCachedApiResponse(Uri uri, CachedApiResponse cachedResponse)
    {
            var content = new ByteArrayContent(cachedResponse.Body);
            foreach (var header in cachedResponse.ContentHeaders)
                content.Headers.TryAddWithoutValidation(header.Key, header.Value);

            var response = new HttpResponseMessage(cachedResponse.StatusCode)
            {
                Content = content,
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, uri),
            };
            response.Headers.TryAddWithoutValidation("X-App-Data-Source", "memory-cache");
            return response;
    }

    private static async Task CacheApiResponseAsync(
            string cacheKey,
            Uri uri,
            HttpResponseMessage response,
            CancellationToken cancellationToken,
            long cacheVersion)
    {
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (mediaType is null
                || (!mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
                    && !mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)))
                return;

            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (body.Length == 0)
                return;
            var payload = Encoding.UTF8.GetString(body);
            if (TryGetBackendError(payload, out _))
                return;
            try
            {
                using (JsonDocument.Parse(payload)) { }
            }
            catch (JsonException)
            {
                return;
            }

            var contentHeaders = response.Content.Headers.ToDictionary(
                header => header.Key,
                header => header.Value.ToArray(),
                StringComparer.OrdinalIgnoreCase);
            var replacementContent = new ByteArrayContent(body);
            foreach (var header in contentHeaders)
                replacementContent.Headers.TryAddWithoutValidation(header.Key, header.Value);
            response.Content.Dispose();
            response.Content = replacementContent;

            if (cacheVersion != Interlocked.Read(ref _apiResponseCacheVersion))
                return;

            var cachedResponse = new CachedApiResponse(
                body,
                contentHeaders,
                response.StatusCode,
                DateTimeOffset.UtcNow.Add(ApiResponseCacheLifetime));
            StoreCachedApiResponse(cacheKey, cachedResponse);
            if (CanPersistPublicCatalogResponse(uri))
                await WritePersistentApiResponseAsync(cacheKey, cachedResponse, cacheVersion);
    }

    private static void StoreCachedApiResponse(string cacheKey, CachedApiResponse cachedResponse)
    {
        lock (ApiResponseCacheLock)
        {
            if (!ApiResponseCache.ContainsKey(cacheKey)
                && ApiResponseCache.Count >= MaximumCachedApiResponses)
            {
                var oldestKey = ApiResponseCache.MinBy(item => item.Value.ExpiresAtUtc).Key;
                ApiResponseCache.Remove(oldestKey);
            }
            ApiResponseCache[cacheKey] = cachedResponse;
        }
    }

    private static async Task WritePersistentApiResponseAsync(
        string cacheKey,
        CachedApiResponse response,
        long cacheVersion)
    {
        await PersistentCacheGate.WaitAsync();
        string? temporaryPath = null;
        try
        {
            if (cacheVersion != Interlocked.Read(ref _apiResponseCacheVersion))
                return;

            var path = GetPersistentApiResponseCachePath(cacheKey);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            var saved = new PersistentCachedApiResponse(
                response.Body,
                response.ContentHeaders,
                response.StatusCode,
                DateTimeOffset.UtcNow);
            var payload = JsonSerializer.Serialize(saved, JsonOptions);
            await File.WriteAllTextAsync(temporaryPath, payload);
            if (cacheVersion == Interlocked.Read(ref _apiResponseCacheVersion))
            {
                File.Move(temporaryPath, path, overwrite: true);
                TrimPersistentApiResponseCache(Path.GetDirectoryName(path)!);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Debug.WriteLine($"Unable to save the public catalog cache: {exception.Message}");
        }
        finally
        {
            try
            {
                if (temporaryPath is not null && File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"Unable to remove a temporary public catalog cache file: {exception.Message}");
            }
            PersistentCacheGate.Release();
        }
    }

    private static void TrimPersistentApiResponseCache(string directory)
    {
        var files = Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(path => new FileInfo(path))
            .OrderBy(file => file.LastWriteTimeUtc)
            .ToList();
        var expiration = DateTime.UtcNow - PersistentApiResponseCacheLifetime;
        foreach (var file in files.Where(file => file.LastWriteTimeUtc < expiration))
            file.Delete();

        var remaining = files.Where(file => file.Exists && file.LastWriteTimeUtc >= expiration).ToList();
        foreach (var file in remaining.Take(Math.Max(0, remaining.Count - MaximumPersistentApiResponses)))
            file.Delete();
    }

    private static bool IsRouteDataMutation(Uri uri)
    {
        var path = uri.AbsolutePath;
        return path.Contains("/api/inventory/", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("/api/admin/database-migration", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/api/expenses", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/api/vitals", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/api/stock", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/api/desktop-sync", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/api/sheet", StringComparison.OrdinalIgnoreCase);
    }
}
