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
}
#endif
