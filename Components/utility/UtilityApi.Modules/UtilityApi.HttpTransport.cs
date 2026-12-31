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

            if (StartupRoutePreRenderContext.Value
                && Volatile.Read(ref _startupRoutePreparationInProgress) != 0)
            {
                await Volatile.Read(ref _startupRoutePreparationCompleted).Task.WaitAsync(cancellationToken);
            }

            response = await SendRequestWithRetriesAsync(
                method, uri, body, cancellationToken, useLocalData, cacheKey is not null);
            response = await ProcessSuccessfulResponseAsync(method, uri, response, cancellationToken);
            if (cacheKey is not null)
                await CacheApiResponseAsync(cacheKey, uri, response, cancellationToken, cacheVersion);
            else if (method != HttpMethod.Get && IsRouteDataMutation(uri))
            {
                InvalidateApiResponseCache(uri);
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
}
