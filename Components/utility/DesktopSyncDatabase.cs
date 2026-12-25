using SQLite;
using Microsoft.Maui.Storage;

namespace EEE.Components.Utility;

public sealed class DesktopSyncRecord
{
    [PrimaryKey, AutoIncrement]
    public int RowId { get; set; }
    public string ModelName { get; set; } = string.Empty;
    public string RecordId { get; set; } = string.Empty;
    [Ignore]
    public string CurrentJson { get; set; } = string.Empty;
    [Ignore]
    public string? BaseJson { get; set; }
    [Ignore]
    public string? RemoteJson { get; set; }
    public string CurrentCiphertext { get; set; } = string.Empty;
    public string? BaseCiphertext { get; set; }
    public string? RemoteCiphertext { get; set; }
    public string SyncState { get; set; } = "clean";
}

public sealed class DesktopApiResponse
{
    [PrimaryKey]
    public string CacheKey { get; set; } = string.Empty;
    [Ignore]
    public string Content { get; set; } = string.Empty;
    public string ContentCiphertext { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/json";
    public DateTime CachedAtUtc { get; set; }
}

public sealed class DesktopSyncModelState
{
    [PrimaryKey]
    public string ModelName { get; set; } = string.Empty;
    public int RemoteCount { get; set; }
    public int ConflictCount { get; set; }
    public DateTime SyncedAtUtc { get; set; }
}

public static class DesktopSyncDatabase
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static SQLiteAsyncConnection? _connection;
    private static string? _activeUserId;
    private static bool _sqliteProviderInitialized;
#if ANDROID_INVENTORY_APP
    private static byte[]? _encryptionKey;
#endif

    public static async Task ClearUserContextAsync()
    {
        await Gate.WaitAsync();
        try
        {
            _connection = null;
            _activeUserId = null;
#if ANDROID_INVENTORY_APP
            _encryptionKey = null;
#endif
        }
        finally
        {
            Gate.Release();
        }
    }

    public static async Task SetUserAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new ArgumentException("A signed-in user ID is required for the local database.", nameof(userId));

