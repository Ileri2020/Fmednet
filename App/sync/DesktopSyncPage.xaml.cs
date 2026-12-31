using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class DesktopSyncPage : RoutedView
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly SyncModelResponse[] OfflineCatalog =
    [
        new("user", "Users", false),
        new("post", "Posts", true),
        new("notification", "Notifications", false),
        new("category", "Categories", true),
        new("product", "Products", true),
        new("stock", "Stock", true),
        new("inventory", "Inventory records", true),
        new("inventorySale", "Inventory sale lines", true),
        new("vitalReading", "Vital readings", true),
        new("inventoryStock", "Inventory stock lines", true),
        new("productShelf", "Product shelf assignments", true),
        new("shelf", "Shelves", true),
        new("stockCount", "Stock counts", true),
        new("stockCountLine", "Stock count lines", true),
        new("expense", "Expenses", true),
        new("expenseItem", "Expense items", true),
        new("bulkPrice", "Bulk prices", true),
        new("cart", "Carts", false),
        new("cartItem", "Cart items", false),
        new("payment", "Payments", false),
        new("coupon", "Coupons", true),
        new("deliveryFee", "Delivery fees", true),
        new("shippingAddress", "Shipping addresses", false),
        new("refund", "Refunds", false),
        new("featuredProduct", "Featured products", true),
        new("review", "Reviews", false),
        new("priceFeedback", "Price feedback", false),
        new("wishlist", "Wishlists", false),
        new("message", "Messages", false),
        new("brand", "Brands", true),
        new("vendor", "Vendors", true),
        new("productVendor", "Product vendors", true),
        new("activeIngredient", "Active ingredients", true),
        new("healthConcern", "Health concerns", true),
        new("visit", "Visits", false),
        new("affiliate", "Affiliates", false),
        new("affiliateReferral", "Affiliate referrals", false),
        new("affiliatePayout", "Affiliate payouts", false),
        new("advertext", "Advertisement texts", true),
        new("heavilyDiscountedProduct", "Discounted products", true),
        new("comment", "Comments", false),
        new("like", "Likes", false),
        new("auditLog", "Audit logs", false),
    ];
    private static readonly HashSet<string> StaffModels = new(StringComparer.Ordinal)
    {
        "inventory", "inventorySale", "inventoryStock", "vitalReading", "productShelf",
        "shelf", "stockCount", "stockCountLine", "expense", "expenseItem",
    };
    private static readonly HashSet<string> PublicModels = new(StringComparer.Ordinal)
    {
        "category", "product", "bulkPrice", "featuredProduct", "brand", "activeIngredient", "healthConcern",
    };
    private readonly ObservableCollection<DesktopSyncModel> _models = [];
    private bool _isLoaded;

    public DesktopSyncPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += async (_, _) =>
        {
            if (_isLoaded)
                return;
            _isLoaded = true;
            await RunInitialLoadAsync(LoadAsync);
        };
    }

    private async Task LoadAsync()
    {
        Workspace.Children.Clear();
        AddLabel("Local database sync", 26, true);
        AddLabel($"Compare this device's local records with the {AppEnvironment.Name} server. Sync is limited to signed-in staff and administrators.");
        var loadingShell = CreateSyncLoadingShell();
        Workspace.Children.Add(loadingShell);

#if !INVENTORY_LOCAL_DB
        Workspace.Children.Remove(loadingShell);
        AddLabel("Database synchronization is available in the inventory app only.");
        return;
#else
        CommerceChatUser? user;
        try
        {
            user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            Workspace.Children.Remove(loadingShell);
            AddLabel($"Could not check sync access: {exception.Message}", 14, false, true);
            return;
        }
        var role = user?.Role?.ToLowerInvariant();
        var isAdmin = role == "admin";
        var isStaff = role == "staff";
        if (!isAdmin && !isStaff)
        {
            Workspace.Children.Remove(loadingShell);
            AddLabel("Database synchronization is available to signed-in staff and administrators.");
            var openAccount = new Button { Text = "Open account" };
            openAccount.Clicked += async (_, _) => await PageLayout.NavigateToAsync("/account");
            Workspace.Children.Add(openAccount);
            return;
        }
        var refresh = new Button { Text = "Refresh comparison status" };
        refresh.Clicked += async (_, _) => await LoadAsync();
        Workspace.Children.Add(refresh);

        List<View> modelLoadingShells = [];
        try
        {
            var catalog = await FetchAsync<SyncCatalogResponse>("api/desktop-sync");
            _models.Clear();
            foreach (var model in catalog.Models)
                _models.Add(new DesktopSyncModel(model.Name, model.Label, model.CanWrite));
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddLabel($"Could not load the server's synchronization catalog: {exception.Message}", 14, false, true);
            _models.Clear();
            foreach (var model in OfflineCatalog.Where(model =>
                         isAdmin || PublicModels.Contains(model.Name) || (isStaff && StaffModels.Contains(model.Name))))
            {
                var canWrite = model.CanWrite
                    && (isAdmin || (isStaff && StaffModels.Contains(model.Name)));
                _models.Add(new DesktopSyncModel(model.Name, model.Label, canWrite));
            }
        }

        Workspace.Children.Remove(loadingShell);
        if (_models.Count == 0)
        {
            AddLabel("Connect to the server once to load the database object catalog.");
            return;
        }

        foreach (var model in _models)
        {
            var shell = CreateModelLoadingShell(model.Label);
            modelLoadingShells.Add(shell);
            Workspace.Children.Add(shell);
        }

        var syncStates = new Dictionary<string, DesktopSyncModelState?>(StringComparer.Ordinal);
        for (var index = 0; index < _models.Count; index++)
        {
            var model = _models[index];
            model.LocalCount = await DesktopSyncDatabase.GetModelCountAsync(model.Name);
            var state = await DesktopSyncDatabase.GetModelStateAsync(model.Name);
            syncStates[model.Name] = state;
            if (state is not null)
            {
                model.RemoteCount = state.RemoteCount;
                model.ConflictCount = state.ConflictCount;
                model.StatusText = $"Last compared {state.SyncedAtUtc.ToLocalTime():g} · Local: {model.LocalCount} · Online: {state.RemoteCount} · Conflicts: {state.ConflictCount}";
            }
            var shell = modelLoadingShells[index];
            var position = Workspace.Children.IndexOf(shell);
            Workspace.Children.Remove(shell);
            Workspace.Children.Insert(position, CreateModelCard(model));
        }

        var syncAll = new Button
        {
            Text = "Sync all previously synced objects",
            IsEnabled = syncStates.Values.Any(state => state is not null),
        };
        syncAll.Clicked += async (_, _) => await SyncPreviouslySyncedModelsAsync(syncAll);
        Workspace.Children.Insert(Math.Min(1, Workspace.Children.Count), syncAll);

        await RenderConflictsAsync();
#endif
    }

    private static View CreateSyncLoadingShell() => new Border
    {
        Padding = 16,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        Content = new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize6", 24), WidthRequest = 220 },
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize4", 16) },
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44) },
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44) }
            }
        }
    }.Themed("Stroke", "ThemeBorder");

    private static View CreateModelLoadingShell(string label) => new Border
    {
        Padding = 14,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
        Content = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                new Label { Text = label, FontAttributes = FontAttributes.Bold },
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize4", 16) },
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize10", 40), WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize40", 160) }
            }
        }
    }.Themed("Stroke", "ThemeBorder");

    private async Task SyncPreviouslySyncedModelsAsync(Button button)
    {
        button.IsEnabled = false;
        var modelsToSync = new List<DesktopSyncModel>();
        try
        {
            foreach (var model in _models)
            {
                if (await DesktopSyncDatabase.GetModelStateAsync(model.Name) is not null)
                    modelsToSync.Add(model);
            }

            foreach (var model in modelsToSync)
            {
                button.Text = $"Syncing {model.Label}...";
                await SyncModelAsync(model, button);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException
            or InvalidOperationException
            or JsonException
            or TaskCanceledException)
        {
            await DisplayAlertAsync("Sync all failed", exception.Message, "OK");
        }
        finally
        {
            button.Text = "Sync all previously synced objects";
            button.IsEnabled = modelsToSync.Count > 0;
        }
    }

    private View CreateModelCard(DesktopSyncModel model)
    {
        var status = new Label
        {
            Text = model.StatusText,
            FontSize = EEE.Components.UI.TailwindScale.Text("xs"),
            LineBreakMode = LineBreakMode.WordWrap,
        };
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DesktopSyncModel.StatusText))
                status.Text = model.StatusText;
        };

        var sync = new Button
        {
            Text = "Compare & sync",
            HorizontalOptions = LayoutOptions.End,
            IsEnabled = true,
        };
        sync.Clicked += async (_, _) => await SyncModelAsync(model, sync);

        var content = new VerticalStackLayout { Spacing = 6 };
        content.Children.Add(new Label { Text = model.Label, FontSize = EEE.Components.UI.TailwindScale.Text("lg"), FontAttributes = FontAttributes.Bold });
        content.Children.Add(status);
        content.Children.Add(sync);
        return new Border
        {
            Padding = 12,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Content = content,
        }.Themed("Stroke", "ThemeBorder");
    }

    private async Task SyncModelAsync(DesktopSyncModel model, Button button)
    {
        button.IsEnabled = false;
        button.Text = "Comparing...";
        model.StatusText = "Reading server records...";
        try
        {
            var remoteRecords = await FetchAllRecordsAsync(model.Name);
            var remoteIds = remoteRecords.Select(GetRecordId).ToHashSet(StringComparer.Ordinal);
            var localRecords = await DesktopSyncDatabase.GetModelRecordsAsync(model.Name);
            var localById = localRecords.ToDictionary(record => record.RecordId, StringComparer.Ordinal);
            var toPush = new List<DesktopSyncRecord>();
            var toDelete = new List<DesktopSyncRecord>();
            var conflicts = 0;

            foreach (var remote in remoteRecords)
            {
                var id = GetRecordId(remote);
                var remoteJson = Normalize(remote.GetRawText());
                if (!localById.TryGetValue(id, out var local))
                {
                    await DesktopSyncDatabase.SaveAsync(new DesktopSyncRecord
                    {
                        ModelName = model.Name,
                        RecordId = id,
                        CurrentJson = remoteJson,
                        BaseJson = remoteJson,
                    });
                    continue;
                }

                var currentJson = Normalize(local.CurrentJson);
                var baseJson = local.BaseJson is null ? null : Normalize(local.BaseJson);
                var localChanged = baseJson is null || currentJson != baseJson;
                var remoteChanged = baseJson is null || remoteJson != baseJson;

                if (local.SyncState == "deleted")
                {
                    if (baseJson is not null && !remoteChanged && model.CanWrite)
                    {
                        toDelete.Add(local);
                    }
                    else
                    {
                        local.RemoteJson = remoteJson;
                        local.SyncState = "conflict";
                        await DesktopSyncDatabase.SaveAsync(local);
                        conflicts++;
                    }
                }
                else if (currentJson == remoteJson)
                {
                    local.CurrentJson = remoteJson;
                    local.BaseJson = remoteJson;
                    local.RemoteJson = null;
                    local.SyncState = "clean";
                    await DesktopSyncDatabase.SaveAsync(local);
                }
                else if (!localChanged)
                {
                    local.CurrentJson = remoteJson;
                    local.BaseJson = remoteJson;
                    local.RemoteJson = null;
                    local.SyncState = "clean";
                    await DesktopSyncDatabase.SaveAsync(local);
                }
                else if (!remoteChanged && model.CanWrite)
                {
                    toPush.Add(local);
                }
                else
                {
                    local.RemoteJson = remoteJson;
                    local.SyncState = "conflict";
                    await DesktopSyncDatabase.SaveAsync(local);
                    conflicts++;
                }

                localById.Remove(id);
            }

            foreach (var local in localById.Values)
            {
                if (local.SyncState == "deleted")
                {
                    await DesktopSyncDatabase.DeleteAsync(local);
                    continue;
                }

                var currentJson = Normalize(local.CurrentJson);
                var baseJson = local.BaseJson is null ? null : Normalize(local.BaseJson);
                if (baseJson is null && model.CanWrite)
                {
                    toPush.Add(local);
                }
                else if (currentJson == baseJson)
                {
                    await DesktopSyncDatabase.DeleteAsync(local);
                }
                else
                {
                    local.RemoteJson = null;
                    local.SyncState = "conflict";
                    await DesktopSyncDatabase.SaveAsync(local);
                    conflicts++;
                }
            }

            foreach (var batch in toPush.Chunk(100))
                await PushRecordsAsync(model.Name, batch);
            foreach (var local in toDelete)
            {
                await DeleteRemoteRecordAsync(model.Name, local.RecordId);
                await DesktopSyncDatabase.DeleteAsync(local);
            }

            var newlyPushedCount = toPush.Count(record => !remoteIds.Contains(record.RecordId));
            var remoteCount = remoteRecords.Count + newlyPushedCount - toDelete.Count;
            await DesktopSyncDatabase.MarkModelSyncedAsync(model.Name, remoteCount, conflicts);
            UtilityApi.InvalidateApiResponseCache();
            await DesktopSyncDatabase.ClearApiResponsesAsync();
            model.LocalCount = await DesktopSyncDatabase.GetModelCountAsync(model.Name);
            model.RemoteCount = remoteCount;
            model.ConflictCount = conflicts;
            model.StatusText = $"Local: {model.LocalCount} · Online: {model.RemoteCount} · Conflicts: {conflicts}";
            await RenderConflictsAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            model.StatusText = $"Sync failed: {exception.Message}";
        }
        finally
        {
            button.Text = "Compare & sync";
            button.IsEnabled = true;
        }
    }

    private async Task RenderConflictsAsync()
    {
        ConflictWorkspace.Children.Clear();
        var conflicts = await DesktopSyncDatabase.GetConflictsAsync();
        if (conflicts.Count == 0)
            return;

        ConflictWorkspace.Children.Add(new Label { Text = "Conflicts to review", FontSize = EEE.Components.UI.TailwindScale.Text("xl"), FontAttributes = FontAttributes.Bold });
        foreach (var record in conflicts)
        {
            var model = _models.FirstOrDefault(item => item.Name == record.ModelName);
            var card = new VerticalStackLayout { Spacing = 6 };
            card.Children.Add(new Label { Text = $"{model?.Label ?? record.ModelName} · {record.RecordId}", FontAttributes = FontAttributes.Bold });
            card.Children.Add(new Label { Text = "Both the local and online versions changed since the last comparison.", FontSize = EEE.Components.UI.TailwindScale.Text("xs") });
            card.Children.Add(new Label
            {
                Text = record.SyncState == "deleted"
                    ? "Local: record deleted"
                    : $"Local: {Preview(record.CurrentJson)}",
                FontSize = 11,
                LineBreakMode = LineBreakMode.WordWrap,
            });
            card.Children.Add(new Label
            {
                Text = record.RemoteJson is null ? "Online: record deleted" : $"Online: {Preview(record.RemoteJson)}",
                FontSize = 11,
                LineBreakMode = LineBreakMode.WordWrap,
            });
            var choices = new HorizontalStackLayout { Spacing = 8 };
            var keepLocal = new Button { Text = "Keep local version", IsEnabled = model?.CanWrite == true };
            keepLocal.Clicked += async (_, _) => await ResolveConflictAsync(record, true);
            var useOnline = new Button { Text = "Use online version" };
            useOnline.Clicked += async (_, _) => await ResolveConflictAsync(record, false);
            choices.Children.Add(keepLocal);
            choices.Children.Add(useOnline);
            card.Children.Add(choices);
            ConflictWorkspace.Children.Add(new Border
            {
                Padding = 12,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                Content = card,
            }.Themed("Stroke", "ThemeWarningBorder"));
        }
    }

    private async Task ResolveConflictAsync(DesktopSyncRecord record, bool keepLocal)
    {
        try
        {
            if (keepLocal)
            {
                var model = _models.First(item => item.Name == record.ModelName);
                if (!model.CanWrite)
                    throw new InvalidOperationException("This database object is read-only.");
                if (record.SyncState == "deleted")
                {
                    await DeleteRemoteRecordAsync(record.ModelName, record.RecordId);
                    await DesktopSyncDatabase.DeleteAsync(record);
                }
                else
                {
                    await PushRecordsAsync(record.ModelName, [record]);
                }
            }
            else if (record.RemoteJson is null)
            {
                await DesktopSyncDatabase.DeleteAsync(record);
            }
            else
            {
                record.CurrentJson = record.RemoteJson;
                record.BaseJson = record.RemoteJson;
                record.RemoteJson = null;
                record.SyncState = "clean";
                await DesktopSyncDatabase.SaveAsync(record);
            }

            var state = await DesktopSyncDatabase.GetModelStateAsync(record.ModelName);
            if (state is not null)
            {
                var remoteCount = state.RemoteCount;
                if (keepLocal && record.SyncState == "deleted")
                    remoteCount = Math.Max(0, remoteCount - 1);
                var remainingConflicts = (await DesktopSyncDatabase.GetConflictsAsync())
                    .Count(item => item.ModelName == record.ModelName);
                await DesktopSyncDatabase.MarkModelSyncedAsync(record.ModelName, remoteCount, remainingConflicts);
            }
            UtilityApi.InvalidateApiResponseCache();
            await DesktopSyncDatabase.ClearApiResponsesAsync();
            await LoadAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Conflict resolution failed", exception.Message, "OK");
        }
    }

    private async Task PushRecordsAsync(string modelName, IEnumerable<DesktopSyncRecord> records)
    {
        var payloadRecords = records.Select(record =>
        {
            using var document = JsonDocument.Parse(record.CurrentJson);
            return document.RootElement.Clone();
        }).ToArray();
        using var response = await UtilityApi.SendAsync(HttpMethod.Post,
            UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/desktop-sync"),
            new { model = modelName, records = payloadRecords });
        var result = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<SyncWriteResponse>(response.Content, JsonOptions)
            ?? throw new JsonException("The database sync endpoint returned an empty response.");

        foreach (var remote in result.Records)
        {
            var id = GetRecordId(remote);
            var record = (await DesktopSyncDatabase.GetModelRecordsAsync(modelName))
                .FirstOrDefault(item => item.RecordId == id);
            if (record is null)
                continue;
            var normalized = Normalize(remote.GetRawText());
            record.CurrentJson = normalized;
            record.BaseJson = normalized;
            record.RemoteJson = null;
            record.SyncState = "clean";
            await DesktopSyncDatabase.SaveAsync(record);
        }
    }

    private async Task DeleteRemoteRecordAsync(string modelName, string recordId)
    {
        var uri = UtilityApi.CreateUri(
            PageLayout.ApiBaseUrl,
            $"api/desktop-sync?model={Uri.EscapeDataString(modelName)}&id={Uri.EscapeDataString(recordId)}");
        using var response = await UtilityApi.SendAsync(HttpMethod.Delete, uri, (object?)null);
        response.EnsureSuccessStatusCode();
    }

    private async Task<List<JsonElement>> FetchAllRecordsAsync(string modelName)
    {
        const int pageSize = 500;
        var result = new List<JsonElement>();
        var offset = 0;
        var total = int.MaxValue;
        while (result.Count < total)
        {
            var page = await FetchAsync<SyncPageResponse>(
                $"api/desktop-sync?model={Uri.EscapeDataString(modelName)}&limit={pageSize}&offset={offset}");
            total = page.Total;
            result.AddRange(page.Records);
            if (page.Records.Count == 0)
                break;
            offset += page.Records.Count;
        }
        return result;
    }

    private async Task<T> FetchAsync<T>(string path)
    {
        using var response = await UtilityApi.SendAsync(HttpMethod.Get,
            UtilityApi.CreateUri(PageLayout.ApiBaseUrl, path), (object?)null, useLocalData: false);
        return await EEE.Components.Utility.UtilityApi.ReadJsonAsync<T>(response.Content, JsonOptions)
            ?? throw new JsonException($"The database sync endpoint returned an empty response for '{path}'.");
    }

    private static string GetRecordId(JsonElement record)
    {
        if (!record.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String)
            throw new JsonException("A synchronized database record has no string ID.");
        return id.GetString()!;
    }

    private static string Preview(string json) =>
        json.Length <= 500 ? json : json[..500] + "...";

    private static string Normalize(string json)
    {
        using var document = JsonDocument.Parse(json);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            WriteCanonical(writer, document.RootElement);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                    WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private void AddLabel(string text, double fontSize = 14, bool bold = false, bool isError = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = fontSize,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            LineBreakMode = LineBreakMode.WordWrap,
        };
        label.SetAppThemeColor(Label.TextColorProperty,
            (Color)Application.Current!.Resources[isError ? "ThemeDestructiveLight" : "ThemeForegroundLight"],
            (Color)Application.Current.Resources[isError ? "ThemeDestructiveDark" : "ThemeForegroundDark"]);
        Workspace.Children.Add(label);
    }

    private sealed class SyncCatalogResponse
    {
        public List<SyncModelResponse> Models { get; set; } = [];
    }

    private sealed class SyncModelResponse
    {
        public SyncModelResponse()
        {
        }

        public SyncModelResponse(string name, string label, bool canWrite)
        {
            Name = name;
            Label = label;
            CanWrite = canWrite;
        }

        public string Name { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public bool CanWrite { get; set; }
    }

    private sealed class SyncPageResponse
    {
        public List<JsonElement> Records { get; set; } = [];
        public int Total { get; set; }
    }

    private sealed class SyncWriteResponse
    {
        public List<JsonElement> Records { get; set; } = [];
    }
}

public sealed class DesktopSyncModel : INotifyPropertyChanged
{
    private int _localCount;
    private int _remoteCount;
    private int _conflictCount;
    private string _statusText = "Not compared yet.";

    public DesktopSyncModel(string name, string label, bool canWrite)
    {
        Name = name;
        Label = label;
        CanWrite = canWrite;
    }

    public string Name { get; }
    public string Label { get; }
    public bool CanWrite { get; }
    public bool IsReadOnly => !CanWrite;
    public int LocalCount { get => _localCount; set => SetField(ref _localCount, value); }
    public int RemoteCount { get => _remoteCount; set => SetField(ref _remoteCount, value); }
    public int ConflictCount { get => _conflictCount; set => SetField(ref _conflictCount, value); }
    public string StatusText { get => _statusText; set => SetField(ref _statusText, value); }
    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
