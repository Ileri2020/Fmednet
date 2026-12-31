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
    private const string PersistentApiCacheDirectoryName = "public-catalog-cache-v2";
    private static readonly ConcurrentDictionary<string, Uri> DeferredPersistentRefreshes = new(StringComparer.Ordinal);
    private static int _startupRoutePreparationInProgress;
    private static TaskCompletionSource<bool> _startupRoutePreparationCompleted = CreateCompletedSignal();

    internal static void InvalidateApiResponseCache(Uri? mutationUri = null)
    {
        lock (ApiResponseCacheLock)
        {
            Interlocked.Increment(ref _apiResponseCacheVersion);
            if (mutationUri is null)
                ApiResponseCache.Clear();
            else
            {
                foreach (var cacheKey in ApiResponseCache.Keys.ToArray())
                {
                    if (TryGetUriFromCacheKey(cacheKey, out var cachedUri)
                        && DoesMutationAffectCachedResponse(mutationUri, cachedUri))
                        ApiResponseCache.Remove(cacheKey);
                }
            }
        }
        _ = InvalidatePersistentApiResponseCacheAsync(mutationUri);
        RouteDataChanged?.Invoke(mutationUri);
    }

    internal static bool MutationAffectsRoute(Uri? mutationUri, string route)
    {
        if (mutationUri is null)
            return true;

        route = route.Split('?', 2)[0].Trim('/');
        var path = mutationUri.AbsolutePath;
        if (path.Contains("/api/desktop-sync", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/api/admin/database-migration", StringComparison.OrdinalIgnoreCase))
            return true;

        if (path.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
        {
            var model = GetQueryValue(mutationUri.Query, "model");
            return model?.ToLowerInvariant() switch
            {
                "product" => route is "home" or "store" or "product" or "sales" or "multisales"
                    or "stock" or "count" or "admin" or "analytics",
                "featuredproduct" or "heavilydiscountedproduct" => route is "home" or "store" or "admin",
                "category" or "brand" or "activeingredient" or "healthconcern" =>
                    route is "home" or "store" or "admin",
                "post" => route is "blog" or "admin",
                "cart" => route is "cart" or "admin",
                _ => route == "admin"
            };
        }

        if (path.Contains("/api/inventory/", StringComparison.OrdinalIgnoreCase))
        {
            var endpoint = path[(path.IndexOf("/api/inventory/", StringComparison.OrdinalIgnoreCase) + 15)..];
            if (endpoint.StartsWith("sales", StringComparison.OrdinalIgnoreCase))
                return route is "sales" or "multisales" or "stock" or "count" or "analytics";
            if (endpoint.StartsWith("stock-counts", StringComparison.OrdinalIgnoreCase))
                return route is "stock" or "count" or "analytics";
            if (endpoint.StartsWith("customers", StringComparison.OrdinalIgnoreCase))
                return route is "sales" or "multisales" or "vitals";
            if (endpoint.StartsWith("companies", StringComparison.OrdinalIgnoreCase)
                || endpoint.StartsWith("shelves", StringComparison.OrdinalIgnoreCase))
                return route is "stock" or "count";
            if (endpoint.StartsWith("stock/product-image", StringComparison.OrdinalIgnoreCase))
                return route is "home" or "store" or "product" or "sales" or "multisales"
                    or "stock" or "count" or "admin";
            if (endpoint.StartsWith("stock", StringComparison.OrdinalIgnoreCase))
                return route is "stock" or "sales" or "multisales" or "count" or "analytics";
            if (endpoint.StartsWith("count", StringComparison.OrdinalIgnoreCase))
                return route is "count" or "stock" or "sales" or "multisales" or "analytics";
            if (endpoint.StartsWith("products", StringComparison.OrdinalIgnoreCase))
                return route is "home" or "store" or "product" or "sales" or "multisales"
                    or "stock" or "count" or "admin" or "analytics";
            if (endpoint.StartsWith("expenses", StringComparison.OrdinalIgnoreCase))
                return route is "expenses" or "analytics";
            if (endpoint.StartsWith("vitals", StringComparison.OrdinalIgnoreCase))
                return route is "vitals" or "analytics";
            return route is "sales" or "multisales" or "stock" or "count" or "analytics";
        }

        if (path.StartsWith("/api/expenses", StringComparison.OrdinalIgnoreCase))
            return route is "expenses" or "analytics";
        if (path.StartsWith("/api/vitals", StringComparison.OrdinalIgnoreCase))
            return route is "vitals" or "analytics";
        if (path.StartsWith("/api/stock", StringComparison.OrdinalIgnoreCase))
            return route is "stock" or "sales" or "multisales" or "count" or "analytics";
        if (path.StartsWith("/api/sheet", StringComparison.OrdinalIgnoreCase))
            return route == "sheet";
        return false;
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

        return CommerceSessionState.CurrentUser is null;
    }

    private static string GetPersistentApiResponseCachePath(string cacheKey)
    {
        var cacheKeyHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey)));
        return Path.Combine(FileSystem.AppDataDirectory, AppEnvironment.AppSlug, PersistentApiCacheDirectoryName, $"{cacheKeyHash}.json");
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
        if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            return;
        if (Volatile.Read(ref _startupRoutePreparationInProgress) != 0)
        {
            DeferredPersistentRefreshes.TryAdd(cacheKey, uri);
            if (Volatile.Read(ref _startupRoutePreparationInProgress) == 0
                && DeferredPersistentRefreshes.TryRemove(cacheKey, out var deferredUri))
                StartPersistentApiResponseRefresh(deferredUri, cacheKey);
            return;
        }
        if (!PersistentRefreshes.TryAdd(cacheKey, 0))
            return;
        _ = RefreshPersistentApiResponseAsync(uri, cacheKey);
    }

    internal static void BeginStartupRoutePreparation()
    {
        _startupRoutePreparationCompleted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _startupRoutePreparationInProgress, 1);
    }

    internal static void CompleteStartupRoutePreparation()
    {
        Interlocked.Exchange(ref _startupRoutePreparationInProgress, 0);
        Volatile.Read(ref _startupRoutePreparationCompleted).TrySetResult(true);
        foreach (var (cacheKey, uri) in DeferredPersistentRefreshes.ToArray())
        {
            if (DeferredPersistentRefreshes.TryRemove(cacheKey, out var deferredUri))
                StartPersistentApiResponseRefresh(deferredUri, cacheKey);
        }
    }

    internal static IDisposable EnterStartupRoutePreRender()
    {
        var previous = StartupRoutePreRenderContext.Value;
        StartupRoutePreRenderContext.Value = true;
        return new StartupRoutePreRenderScope(previous);
    }

    private static readonly AsyncLocal<bool> StartupRoutePreRenderContext = new();

    private sealed class StartupRoutePreRenderScope(bool previous) : IDisposable
    {
        public void Dispose() => StartupRoutePreRenderContext.Value = previous;
    }

    private static TaskCompletionSource<bool> CreateCompletedSignal()
    {
        var signal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        signal.SetResult(true);
        return signal;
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

    private static async Task InvalidatePersistentApiResponseCacheAsync(Uri? mutationUri)
    {
        await PersistentCacheGate.WaitAsync();
        try
        {
            var directory = Path.Combine(FileSystem.AppDataDirectory, AppEnvironment.AppSlug, PersistentApiCacheDirectoryName);
            if (!Directory.Exists(directory))
                return;
            foreach (var path in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
            {
                if (mutationUri is null)
                {
                    File.Delete(path);
                    continue;
                }

                try
                {
                    var payload = await File.ReadAllTextAsync(path);
                    var saved = JsonSerializer.Deserialize<PersistentCachedApiResponse>(payload, JsonOptions);
                    if (saved?.RequestUri is not null
                        && Uri.TryCreate(saved.RequestUri, UriKind.Absolute, out var cachedUri)
                        && DoesMutationAffectCachedResponse(mutationUri, cachedUri))
                        File.Delete(path);
                }
                catch (Exception exception) when (
                    exception is IOException or UnauthorizedAccessException or JsonException)
                {
                    Debug.WriteLine($"Unable to inspect a saved API cache entry during invalidation: {exception.Message}");
                }
            }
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
                await WritePersistentApiResponseAsync(cacheKey, uri, cachedResponse, cacheVersion);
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
        Uri uri,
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
                DateTimeOffset.UtcNow,
                uri.AbsoluteUri);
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

    private static bool TryGetUriFromCacheKey(string cacheKey, out Uri uri)
    {
        var keyParts = cacheKey.Split('|', 4);
        if (keyParts.Length == 4
            && Uri.TryCreate(keyParts[3], UriKind.Absolute, out var parsedUri)
            && parsedUri is not null)
        {
            uri = parsedUri;
            return true;
        }

        uri = null!;
        return false;
    }

    private static bool DoesMutationAffectCachedResponse(Uri mutationUri, Uri cachedUri)
    {
        if (!string.Equals(
                mutationUri.GetLeftPart(UriPartial.Authority),
                cachedUri.GetLeftPart(UriPartial.Authority),
                StringComparison.OrdinalIgnoreCase))
            return false;

        var mutationPath = mutationUri.AbsolutePath;
        var cachedPath = cachedUri.AbsolutePath;
        if (mutationPath.EndsWith("/api/admin/database-migration", StringComparison.OrdinalIgnoreCase)
            || mutationPath.Contains("/api/desktop-sync", StringComparison.OrdinalIgnoreCase))
            return true;

        if (mutationPath.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
        {
            var model = GetQueryValue(mutationUri.Query, "model");
            if (cachedPath.EndsWith("/api/homepage", StringComparison.OrdinalIgnoreCase))
            {
                return new[] { "product", "featuredProduct", "heavilyDiscountedProduct",
                        "category", "brand", "activeIngredient", "healthConcern" }
                    .Contains(model, StringComparer.OrdinalIgnoreCase);
            }

            if (cachedPath.EndsWith("/api/dbhandler", StringComparison.OrdinalIgnoreCase))
                return string.Equals(
                    model, GetQueryValue(cachedUri.Query, "model"), StringComparison.OrdinalIgnoreCase);

            if (string.Equals(model, "product", StringComparison.OrdinalIgnoreCase)
                && cachedPath.Contains("/api/inventory/", StringComparison.OrdinalIgnoreCase))
                return cachedPath.EndsWith("/api/inventory/products", StringComparison.OrdinalIgnoreCase)
                    || cachedPath.EndsWith("/api/inventory/products/availability", StringComparison.OrdinalIgnoreCase)
                    || cachedPath.EndsWith("/api/inventory/sales/catalog", StringComparison.OrdinalIgnoreCase);

            return false;
        }

        if (mutationPath.Contains("/api/inventory/", StringComparison.OrdinalIgnoreCase))
        {
            if (cachedPath.EndsWith("/api/analytics", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!cachedPath.Contains("/api/inventory/", StringComparison.OrdinalIgnoreCase))
                return false;

            var inventoryPrefix = "/api/inventory/";
            var mutationEndpoint = mutationPath[(mutationPath.IndexOf(inventoryPrefix, StringComparison.OrdinalIgnoreCase) + inventoryPrefix.Length)..];
            var cachedEndpoint = cachedPath[(cachedPath.IndexOf(inventoryPrefix, StringComparison.OrdinalIgnoreCase) + inventoryPrefix.Length)..];
            if (mutationEndpoint.StartsWith("sales", StringComparison.OrdinalIgnoreCase))
                return cachedEndpoint.StartsWith("sales/catalog", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("products", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("stock", StringComparison.OrdinalIgnoreCase);
            if (mutationEndpoint.StartsWith("stock-counts", StringComparison.OrdinalIgnoreCase))
                return cachedEndpoint.StartsWith("stock-counts", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("products/availability", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("sales/catalog", StringComparison.OrdinalIgnoreCase);
            if (mutationEndpoint.StartsWith("count", StringComparison.OrdinalIgnoreCase))
                return cachedEndpoint.StartsWith("count", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("stock-counts", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("products/availability", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("sales/catalog", StringComparison.OrdinalIgnoreCase);
            if (mutationEndpoint.StartsWith("stock", StringComparison.OrdinalIgnoreCase))
                return cachedEndpoint.StartsWith("stock", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("products", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("sales/catalog", StringComparison.OrdinalIgnoreCase);
            if (mutationEndpoint.StartsWith("products", StringComparison.OrdinalIgnoreCase))
                return cachedEndpoint.StartsWith("products", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("sales/catalog", StringComparison.OrdinalIgnoreCase)
                    || cachedEndpoint.StartsWith("stock", StringComparison.OrdinalIgnoreCase);

            return false;
        }

        if (mutationPath.StartsWith("/api/expenses", StringComparison.OrdinalIgnoreCase)
            || mutationPath.StartsWith("/api/vitals", StringComparison.OrdinalIgnoreCase)
            || mutationPath.StartsWith("/api/stock", StringComparison.OrdinalIgnoreCase))
            return cachedPath.StartsWith(mutationPath, StringComparison.OrdinalIgnoreCase)
                || cachedPath.EndsWith("/api/analytics", StringComparison.OrdinalIgnoreCase);

        return cachedPath.Equals(mutationPath, StringComparison.OrdinalIgnoreCase)
            || cachedPath.StartsWith(mutationPath.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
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