        await Gate.WaitAsync();
        try
        {
            await ConfigureUserConnectionAsync(userId);
        }
        finally
        {
            Gate.Release();
        }
    }

    public static async Task<DesktopApiResponse?> GetApiResponseAsync(string cacheKey)
    {
        var db = await GetConnectionAsync();
        var response = await db.FindAsync<DesktopApiResponse>(cacheKey);
        if (response is not null)
            response.Content = Unprotect(response.ContentCiphertext);
        return response;
    }

    public static async Task SaveApiResponseAsync(string cacheKey, string content, string contentType)
    {
        var db = await GetConnectionAsync();
        await db.InsertOrReplaceAsync(new DesktopApiResponse
        {
            CacheKey = cacheKey,
            ContentCiphertext = Protect(content),
            ContentType = contentType,
            CachedAtUtc = DateTime.UtcNow,
        });
    }

    public static async Task<bool> HasModelSnapshotAsync(string modelName)
    {
        var db = await GetConnectionAsync();
        return await db.FindAsync<DesktopSyncModelState>(modelName) is not null;
    }

    public static async Task<DesktopSyncModelState?> GetModelStateAsync(string modelName)
    {
        var db = await GetConnectionAsync();
        return await db.FindAsync<DesktopSyncModelState>(modelName);
    }

    public static async Task<DateTime?> GetLatestModelSyncAtUtcAsync()
    {
        var db = await GetConnectionAsync();
        var state = await db.Table<DesktopSyncModelState>()
            .OrderByDescending(item => item.SyncedAtUtc)
            .FirstOrDefaultAsync();
        return state?.SyncedAtUtc;
    }

    public static async Task MarkModelSyncedAsync(string modelName, int remoteCount, int conflictCount)
    {
        var db = await GetConnectionAsync();
        await db.InsertOrReplaceAsync(new DesktopSyncModelState
        {
            ModelName = modelName,
            RemoteCount = remoteCount,
            ConflictCount = conflictCount,
            SyncedAtUtc = DateTime.UtcNow,
        });
    }

    public static async Task SaveServerRecordAsync(string modelName, string recordId, string json)
    {
        var existing = (await GetModelRecordsAsync(modelName))
            .FirstOrDefault(record => record.RecordId == recordId);
        await SaveAsync(new DesktopSyncRecord
        {
            RowId = existing?.RowId ?? 0,
            ModelName = modelName,
            RecordId = recordId,
            CurrentJson = json,
            BaseJson = json,
            SyncState = "clean",
        });
    }

    public static async Task DeleteModelRecordAsync(string modelName, string recordId)
    {
        var record = (await GetModelRecordsAsync(modelName))
            .FirstOrDefault(item => item.RecordId == recordId);
        if (record is not null)
            await DeleteAsync(record);
    }

    public static async Task InvalidateModelSnapshotsAsync(IEnumerable<string> modelNames)
    {
        var db = await GetConnectionAsync();
        foreach (var modelName in modelNames.Distinct(StringComparer.Ordinal))
        {
            var state = await db.FindAsync<DesktopSyncModelState>(modelName);
            if (state is not null)
                await db.DeleteAsync(state);
        }
    }

    public static async Task InvalidateAllModelSnapshotsAsync()
    {
        var db = await GetConnectionAsync();
        await db.DeleteAllAsync<DesktopSyncModelState>();
    }

    public static async Task ClearApiResponsesAsync()
    {
        var db = await GetConnectionAsync();
        await db.DeleteAllAsync<DesktopApiResponse>();
    }

    public static async Task<IReadOnlyList<DesktopSyncRecord>> GetModelRecordsAsync(string modelName)
    {
        var db = await GetConnectionAsync();
        var records = await db.Table<DesktopSyncRecord>()
            .Where(record => record.ModelName == modelName)
            .ToListAsync();
        return records.Select(Unprotect).ToArray();
    }

    public static async Task<IReadOnlyList<DesktopSyncRecord>> GetConflictsAsync()
    {
        var db = await GetConnectionAsync();
        var records = await db.Table<DesktopSyncRecord>()
            .Where(record => record.SyncState == "conflict")
            .OrderBy(record => record.ModelName)
            .ToListAsync();
        return records.Select(Unprotect).ToArray();
    }

    public static async Task<int> GetModelCountAsync(string modelName)
    {
        var db = await GetConnectionAsync();
        return await db.Table<DesktopSyncRecord>()
            .Where(record => record.ModelName == modelName && record.SyncState != "deleted")
            .CountAsync();
    }

    public static async Task SaveAsync(DesktopSyncRecord record)
    {
        var db = await GetConnectionAsync();
        await Gate.WaitAsync();
        try
        {
            var existing = await db.Table<DesktopSyncRecord>()
                .Where(item => item.ModelName == record.ModelName && item.RecordId == record.RecordId)
                .FirstOrDefaultAsync();
            if (existing is null)
                await db.InsertAsync(Protect(record));
            else
            {
                record.RowId = existing.RowId;
                await db.UpdateAsync(Protect(record));
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    public static async Task DeleteAsync(DesktopSyncRecord record)
    {
        var db = await GetConnectionAsync();
        await db.DeleteAsync(record);
    }

    private static async Task<SQLiteAsyncConnection> GetConnectionAsync()
    {
        await Gate.WaitAsync();
        try
        {
            var userId = CommerceSessionState.CurrentUser?.Id;
            if (string.IsNullOrWhiteSpace(userId))
                userId = _activeUserId ?? "public";
            await ConfigureUserConnectionAsync(userId);
            return _connection
                ?? throw new InvalidOperationException("The desktop database connection was not initialized.");
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task ConfigureUserConnectionAsync(string userId)
    {
        if (_connection is not null && string.Equals(_activeUserId, userId, StringComparison.Ordinal))
            return;

#if ANDROID_INVENTORY_APP
        await LoadEncryptionKeyAsync(userId);
#endif
        var fileId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(userId)));
        var path = Path.Combine(FileSystem.AppDataDirectory, $"{AppEnvironment.AppSlug}-desktop-v2-{fileId}.db3");
        if (!_sqliteProviderInitialized)
        {
            SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
            _sqliteProviderInitialized = true;
        }
        _connection = new SQLiteAsyncConnection(path);
        await _connection.CreateTableAsync<DesktopSyncRecord>();
        await _connection.CreateTableAsync<DesktopApiResponse>();
        await _connection.CreateTableAsync<DesktopSyncModelState>();
        await _connection.ExecuteAsync(
            "CREATE UNIQUE INDEX IF NOT EXISTS IX_DesktopSyncRecord_Model_Record ON DesktopSyncRecord (ModelName, RecordId)");
        _activeUserId = userId;
    }

#if ANDROID_INVENTORY_APP
    private static async Task LoadEncryptionKeyAsync(string userId)
    {
        var keyId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(userId)));
        var storageKey = $"{AppEnvironment.AppSlug}.inventory-db-key.v1.{keyId}";
        var storedKey = await SecureStorage.Default.GetAsync(storageKey);
        if (storedKey is not null)
        {
            _encryptionKey = Convert.FromBase64String(storedKey);
            if (_encryptionKey.Length == 32)
                return;

            throw new System.Security.Cryptography.CryptographicException(
                "The local inventory database encryption key is invalid. Sign in again while online.");
        }

        _encryptionKey = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        await SecureStorage.Default.SetAsync(storageKey, Convert.ToBase64String(_encryptionKey));
    }
#endif

    private static DesktopSyncRecord Protect(DesktopSyncRecord record)
    {
        record.CurrentCiphertext = Protect(record.CurrentJson);
        record.BaseCiphertext = record.BaseJson is null ? null : Protect(record.BaseJson);
        record.RemoteCiphertext = record.RemoteJson is null ? null : Protect(record.RemoteJson);
        return record;
    }

    private static DesktopSyncRecord Unprotect(DesktopSyncRecord record)
    {
        record.CurrentJson = Unprotect(record.CurrentCiphertext);
        record.BaseJson = record.BaseCiphertext is null ? null : Unprotect(record.BaseCiphertext);
        record.RemoteJson = record.RemoteCiphertext is null ? null : Unprotect(record.RemoteCiphertext);
        return record;
    }

    private static string Protect(string value)
    {
#if WINDOWS
        var protectedBytes = System.Security.Cryptography.ProtectedData.Protect(
            System.Text.Encoding.UTF8.GetBytes(value),
            null,
            System.Security.Cryptography.DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
#elif ANDROID_INVENTORY_APP
        var key = _encryptionKey
            ?? throw new InvalidOperationException("The local inventory database encryption key is unavailable.");
        var nonce = System.Security.Cryptography.RandomNumberGenerator.GetBytes(12);
        var plainBytes = System.Text.Encoding.UTF8.GetBytes(value);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[16];
        using (var aes = new System.Security.Cryptography.AesGcm(key, tag.Length))
            aes.Encrypt(nonce, plainBytes, cipherBytes, tag);
        var encrypted = new byte[nonce.Length + tag.Length + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, encrypted, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, encrypted, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipherBytes, 0, encrypted, nonce.Length + tag.Length, cipherBytes.Length);
        return Convert.ToBase64String(encrypted);
#else
        return value;
#endif
    }

    private static string Unprotect(string value)
    {
#if WINDOWS
        var protectedBytes = Convert.FromBase64String(value);
        var clearBytes = System.Security.Cryptography.ProtectedData.Unprotect(
            protectedBytes,
            null,
            System.Security.Cryptography.DataProtectionScope.CurrentUser);
        return System.Text.Encoding.UTF8.GetString(clearBytes);
#elif ANDROID_INVENTORY_APP
        var key = _encryptionKey
            ?? throw new InvalidOperationException("The local inventory database encryption key is unavailable.");
        var encoded = Convert.FromBase64String(value);
        if (encoded.Length < 28)
            throw new System.Security.Cryptography.CryptographicException("The local inventory database record is invalid.");
        var nonce = encoded.AsSpan(0, 12);
        var tag = encoded.AsSpan(12, 16);
        var cipherBytes = encoded.AsSpan(28);
        var plainBytes = new byte[cipherBytes.Length];
        using (var aes = new System.Security.Cryptography.AesGcm(key, tag.Length))
            aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
        return System.Text.Encoding.UTF8.GetString(plainBytes);
#else
        return value;
#endif
    }
}
