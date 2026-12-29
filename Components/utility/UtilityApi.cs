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

internal static class UtilityApi
{
    private static readonly CookieContainer Cookies = new();
    private static readonly SemaphoreSlim RememberedCookieGate = new(1, 1);
    private static string? _restoredCookieHost;
    private static string RememberedCookieKeyPrefix => $"{AppEnvironment.AppSlug}.auth-cookie.v1.";
    private static readonly HttpClient HttpClient = new(new HttpClientHandler
    {
        CookieContainer = Cookies,
        UseCookies = true,
    })
    {
        Timeout = TimeSpan.FromSeconds(8)
    };
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    internal static event Action<string, string>? UserNotificationRequested;
    internal static event Action? RouteDataChanged;
    private static readonly AsyncLocal<ApiRequestScope?> CurrentRequestScope = new();
#if INVENTORY_LOCAL_DB
    private static string DesktopUserKey => $"{AppEnvironment.AppSlug}.desktop.signed-in-user.v1";
    private static string DesktopCredentialKey => $"{AppEnvironment.AppSlug}.desktop.login-verifier.v1";
#endif
    private static readonly object ApiResponseCacheLock = new();
    private static readonly Dictionary<string, CachedApiResponse> ApiResponseCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> ApiResponseGates = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, byte> PersistentRefreshes = new(StringComparer.Ordinal);
    private static readonly TimeSpan ApiResponseCacheLifetime = TimeSpan.FromHours(3);
    private static readonly TimeSpan PersistentApiResponseCacheLifetime = TimeSpan.FromDays(7);
    private const int MaximumCachedApiResponses = 128;
    private const int MaximumPersistentApiResponses = 128;
    private static long _apiResponseCacheVersion;
    private static readonly SemaphoreSlim PersistentCacheGate = new(1, 1);
    internal static event Action<string>? ApiResponseCacheRefreshed;
#if INVENTORY_LOCAL_DB
    private static string? _desktopCacheIdentity;
    private static readonly HashSet<string> WritableDbHandlerModels = new(StringComparer.Ordinal)
    {
        "post", "category", "product", "stock", "inventory", "inventorySale",
        "vitalReading", "inventoryStock", "productShelf", "shelf", "stockCount",
        "stockCountLine", "expense", "expenseItem", "bulkPrice", "coupon",
        "deliveryFee", "featuredProduct", "brand", "vendor", "productVendor",
        "activeIngredient", "healthConcern", "advertext", "heavilyDiscountedProduct",
    };
    private static readonly IReadOnlyDictionary<string, string[]> OfflineWriteFields =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["category"] = ["name", "description", "image"],
            ["brand"] = ["name", "order"],
            ["activeIngredient"] = ["name"],
            ["healthConcern"] = ["name"],
            ["advertext"] = ["text", "order", "active"],
            ["coupon"] = ["code", "discount", "type", "expiresAt", "active"],
            ["deliveryFee"] = ["country", "state", "city", "region", "price"],
            ["vendor"] = ["name", "address"],
            ["productVendor"] = ["productId", "vendorId", "costPrice", "isDefault"],
            ["bulkPrice"] = ["productId", "name", "quantity", "price"],
            ["featuredProduct"] = ["productId"],
            ["heavilyDiscountedProduct"] = ["productId", "creatorId", "approved"],
        };
