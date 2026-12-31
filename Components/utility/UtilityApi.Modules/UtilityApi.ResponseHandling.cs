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
                InvalidateApiResponseCache(uri);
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

    internal static void MarkCurrentRequestScopeFailed() =>
        CurrentRequestScope.Value?.MarkFailed();
}
