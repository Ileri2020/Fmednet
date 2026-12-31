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
}