#endif

    public static Uri CreateUri(string baseUrl, string path)
    {
        if (Uri.TryCreate(path, UriKind.Absolute, out var absolute)
            && (absolute.Scheme == Uri.UriSchemeHttps || absolute.Scheme == Uri.UriSchemeHttp))
            return absolute;

        if (!Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
            throw new InvalidOperationException("Set ApiBaseUrl to an absolute HTTP(S) URL before calling the API.");

        return new Uri(baseUri, path.TrimStart('/'));
    }

    public static async Task<HttpResponseMessage> SendAsync<T>(
        HttpMethod method,
        Uri uri,
        T? body,
        CancellationToken cancellationToken = default,
        bool useLocalData = true,
        bool bypassCache = false)
    {
        HttpResponseMessage response;
        string? cacheKey = method == HttpMethod.Get ? GetApiResponseCacheKey(uri) : null;
        var cacheVersion = Interlocked.Read(ref _apiResponseCacheVersion);
        SemaphoreSlim? cacheGate = null;
        var cacheGateAcquired = false;
        try
        {
            if (cacheKey is not null)
            {
                cacheGate = ApiResponseGates.GetOrAdd(cacheKey, _ => new SemaphoreSlim(1, 1));
                await cacheGate.WaitAsync(cancellationToken);
                cacheGateAcquired = true;
                if (!bypassCache && TryGetCachedApiResponse(cacheKey, out var cachedResponse))
                    return CreateCachedApiResponse(uri, cachedResponse);
                if (!bypassCache && CanPersistPublicCatalogResponse(uri))
                {
                    var persistedResponse = await TryReadPersistentApiResponseAsync(cacheKey, cancellationToken);
                    if (persistedResponse is not null
                        && cacheVersion == Interlocked.Read(ref _apiResponseCacheVersion))
                    {
                        StoreCachedApiResponse(cacheKey, persistedResponse);
                        StartPersistentApiResponseRefresh(uri, cacheKey);
                        return CreateCachedApiResponse(uri, persistedResponse);
                    }
                }
            }

            response = await SendRequestWithRetriesAsync(
                method, uri, body, cancellationToken, useLocalData, cacheKey is not null);
            response = await ProcessSuccessfulResponseAsync(method, uri, response, cancellationToken);
            if (cacheKey is not null)
                await CacheApiResponseAsync(cacheKey, uri, response, cancellationToken, cacheVersion);
            else if (method != HttpMethod.Get && IsRouteDataMutation(uri))
            {
                InvalidateApiResponseCache();
#if INVENTORY_LOCAL_DB
                if (DesktopDataModeState.Mode != DesktopDataMode.Offline)
                    await DesktopSyncDatabase.ClearApiResponsesAsync();
#endif
            }
            return response;
        }
        catch (ApiResponseException exception)
        {
            var message = TranslateFailure(exception.StatusCode, exception.ResponseBody);
            NotifyFailure(exception.StatusCode, message);
            throw new HttpRequestException(message, exception, exception.StatusCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            var message = TranslateFailure(
                (exception as HttpRequestException)?.StatusCode,
                exception.Message,
                exception);
            NotifyFailure((exception as HttpRequestException)?.StatusCode, message);
            throw new HttpRequestException(message, exception, (exception as HttpRequestException)?.StatusCode);
        }
        finally
        {
            if (cacheGateAcquired)
                cacheGate!.Release();
        }
    }

    private static async Task<HttpResponseMessage> SendRequestWithRetriesAsync<T>(
        HttpMethod method,
        Uri uri,
        T? body,
        CancellationToken cancellationToken,
        bool useLocalData,
        bool retryTransientFailures)
    {
        var maximumAttempts = retryTransientFailures ? 3 : 1;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SendCoreAsync(method, uri, body, cancellationToken, useLocalData);
            }
            catch (ApiResponseException exception) when (
                attempt < maximumAttempts
                && exception.StatusCode is { } statusCode
                && (int)statusCode >= 500)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
            }
            catch (HttpRequestException exception) when (
                attempt < maximumAttempts
                && (exception.StatusCode is null || (int)exception.StatusCode.GetValueOrDefault() >= 500))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
            }
            catch (TaskCanceledException) when (
                retryTransientFailures && attempt < maximumAttempts && !cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
            }
        }
    }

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

    private sealed record CachedApiResponse(
        byte[] Body,
        Dictionary<string, string[]> ContentHeaders,
        HttpStatusCode StatusCode,
        DateTimeOffset ExpiresAtUtc);

    private sealed record PersistentCachedApiResponse(
        byte[] Body,
        Dictionary<string, string[]> ContentHeaders,
        HttpStatusCode StatusCode,
        DateTimeOffset StoredAtUtc);

    private static async Task<HttpResponseMessage> SendCoreAsync<T>(
        HttpMethod method,
        Uri uri,
        T? body,
        CancellationToken cancellationToken,
        bool useLocalData)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null)
            request.Content = JsonContent.Create(body);

#if INVENTORY_LOCAL_DB
        var isCatalog = IsCatalogProductQuery(uri);
        var managedDesktopData = IsManagedDesktopDataUri(uri);
        var isOfflineMode = (isCatalog || managedDesktopData)
            && DesktopDataModeState.Mode == DesktopDataMode.Offline;
        var forceOnline = !useLocalData || (isCatalog || managedDesktopData) && !isOfflineMode;

        var requestBody = method == HttpMethod.Get || request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);
        if (isOfflineMode)
        {
            if (method == HttpMethod.Get)
            {
                var cached = await DesktopSyncDatabase.GetApiResponseAsync(GetDesktopCacheKey(uri));
                var localContent = await GetLocalDatabaseResponseAsync(uri) ?? cached?.Content;
                if (localContent is null)
                    throw new InvalidOperationException(
                        $"No local data is available for {uri.AbsolutePath}. Connect online and sync or load this data first.");

                var localResponse = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(localContent, Encoding.UTF8, cached?.ContentType ?? "application/json"),
                    RequestMessage = request,
                };
                localResponse.Headers.Add("X-App-Data-Source", "local");
                return localResponse;
            }

            var localRecord = await TrySaveOfflineDbHandlerMutationAsync(method, uri, requestBody);
            if (localRecord is not null)
            {
                var localResponse = new HttpResponseMessage(HttpStatusCode.Accepted)
                {
                    Content = new StringContent(localRecord, Encoding.UTF8, "application/json"),
                    RequestMessage = request,
                };
                localResponse.Headers.Add("X-App-Data-Source", "local-pending-sync");
                return localResponse;
            }

            throw new InvalidOperationException(
                $"This {method.Method} action is not available offline yet. Switch to Online mode to continue.");
        }

        if (method == HttpMethod.Get && !forceOnline)
        {
            var localData = await GetLocalDatabaseResponseAsync(uri);
            if (localData is not null)
            {
                var localResponse = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(localData, Encoding.UTF8, "application/json"),
                    RequestMessage = request,
                };
                localResponse.Headers.Add("X-App-Data-Source", "local");
                return localResponse;
            }
        }

        HttpResponseMessage response;
        try
        {
            response = await HttpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException
            || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            if (forceOnline)
                throw;

            if (method == HttpMethod.Get)
            {
                var cached = await DesktopSyncDatabase.GetApiResponseAsync(GetDesktopCacheKey(uri));
                var cachedContent = cached?.Content ?? await GetLocalDatabaseResponseAsync(uri);
                if (cachedContent is null)
                    throw;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(cachedContent, Encoding.UTF8, cached?.ContentType ?? "application/json"),
                    RequestMessage = request,
                };
            }

            var localRecord = await TrySaveOfflineDbHandlerMutationAsync(method, uri, requestBody);
            if (localRecord is not null)
            {
                var localResponse = new HttpResponseMessage(HttpStatusCode.Accepted)
                {
                    Content = new StringContent(localRecord, Encoding.UTF8, "application/json"),
                    RequestMessage = request,
                };
                localResponse.Headers.Add("X-App-Data-Source", "local-pending-sync");
                return localResponse;
            }
            throw;
        }
