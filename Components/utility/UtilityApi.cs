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
    internal static event Action<Uri?>? RouteDataChanged;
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







































    private sealed record CachedApiResponse(
        byte[] Body,
        Dictionary<string, string[]> ContentHeaders,
        HttpStatusCode StatusCode,
        DateTimeOffset ExpiresAtUtc);

    private sealed record PersistentCachedApiResponse(
        byte[] Body,
        Dictionary<string, string[]> ContentHeaders,
        HttpStatusCode StatusCode,
        DateTimeOffset StoredAtUtc,
        string? RequestUri = null);







































    internal static bool CurrentRequestHasFailed => CurrentRequestScope.Value?.HasFailures ?? false;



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























    private sealed record RememberedCookie(
        string Name,
        string Value,
        string Domain,
        string Path,
        DateTime Expires,
        bool Secure,
        bool HttpOnly);

#if INVENTORY_LOCAL_DB






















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