#else
        var response = await HttpClient.SendAsync(request, cancellationToken);
#endif
#if INVENTORY_LOCAL_DB
        if (response.IsSuccessStatusCode)
        {
            if (method != HttpMethod.Get)
                await PersistSuccessfulMutationAsync(method, uri, response, cancellationToken);

            if (method == HttpMethod.Get
                && (!forceOnline || managedDesktopData || IsCatalogProductQuery(uri))
                && response.Content.Headers.ContentType?.MediaType is string mediaType
                && (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
                    || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase)))
            {
                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                await DesktopSyncDatabase.SaveApiResponseAsync(
                    GetDesktopCacheKey(uri),
                    content,
                    mediaType);
            }
            return response;
        }
#else
        if (response.IsSuccessStatusCode)
            return response;
#endif

        var statusCode = response.StatusCode;
        var detail = await response.Content.ReadAsStringAsync(cancellationToken);
        response.Dispose();
        throw new ApiResponseException(statusCode, detail);
    }

    public static Task<T> ReadJsonAsync<T>(HttpContent content, CancellationToken cancellationToken = default) =>
        ReadJsonAsync<T>(content, JsonOptions, cancellationToken);

    public static async Task<T> ReadJsonAsync<T>(
        HttpContent content,
        JsonSerializerOptions options,
        CancellationToken cancellationToken = default,
        bool notifyFailures = true)
    {
        var payload = await content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(payload))
        {
            const string message = "The server returned an empty response. Please try again.";
            NotifyOrMarkFailure(null, message, notifyFailures);
            throw new JsonException(message);
        }

        try
        {
            var result = await Task.Run(
                () => JsonSerializer.Deserialize<T>(payload, options),
                cancellationToken);
            if (result is not null)
                return result;
        }
        catch (JsonException exception)
        {
            const string message = "The server returned data that couldn't be processed. Please try again.";
            NotifyOrMarkFailure(null, message, notifyFailures);
            throw new JsonException(message, exception);
        }

        const string invalidMessage = "The server returned data that couldn't be processed. Please try again.";
        NotifyOrMarkFailure(null, invalidMessage, notifyFailures);
        throw new JsonException(invalidMessage);
    }

    private static void NotifyOrMarkFailure(HttpStatusCode? statusCode, string message, bool notify)
    {
        if (notify)
            NotifyFailure(statusCode, message);
        else
            MarkCurrentRequestScopeFailed();
    }

    public static async Task<HttpResponseMessage> SendFileAsync(
        HttpMethod method,
        Uri uri,
        FileResult file,
        IReadOnlyDictionary<string, string> fields,
        CancellationToken cancellationToken = default)
    {
        await using var fileStream = await file.OpenReadAsync();
        using var content = new MultipartFormDataContent();
        foreach (var field in fields)
            content.Add(new StringContent(field.Value), field.Key);

        var fileContent = new StreamContent(fileStream);
        if (MediaTypeHeaderValue.TryParse(file.ContentType, out var mediaType))
            fileContent.Headers.ContentType = mediaType;
        content.Add(fileContent, "file", file.FileName);
        using var request = new HttpRequestMessage(method, uri) { Content = content };
        HttpResponseMessage response;
        try
        {
            response = await HttpClient.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            var message = TranslateFailure(null, exception.Message, exception);
            NotifyFailure(null, message);
            throw new HttpRequestException(message, exception);
        }

        if (response.IsSuccessStatusCode)
        {
            response = await ProcessSuccessfulResponseAsync(method, uri, response, cancellationToken);
            if (method != HttpMethod.Get && IsRouteDataMutation(uri))
            {
                InvalidateApiResponseCache();
#if INVENTORY_LOCAL_DB
                if (DesktopDataModeState.Mode != DesktopDataMode.Offline)
                    await DesktopSyncDatabase.ClearApiResponsesAsync();
#endif
            }
            return response;
        }

        var statusCode = response.StatusCode;
        var detail = await response.Content.ReadAsStringAsync(cancellationToken);
        response.Dispose();
        var translated = TranslateFailure(statusCode, detail);
        NotifyFailure(statusCode, translated);
        throw new HttpRequestException(translated, null, statusCode);
    }

    private static async Task<HttpResponseMessage> ProcessSuccessfulResponseAsync(
        HttpMethod method,
        Uri uri,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string? responseBody = null;
        if (ShouldInspectSuccessfulBody(method, uri, response))
        {
            responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (TryGetBackendError(responseBody, out var backendError))
            {
                response.Dispose();
                var message = TranslateFailure(HttpStatusCode.InternalServerError, backendError);
                NotifyFailure(HttpStatusCode.InternalServerError, message);
                throw new HttpRequestException(message, null, HttpStatusCode.InternalServerError);
            }
        }

        if (ShouldNotifyOperationSuccess(method, uri))
        {
            var isPendingOfflineSync = response.Headers.TryGetValues("X-App-Data-Source", out var dataSources)
                && dataSources.Contains("local-pending-sync", StringComparer.OrdinalIgnoreCase);
            var description = isPendingOfflineSync
                ? "Saved on this device and will sync when you're online."
                : TryGetBackendMessage(responseBody) ?? GetGenericSuccessDescription(method, uri);
            NotifyUser(GetOperationTitle(method, uri), description);
        }

        return response;
    }

    private static bool ShouldInspectSuccessfulBody(
        HttpMethod method,
        Uri uri,
        HttpResponseMessage response)
    {
        var isLegacyStockRoute = uri.AbsolutePath.EndsWith("/api/stock", StringComparison.OrdinalIgnoreCase);
        var isJson = response.Content.Headers.ContentType?.MediaType is string mediaType
            && (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
                || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));
        return isJson
            && (method != HttpMethod.Get || isLegacyStockRoute)
            && (response.Content.Headers.ContentLength is not long length || length <= 128 * 1024);
    }

    private static bool TryGetBackendError(string payload, out string? message)
    {
        message = null;
        try
        {
            using var document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return false;

            if (TryGetStringProperty(document.RootElement, "error", out message)
                && !string.IsNullOrWhiteSpace(message))
                return true;

            if (document.RootElement.TryGetProperty("success", out var success)
                && success.ValueKind == JsonValueKind.False)
            {
                TryGetStringProperty(document.RootElement, "message", out message);
                return true;
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return false;
    }

    private static string? TryGetBackendMessage(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
            return null;

        try
        {
            using var document = JsonDocument.Parse(payload);
            return TryGetStringProperty(document.RootElement, "message", out var message)
                && !string.IsNullOrWhiteSpace(message)
                    ? message
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryGetStringProperty(JsonElement element, string name, out string? value)
    {
        value = null;
        if (element.ValueKind != JsonValueKind.Object)
            return false;

        foreach (var property in element.EnumerateObject())
        {
            if (!property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                continue;

            value = property.Value.ValueKind == JsonValueKind.String
                ? property.Value.GetString()
                : null;
            return value is not null;
        }

        return false;
    }

    private static bool ShouldNotifyOperationSuccess(HttpMethod method, Uri uri)
    {
        if (method == HttpMethod.Get || method == HttpMethod.Head)
            return false;

        var path = uri.AbsolutePath;
        return !path.EndsWith("/api/visit", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith("/api/inventory/sales/sync", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith("/api/inventory/count/sync", StringComparison.OrdinalIgnoreCase)
            && !(method == HttpMethod.Post
                && path.EndsWith("/api/desktop-sync", StringComparison.OrdinalIgnoreCase))
            && !path.EndsWith("/api/products/search-batch", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith("/api/products/parse-prescription", StringComparison.OrdinalIgnoreCase)
            && !path.EndsWith("/api/sheet/search", StringComparison.OrdinalIgnoreCase);
    }

    private static string GetOperationTitle(HttpMethod method, Uri uri)
    {
        var path = uri.AbsolutePath;
        if (path.EndsWith("/api/auth/register", StringComparison.OrdinalIgnoreCase))
            return "Account created";
        if (path.Contains("/inventory/sales", StringComparison.OrdinalIgnoreCase))
            return method == HttpMethod.Delete ? "Sale deleted" : "Sale saved";
        if (path.Contains("/inventory/stock-count", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/inventory/count", StringComparison.OrdinalIgnoreCase))
            return method == HttpMethod.Delete ? "Count deleted" : "Count saved";
        if (path.Contains("/inventory/stock", StringComparison.OrdinalIgnoreCase)
            || path.EndsWith("/api/stock", StringComparison.OrdinalIgnoreCase))
            return method == HttpMethod.Delete ? "Stock deleted" : "Stock updated";
        if (path.EndsWith("/api/expenses", StringComparison.OrdinalIgnoreCase))
            return method == HttpMethod.Delete ? "Expense deleted" : "Expense saved";
        if (path.EndsWith("/api/vitals", StringComparison.OrdinalIgnoreCase))
            return "Vitals saved";

        return method == HttpMethod.Delete
            ? "Deleted successfully"
            : method == HttpMethod.Put || method == HttpMethod.Patch
                ? "Updated successfully"
                : "Saved successfully";
    }

    private static string GetGenericSuccessDescription(HttpMethod method, Uri uri) =>
        uri.AbsolutePath.EndsWith("/api/auth/register", StringComparison.OrdinalIgnoreCase)
            ? "Your account is ready."
            : method == HttpMethod.Delete
                ? "The item was removed."
                : "Your changes were saved.";

    private static string TranslateFailure(HttpStatusCode? statusCode, string? detail, Exception? exception = null)
    {
        var serverMessage = ExtractBackendMessage(detail);
        if (statusCode == HttpStatusCode.Unauthorized)
        {
            if (ContainsAny(serverMessage, "credential", "password", "CredentialsSignin"))
                return "The email or phone number and password were not accepted. Check them and try again.";
            return "You are not signed in or your session has expired. Please sign in and try again.";
        }
        if (statusCode == HttpStatusCode.Forbidden)
            return "You are not authorized to perform this action.";
        if (statusCode == HttpStatusCode.BadRequest)
        {
            if (ContainsAny(serverMessage, "already exists", "already taken", "duplicate"))
                return "A record with these details already exists.";
            if (ContainsAny(serverMessage, "not found", "no longer available"))
                return "The selected item could not be found. Refresh and try again.";
            if (ContainsAny(serverMessage, "required", "provide", "select", "enter"))
                return "Complete the required information and try again.";
            return "Please check the information and try again.";
        }
        if (statusCode == HttpStatusCode.NotFound)
            return "The requested item could not be found. Refresh and try again.";
        if (statusCode == HttpStatusCode.Conflict)
            return "This item has changed or already exists. Refresh and try again.";
        if (statusCode == HttpStatusCode.RequestEntityTooLarge)
            return "The selected file or request is too large.";
        if (statusCode == HttpStatusCode.UnsupportedMediaType)
            return "This file type is not supported.";
        if (statusCode == HttpStatusCode.UnprocessableEntity)
            return "The information could not be processed. Review it and try again.";
        if (statusCode == HttpStatusCode.RequestTimeout)
            return "The server took too long to respond. Check your connection and try again.";
        if ((int?)statusCode == 429)
            return "Too many requests. Wait a moment and try again.";
        if (statusCode == HttpStatusCode.ServiceUnavailable || (int?)statusCode == 502 || (int?)statusCode == 503 || (int?)statusCode == 504)
            return "This service is temporarily unavailable. Please try again later.";
        if ((int?)statusCode >= 500)
            return "The server could not complete your request. Please try again later.";

        if (exception is TaskCanceledException or TimeoutException)
            return "The server took too long to respond. Check your connection and try again.";
        if (exception is InvalidOperationException
            && ContainsAny(exception.Message, "offline", "local data", "online mode"))
            return "This action is unavailable offline. Reconnect and try again.";
        if (exception is HttpRequestException or TaskCanceledException)
            return "Unable to connect to the service. Check your network and try again.";
        return "The request could not be completed. Please try again.";
    }

    private static string? ExtractBackendMessage(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
            return null;

        try
        {
            using var document = JsonDocument.Parse(detail);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (TryGetStringProperty(document.RootElement, "error", out var error))
                    return error;
                if (TryGetStringProperty(document.RootElement, "message", out var message))
                    return message;
                if (TryGetStringProperty(document.RootElement, "detail", out var detailMessage))
                    return detailMessage;
            }
        }
        catch (JsonException)
        {
            return detail;
        }

        return detail;
    }

    private static bool ContainsAny(string? value, params string[] terms) =>
        value is not null && terms.Any(term => value.Contains(term, StringComparison.OrdinalIgnoreCase));

    private static void NotifyFailure(HttpStatusCode? statusCode, string message)
    {
        MarkCurrentRequestScopeFailed();
        var title = statusCode switch
        {
            HttpStatusCode.Unauthorized => "Sign-in required",
            HttpStatusCode.Forbidden => "Access denied",
            HttpStatusCode.NotFound => "Not found",
            HttpStatusCode.Conflict => "Conflict",
            HttpStatusCode.RequestTimeout => "Request timed out",
            _ when (int?)statusCode >= 500 => "Service unavailable",
            _ when statusCode is null && ContainsAny(message, "too long", "timed out") => "Request timed out",
            _ when statusCode is null && ContainsAny(message, "connect", "network") => "Connection problem",
            _ => "Request failed",
        };
        NotifyUser(title, message);
    }

    private static void NotifyUser(string title, string description) =>
        UserNotificationRequested?.Invoke(title, description);

    internal static ApiRequestScope BeginRequestScope()
    {
        var scope = new ApiRequestScope(CurrentRequestScope.Value);
        CurrentRequestScope.Value = scope;
        return scope;
    }

    internal static bool CurrentRequestHasFailed => CurrentRequestScope.Value?.HasFailures ?? false;

    internal static void MarkCurrentRequestScopeFailed() =>
        CurrentRequestScope.Value?.MarkFailed();

    internal sealed class ApiRequestScope : IDisposable
    {
        private readonly ApiRequestScope? _previous;
        private int _hasFailures;

        internal ApiRequestScope(ApiRequestScope? previous) => _previous = previous;

        public bool HasFailures => Volatile.Read(ref _hasFailures) != 0;

        internal void MarkFailed() => Interlocked.Exchange(ref _hasFailures, 1);

        public void Dispose()
        {
            if (ReferenceEquals(CurrentRequestScope.Value, this))
                CurrentRequestScope.Value = _previous;
        }
    }

    private sealed class ApiResponseException : HttpRequestException
    {
        public ApiResponseException(HttpStatusCode statusCode, string responseBody)
            : base("The backend returned an unsuccessful response.", null, statusCode)
        {
            ResponseBody = responseBody;
        }

        public string ResponseBody { get; }
    }

    public static async Task<CommerceChatUser> SignInAsync(
        string baseUrl,
        string identifier,
        string password,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var user = await SignInCoreAsync(baseUrl, identifier, password, cancellationToken);
            NotifyUser("Signed in", "You are now signed in.");
            return user;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            var message = TranslateFailure((exception as HttpRequestException)?.StatusCode, exception.Message, exception);
            NotifyFailure((exception as HttpRequestException)?.StatusCode, message);
            throw new HttpRequestException(message, exception, (exception as HttpRequestException)?.StatusCode);
        }
    }

    private static async Task<CommerceChatUser> SignInCoreAsync(
        string baseUrl,
        string identifier,
        string password,
        CancellationToken cancellationToken)
    {
        var normalizedIdentifier = NormalizeAccountIdentifier(identifier);
        await RestoreRememberedCookiesAsync(baseUrl, cancellationToken);
#if INVENTORY_LOCAL_DB
        if (DesktopDataModeState.Mode == DesktopDataMode.Offline
            || Connectivity.Current.NetworkAccess != NetworkAccess.Internet)
            return await SignInDesktopOfflineAsync(normalizedIdentifier, password, cancellationToken);
#endif
        var csrfUri = CreateUri(baseUrl, "api/auth/csrf");
        using var csrfResponse = await HttpClient.GetAsync(csrfUri, cancellationToken);
        csrfResponse.EnsureSuccessStatusCode();
        var csrf = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<CsrfResponse>(csrfResponse.Content, JsonOptions, cancellationToken)
            ?? throw new JsonException("The sign-in service did not return a CSRF token.");

        var callbackUri = CreateUri(baseUrl, "api/auth/callback/credentials");
        using var callbackContent = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["csrfToken"] = csrf.CsrfToken,
            ["identifier"] = normalizedIdentifier,
            ["password"] = password,
            ["callbackUrl"] = baseUrl,
            ["json"] = "true"
        });
        using var callbackRequest = new HttpRequestMessage(HttpMethod.Post, callbackUri) { Content = callbackContent };
        callbackRequest.Headers.Referrer = CreateUri(baseUrl, string.Empty);
        callbackRequest.Headers.Add("X-Auth-Return-Redirect", "1");
        using var callbackResponse = await HttpClient.SendAsync(callbackRequest, cancellationToken);
        var callbackBody = await callbackResponse.Content.ReadAsStringAsync(cancellationToken);
        if (!callbackResponse.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Sign-in failed ({(int)callbackResponse.StatusCode}): {callbackBody}", null, callbackResponse.StatusCode);
        }

        var callbackUrl = callbackResponse.Headers.Location?.ToString();
        if (string.IsNullOrWhiteSpace(callbackUrl) && !string.IsNullOrWhiteSpace(callbackBody))
        {
            try
            {
                using var callbackDocument = JsonDocument.Parse(callbackBody);
                if (callbackDocument.RootElement.ValueKind == JsonValueKind.Object
                    && callbackDocument.RootElement.TryGetProperty("url", out var urlElement))
                    callbackUrl = urlElement.GetString();
            }
            catch (JsonException)
            {
                // Some Auth.js versions return an empty redirect body on success.
            }
        }
        var decodedCallbackUrl = Uri.UnescapeDataString(callbackUrl ?? string.Empty);
        if (decodedCallbackUrl.Contains("error=CredentialsSignin", StringComparison.OrdinalIgnoreCase))
            throw new HttpRequestException("The email address or phone number or password is incorrect.", null, HttpStatusCode.Unauthorized);
        if (decodedCallbackUrl.Contains("error=", StringComparison.OrdinalIgnoreCase))
            throw new HttpRequestException("The sign-in service could not complete your login. Please try again.", null, HttpStatusCode.Unauthorized);

        var sessionUri = CreateUri(baseUrl, "api/auth/session");
        using var sessionResponse = await HttpClient.GetAsync(sessionUri, cancellationToken);
        if (!sessionResponse.IsSuccessStatusCode)
            throw new HttpRequestException($"Unable to load the signed-in session ({(int)sessionResponse.StatusCode}).", null, sessionResponse.StatusCode);
        var session = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<AuthSession>(sessionResponse.Content, JsonOptions, cancellationToken)
            ?? throw new JsonException("The sign-in service returned an invalid session.");
        if (string.IsNullOrWhiteSpace(session.User?.Id))
            throw new HttpRequestException("The credentials were not accepted by the sign-in service.");
        await SaveRememberedCookiesAsync(baseUrl, cancellationToken);
#if INVENTORY_LOCAL_DB
        await SaveDesktopUserAsync(session.User, cancellationToken, password);
#endif
        return session.User;
    }

    private static string NormalizeAccountIdentifier(string identifier)
    {
        var trimmed = identifier.Trim();
        if (trimmed.Contains('@'))
            return trimmed.ToLowerInvariant();

        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        if (digits.Length == 14 && digits.StartsWith("2340", StringComparison.Ordinal))
            return $"+234{digits.Substring(4)}";
        if (digits.Length == 11 && digits.StartsWith("0", StringComparison.Ordinal))
            return $"+234{digits.Substring(1)}";
        if (digits.Length == 13 && digits.StartsWith("234", StringComparison.Ordinal))
            return $"+{digits}";
        if (digits.Length == 10)
            return $"+234{digits}";
        return digits.Length >= 7 && digits.Length <= 15 ? $"+{digits}" : trimmed;
    }

    public static async Task<CommerceChatUser?> GetSignedInUserAsync(
        string baseUrl,
        CancellationToken cancellationToken = default,
        bool notifyFailures = true)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
                return null;

            await RestoreRememberedCookiesAsync(baseUrl, cancellationToken);
            using var response = await HttpClient.GetAsync(CreateUri(baseUrl, "api/auth/session"), cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                return null;
            if (!response.IsSuccessStatusCode)
            {
                var message = TranslateFailure(response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
                NotifyOrMarkFailure(response.StatusCode, message, notifyFailures);
                throw new HttpRequestException(message, null, response.StatusCode);
            }

            var sessionPayload = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.Equals(sessionPayload.Trim(), "null", StringComparison.OrdinalIgnoreCase))
                return null;

            AuthSession? session;
            try
            {
                using var sessionContent = new StringContent(sessionPayload, Encoding.UTF8, "application/json");
                session = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<AuthSession>(
                    sessionContent,
                    JsonOptions,
                    cancellationToken,
                    notifyFailures: false);
            }
            catch (JsonException exception)
            {
                const string message = "We couldn't verify your sign-in status because the session response was invalid. Check your connection and try again.";
                NotifyOrMarkFailure(null, message, notifyFailures);
                throw new JsonException(message, exception);
            }

            var user = session?.User;
            if (user is null)
                return null;
            if (string.IsNullOrWhiteSpace(user.Id))
            {
                const string message = "We couldn't verify your sign-in because the session didn't include a valid account. Sign in again.";
                NotifyOrMarkFailure(null, message, notifyFailures);
                throw new JsonException(message);
            }
#if INVENTORY_LOCAL_DB
            await SaveDesktopUserAsync(user, cancellationToken);
#endif
            return user;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException exception) when (exception.StatusCode is not null)
        {
            throw;
        }
#if INVENTORY_LOCAL_DB
        catch (HttpRequestException exception) when (
            exception.StatusCode is null && DesktopDataModeState.Mode == DesktopDataMode.Offline)
        {
            var cachedUser = await GetDesktopUserAsync(cancellationToken);
            if (cachedUser is not null)
                return cachedUser;
            throw;
        }
        catch (TaskCanceledException) when (
            !cancellationToken.IsCancellationRequested && DesktopDataModeState.Mode == DesktopDataMode.Offline)
        {
            var cachedUser = await GetDesktopUserAsync(cancellationToken);
            if (cachedUser is not null)
                return cachedUser;
            throw;
        }
#endif
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            var message = TranslateFailure(
                (exception as HttpRequestException)?.StatusCode,
                exception.Message,
                exception);
            NotifyOrMarkFailure(
                (exception as HttpRequestException)?.StatusCode,
                message,
                notifyFailures);
            throw new HttpRequestException(message, exception, (exception as HttpRequestException)?.StatusCode);
        }
    }

    public static async Task SignOutAsync(string baseUrl, CancellationToken cancellationToken = default)
    {
        try
        {
            await SignOutCoreAsync(baseUrl, cancellationToken);
            NotifyUser("Signed out", "You have signed out.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            var message = TranslateFailure((exception as HttpRequestException)?.StatusCode, exception.Message, exception);
            NotifyFailure((exception as HttpRequestException)?.StatusCode, message);
            throw new HttpRequestException(message, exception, (exception as HttpRequestException)?.StatusCode);
        }
    }

    private static async Task SignOutCoreAsync(string baseUrl, CancellationToken cancellationToken)
    {
        using var csrfResponse = await HttpClient.GetAsync(CreateUri(baseUrl, "api/auth/csrf"), cancellationToken);
        csrfResponse.EnsureSuccessStatusCode();
        var csrf = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<CsrfResponse>(csrfResponse.Content, JsonOptions, cancellationToken)
            ?? throw new JsonException("The sign-out service did not return a CSRF token.");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["csrfToken"] = csrf.CsrfToken,
            ["callbackUrl"] = CreateUri(baseUrl, string.Empty).ToString(),
            ["json"] = "true"
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, CreateUri(baseUrl, "api/auth/signout"))
        {
            Content = content
        };
        request.Headers.Referrer = CreateUri(baseUrl, string.Empty);
        request.Headers.Add("X-Auth-Return-Redirect", "1");
        using var response = await HttpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException($"Sign-out failed ({(int)response.StatusCode}): {detail}", null, response.StatusCode);
        }

        if (await GetSignedInUserAsync(baseUrl, cancellationToken, notifyFailures: false) is not null)
            throw new HttpRequestException("The sign-out service did not clear the active session.");
        await RemoveRememberedCookiesAsync(baseUrl);
#if INVENTORY_LOCAL_DB
        SecureStorage.Default.Remove(DesktopUserKey);
        SecureStorage.Default.Remove(DesktopCredentialKey);
        await ClearDesktopUserAsync();
#endif
    }

    public static async Task SetRememberedLoginEnabledAsync(bool enabled)
    {
        if (enabled)
            return;

        await RemoveRememberedCookiesAsync(AppEnvironment.ApiBaseUrl);
#if INVENTORY_LOCAL_DB
        SecureStorage.Default.Remove(DesktopUserKey);
        SecureStorage.Default.Remove(DesktopCredentialKey);
        await ClearDesktopUserAsync();
#endif
    }

    private static async Task RestoreRememberedCookiesAsync(string baseUrl, CancellationToken cancellationToken)
    {
        if (!AppSettings.RememberLastLogin || string.IsNullOrWhiteSpace(baseUrl))
            return;

        var baseUri = CreateUri(baseUrl, string.Empty);
        await RememberedCookieGate.WaitAsync(cancellationToken);
        try
        {
            if (string.Equals(_restoredCookieHost, baseUri.Host, StringComparison.OrdinalIgnoreCase))
                return;

            var stored = await SecureStorage.Default.GetAsync(GetRememberedCookieKey(baseUri.Host));
            if (!string.IsNullOrWhiteSpace(stored))
            {
                var rememberedCookies = JsonSerializer.Deserialize<List<RememberedCookie>>(stored, JsonOptions)
                    ?? throw new JsonException("The saved sign-in session contains invalid cookie data.");
                foreach (var item in rememberedCookies)
                {
                    if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Domain))
                        throw new JsonException("The saved sign-in session contains an invalid cookie.");
                    var cookie = new Cookie(item.Name, item.Value, item.Path, item.Domain)
                    {
                        Expires = item.Expires,
                        Secure = item.Secure,
                        HttpOnly = item.HttpOnly
                    };
                    Cookies.Add(baseUri, cookie);
                }
            }
            _restoredCookieHost = baseUri.Host;
        }
        finally
        {
            RememberedCookieGate.Release();
        }
    }

    private static async Task SaveRememberedCookiesAsync(string baseUrl, CancellationToken cancellationToken)
    {
        if (!AppSettings.RememberLastLogin)
        {
            await RemoveRememberedCookiesAsync(baseUrl);
            return;
        }

        var baseUri = CreateUri(baseUrl, string.Empty);
        var cookies = Cookies.GetCookies(baseUri).Cast<Cookie>()
            .Select(cookie => new RememberedCookie(
                cookie.Name,
                cookie.Value,
                cookie.Domain,
                cookie.Path,
                cookie.Expires,
                cookie.Secure,
                cookie.HttpOnly))
            .ToList();
        var key = GetRememberedCookieKey(baseUri.Host);
        if (cookies.Count == 0)
        {
            SecureStorage.Default.Remove(key);
            return;
        }

        await SecureStorage.Default.SetAsync(key, JsonSerializer.Serialize(cookies, JsonOptions));
        _restoredCookieHost = baseUri.Host;
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static async Task RemoveRememberedCookiesAsync(string baseUrl)
    {
        var baseUri = CreateUri(baseUrl, string.Empty);
        await RememberedCookieGate.WaitAsync();
        try
        {
            SecureStorage.Default.Remove(GetRememberedCookieKey(baseUri.Host));
            if (string.Equals(_restoredCookieHost, baseUri.Host, StringComparison.OrdinalIgnoreCase))
                _restoredCookieHost = null;
        }
        finally
        {
            RememberedCookieGate.Release();
        }
    }

    private static string GetRememberedCookieKey(string host) =>
        RememberedCookieKeyPrefix + host.ToLowerInvariant();

    private sealed record RememberedCookie(
        string Name,
        string Value,
        string Domain,
        string Path,
        DateTime Expires,
        bool Secure,
        bool HttpOnly);

#if INVENTORY_LOCAL_DB
    public static async Task ClearDesktopLoginAsync()
    {
        SecureStorage.Default.Remove(DesktopUserKey);
        SecureStorage.Default.Remove(DesktopCredentialKey);
        await ClearDesktopUserAsync();
    }

    private static async Task<CommerceChatUser> SignInDesktopOfflineAsync(
        string normalizedIdentifier,
        string password,
        CancellationToken cancellationToken)
    {
        var user = await GetDesktopUserAsync(cancellationToken);
        var verifier = await SecureStorage.Default.GetAsync(DesktopCredentialKey);
        var parts = verifier?.Split(':', 2);
        if (user is null
            || (!string.Equals(user.Email.Trim(), normalizedIdentifier, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(NormalizeAccountIdentifier(user.Phone), normalizedIdentifier, StringComparison.Ordinal))
            || parts is not { Length: 2 }
            || !Convert.TryFromBase64String(parts[0], new byte[16], out var saltLength)
            || saltLength != 16)
            throw new HttpRequestException("Offline sign-in is available on this device after this account has signed in online.");

        var salt = Convert.FromBase64String(parts[0]);
        byte[] savedHash;
        try
        {
            savedHash = Convert.FromBase64String(parts[1]);
        }
        catch (FormatException)
        {
            throw new HttpRequestException("The saved desktop sign-in needs to be refreshed while online.");
        }

        if (salt.Length != 16 || savedHash.Length != 32)
            throw new HttpRequestException("The saved desktop sign-in needs to be refreshed while online.");

        var candidate = Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);
        if (!CryptographicOperations.FixedTimeEquals(candidate, savedHash))
            throw new HttpRequestException("The email address or password is incorrect.", null, HttpStatusCode.Unauthorized);

        await DesktopSyncDatabase.SetUserAsync(user.Id);
        _desktopCacheIdentity = user.Id;
        return user;
    }

    private static async Task SaveDesktopUserAsync(
        CommerceChatUser user,
        CancellationToken cancellationToken,
        string? password = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await SecureStorage.Default.SetAsync(DesktopUserKey, JsonSerializer.Serialize(user, JsonOptions));
        if (password is not null)
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            var passwordHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 120_000, HashAlgorithmName.SHA256, 32);
            await SecureStorage.Default.SetAsync(DesktopCredentialKey,
                $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(passwordHash)}");
        }
        _desktopCacheIdentity = user.Id;
        await DesktopSyncDatabase.SetUserAsync(user.Id);
    }

    private static async Task<CommerceChatUser?> GetDesktopUserAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var value = await SecureStorage.Default.GetAsync(DesktopUserKey);
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var user = JsonSerializer.Deserialize<CommerceChatUser>(value, JsonOptions);
        if (!string.IsNullOrWhiteSpace(user?.Id))
            _desktopCacheIdentity = user.Id;
        return user;
    }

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

    private static bool HasRequiredFields(string modelName, JsonObject record)
    {
        string[] requiredFields = modelName switch
        {
            "category" or "brand" or "activeIngredient" or "healthConcern" or "vendor" => new[] { "name" },
            "advertext" => new[] { "text" },
            "coupon" => new[] { "code", "discount" },
            "deliveryFee" => new[] { "price" },
            "productVendor" => new[] { "productId", "vendorId", "costPrice" },
            "bulkPrice" => new[] { "productId", "name", "quantity", "price" },
            "featuredProduct" => new[] { "productId" },
            "heavilyDiscountedProduct" => new[] { "productId", "creatorId" },
            _ => Array.Empty<string>(),
        };
        return requiredFields.All(field =>
        {
            var value = record[field];
            return value is not null
                && (value is not JsonValue scalar
                    || !scalar.TryGetValue<string>(out var text)
                    || !string.IsNullOrWhiteSpace(text));
        });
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
#endif

    private sealed class CsrfResponse
    {
        public string CsrfToken { get; set; } = string.Empty;
    }

    private sealed class AuthSession
    {
        public CommerceChatUser? User { get; set; }
    }
}

public sealed class AccountUpgradeRequest
{
    public string UserId { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string VerificationStatus { get; set; } = "pending";
    public string ProfessionalType { get; set; } = string.Empty;
    public string RegNumber { get; set; } = string.Empty;
    public string FacilityName { get; set; } = string.Empty;
    public string FacilityAddress { get; set; } = string.Empty;
    public string FacilityRegNumber { get; set; } = string.Empty;
}

public sealed class ShippingAddress
{
    public string UserId { get; set; } = string.Empty;
    public string Country { get; set; } = "Nigeria";
    public string State { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Zip { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
}

public sealed class AdminUserRecord
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Role { get; set; } = "customer";
    public string VerificationStatus { get; set; } = "unverified";
    public string AvatarUrl { get; set; } = string.Empty;
    public List<string> StaffPermissions { get; set; } = [];
    public DateTime CreatedAt { get; set; }
    public string ProfessionalType { get; set; } = string.Empty;
    public string RegNumber { get; set; } = string.Empty;
    public string FacilityName { get; set; } = string.Empty;
    public string FacilityRegNumber { get; set; } = string.Empty;
}

public sealed class BulkImportResult
{
    public int Created { get; set; }
    public int Updated { get; set; }
    public List<string> Errors { get; set; } = [];
}

public sealed class AdvertText
{
    public string Id { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public int Order { get; set; }
    public bool Active { get; set; } = true;
}
