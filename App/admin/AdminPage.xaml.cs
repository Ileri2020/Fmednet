using EEE.Components.Utility;
using EEE.Components.Forms;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Maui.Layouts;
using TailwindScale = EEE.Components.UI.TailwindScale;
using MauiButton = Microsoft.Maui.Controls.Button;

namespace EEE.ClientApp.Pages;

public partial class AdminPage : RoutedView
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private static IReadOnlyList<AdminFormDefinition> FormDefinitions => AdminFormCatalog.All;

    private readonly Dictionary<string, AdminFormEditor> _formEditors = new(StringComparer.Ordinal);
    private readonly VerticalStackLayout _formsContainer = new() { Spacing = TailwindScale.Space(3) };
    private readonly VerticalStackLayout _ordersContainer = new() { Spacing = TailwindScale.Space(2) };
    private List<CommerceCart> _orders = [];
    private Entry? _orderSearch;
    private readonly CartDetailsDialog _cartDetails;

    public AdminPage()
    {
        InitializeComponent();
        _cartDetails = OrderDetailsDialog;
        _cartDetails.RequestFailed += async (_, exception) =>
            await DisplayAlertAsync("Order operation failed", exception.Message, "OK");
        _cartDetails.PaymentConfirmed += async (_, _) =>
        {
            _cartDetails.IsOpen = false;
            await LoadOrdersAsync();
        };
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    private async Task RenderAsync()
    {
        Workspace.Children.Clear();
        _formEditors.Clear();
        _formsContainer.Children.Clear();
        _ordersContainer.Children.Clear();
        _orders = [];
        AddLabel("Administration", TailwindScale.Text("3xl"), true);
        AddLabel("Manage store operations, records, and customer orders.");
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (!string.Equals(user?.Role, "admin", StringComparison.OrdinalIgnoreCase))
            {
                AddLabel("Administrator access is required.", TailwindScale.Text("base"), true, true);
                Workspace.Children.Add(CreateButton("Open my account", async () => await PageLayout.NavigateToAsync("/account")));
                return;
            }
            var adminUser = user!;

            AddNavigationLinks();
            Workspace.Children.Add(new Dashboard { ApiBaseUrl = PageLayout.ApiBaseUrl });
            Workspace.Children.Add(CreateAdminFormsSection());
            Workspace.Children.Add(CreateOrdersSection());

            var users = new AdminUserManager { ApiBaseUrl = PageLayout.ApiBaseUrl, IsAdmin = true };
            users.OperationFailed += async (_, exception) =>
                await DisplayAlertAsync("User management failed", exception.Message, "OK");
            Workspace.Children.Add(users);
            users.RefreshCommand.Execute(null);

            var upgrades = new AccountUpgrade
            {
                ApiBaseUrl = PageLayout.ApiBaseUrl,
                UserId = adminUser.Id,
                UserRole = adminUser.Role
            };
            Workspace.Children.Add(upgrades);

            var bulk = new AdminBulkManager { ApiBaseUrl = PageLayout.ApiBaseUrl, IsAdmin = true };
            bulk.OperationFailed += async (_, exception) =>
                await DisplayAlertAsync("Bulk operation failed", exception.Message, "OK");
            Workspace.Children.Add(bulk);

            var publisher = new PostButton
            {
                ApiBaseUrl = PageLayout.ApiBaseUrl,
                AuthorId = adminUser.Id,
                IsAdmin = true
            };
            publisher.PublishFailed += async (_, exception) =>
                await DisplayAlertAsync("Post could not be published", exception.Message, "OK");
            Workspace.Children.Add(publisher);

            _cartDetails.ApiBaseUrl = PageLayout.ApiBaseUrl;
            await LoadOrdersAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddLabel($"Administration service unavailable: {exception.Message}", error: true);
        }
    }

    private void AddNavigationLinks()
    {
        var links = new[]
        {
            ("Analytics", "/admin/analytics"),
            ("Database migration", "/admin/database-migration"),
            ("Data sheet", "/sheet"),
            ("Register customer", "/staff"),
            ("Vitals", "/vitals"),
            ("Sales", "/sales"),
            ("Stock", "/stock"),
            ("Count", "/count"),
            ("Expenses", "/expenses")
        };
        var navigation = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = FlexDirection.Row,
            Wrap = FlexWrap.Wrap,
            Gap = TailwindScale.Space(2)
        };
        foreach (var (title, route) in links)
        {
            var button = CreateButton(title, async () => await PageLayout.NavigateToAsync(route), outline: true);
            navigation.Children.Add(button);
        }
        Workspace.Children.Add(navigation);
    }

    private View CreateAdminFormsSection()
    {
        return new AdminFormsSection
        {
            ApiBaseUrl = PageLayout.ApiBaseUrl,
            ConfirmDeleteAsync = async title =>
                await DisplayAlertAsync("Delete record", $"Delete {title}?", "Delete", "Cancel")
        };
    }

    private void AddFormEditor(AdminFormDefinition definition)
    {
        if (_formEditors.ContainsKey(definition.Name))
            return;
        var editor = CreateFormEditor(definition);
        _formEditors.Add(definition.Name, editor);
        _formsContainer.Children.Add(editor.Card);
        _ = LoadFormRecordsAsync(editor);
    }

    private AdminFormEditor CreateFormEditor(AdminFormDefinition definition)
    {
        var card = new VerticalStackLayout
        {
            Padding = TailwindScale.Space(4),
            Spacing = TailwindScale.Space(2),
            BackgroundColor = ThemeColor("ThemeSurfaceLight", Colors.White)
        };
        card.Children.Add(new Label
        {
            Text = definition.Name,
            FontSize = TailwindScale.Text("xl"),
            FontAttributes = FontAttributes.Bold
        });
        var editor = new AdminFormEditor(definition, card);
        foreach (var field in definition.Fields)
        {
            View control = field.Kind switch
            {
                "picker" => CreatePicker(field),
                "boolean" => CreateBooleanField(field),
                _ => new Entry
                {
                    Placeholder = field.Label,
                    Keyboard = field.Kind == "number" ? Keyboard.Numeric : Keyboard.Default,
                    IsPassword = field.Name == "password",
                    ClearButtonVisibility = ClearButtonVisibility.WhileEditing
                }
            };
            if (control is Entry entry)
                entry.Placeholder = field.Required ? $"{field.Label} *" : field.Label;
            editor.Fields[field.Name] = control;
            if (control is HorizontalStackLayout booleanField)
                card.Children.Add(booleanField);
            else
                card.Children.Add(control);
        }
        editor.Status = new Label { IsVisible = false, TextColor = ThemeColor("ThemeDestructiveLight", Colors.Red) };
        card.Children.Add(editor.Status);
        var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        actions.Children.Add(CreateButton("Save record", async () => await SaveFormRecordAsync(editor)));
        actions.Children.Add(CreateButton("Clear form", () => { ClearForm(editor); return Task.CompletedTask; }, outline: true));
        card.Children.Add(actions);
        card.Children.Add(new Label
        {
            Text = "Existing records",
            FontAttributes = FontAttributes.Bold,
            Margin = new Thickness(0, TailwindScale.Space(2), 0, 0)
        });
        editor.Records = new VerticalStackLayout { Spacing = TailwindScale.Space(1) };
        card.Children.Add(editor.Records);
        return editor;
    }

    private static Picker CreatePicker(AdminFormField field)
    {
        var picker = new Picker { Title = field.Label };
        foreach (var option in field.Options ?? [])
            picker.Items.Add(option);
        return picker;
    }

    private static HorizontalStackLayout CreateBooleanField(AdminFormField field)
    {
        var checkBox = new CheckBox();
        return new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                checkBox,
                new Label { Text = field.Label, VerticalTextAlignment = TextAlignment.Center }
            },
            BindingContext = checkBox
        };
    }

    private async Task LoadFormRecordsAsync(AdminFormEditor editor)
    {
        try
        {
            var uri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, $"api/dbhandler?model={Uri.EscapeDataString(editor.Definition.Model)}");
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null);
            response.EnsureSuccessStatusCode();
            var records = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<List<JsonElement>>(response.Content, JsonOptions);
            if (records is null)
                throw new JsonException($"The {editor.Definition.Name} endpoint returned no records.");
            editor.Records.Children.Clear();
            foreach (var record in records.Take(30))
                editor.Records.Children.Add(CreateRecordRow(editor, record));
            if (records.Count == 0)
                editor.Records.Children.Add(new Label { Text = "No records found." });
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetEditorStatus(editor, $"Could not load records: {exception.Message}");
        }
    }

    private View CreateRecordRow(AdminFormEditor editor, JsonElement record)
    {
        var id = GetString(record, "id");
        var title = GetRecordTitle(record);
        var row = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto)
            },
            ColumnSpacing = TailwindScale.Space(2),
            Padding = new Thickness(0, TailwindScale.Space(1))
        };
        row.Add(new Label { Text = title, VerticalTextAlignment = TextAlignment.Center }, 0);
        row.Add(CreateButton("Edit", () => { LoadRecordIntoForm(editor, record); return Task.CompletedTask; }, outline: true), 1);
        row.Add(CreateButton("Delete", async () => await DeleteFormRecordAsync(editor, id, title), outline: true), 2);
        return row;
    }

    private async Task SaveFormRecordAsync(AdminFormEditor editor)
    {
        try
        {
            var isEditing = !string.IsNullOrWhiteSpace(editor.EditingId);
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var field in editor.Definition.Fields)
            {
                var value = ReadFieldValue(field, editor.Fields[field.Name]);
                if (value is null && field.Required
                    && !(isEditing && editor.Definition.Model == "user" && field.Name == "password"))
                {
                    SetEditorStatus(editor, $"{field.Label} is required.");
                    return;
                }
                if (value is not null)
                    values[field.Name] = value;
            }

            if (editor.Definition.Model == "cart" && !isEditing)
            {
                var productId = values.Remove("productId", out var product) ? product?.ToString() : null;
                var quantity = values.Remove("quantity", out var amount) ? amount : 1;
                values["products"] = new[] { new { productId, quantity } };
            }

            HttpResponseMessage response;
            if (isEditing)
            {
                values["id"] = editor.EditingId;
                var uri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, $"api/dbhandler?model={Uri.EscapeDataString(editor.Definition.Model)}");
                response = await UtilityApi.SendAsync(HttpMethod.Put, uri, values);
            }
            else
            {
                var uri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, $"api/dbhandler?model={Uri.EscapeDataString(editor.Definition.Model)}");
                response = await UtilityApi.SendAsync(HttpMethod.Post, uri, values);
            }
            using (response)
                response.EnsureSuccessStatusCode();

            ClearForm(editor);
            SetEditorStatus(editor, isEditing ? "Record updated." : "Record created.", error: false);
            await LoadFormRecordsAsync(editor);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException or FormatException)
        {
            SetEditorStatus(editor, exception.Message);
        }
    }

    private async Task DeleteFormRecordAsync(AdminFormEditor editor, string id, string title)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            SetEditorStatus(editor, "This record has no ID and cannot be deleted.");
            return;
        }
        var confirm = await DisplayAlertAsync("Delete record", $"Delete {title}?", "Delete", "Cancel");
        if (!confirm)
            return;
        try
        {
            var uri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl,
                $"api/dbhandler?model={Uri.EscapeDataString(editor.Definition.Model)}&id={Uri.EscapeDataString(id)}");
            using var response = await UtilityApi.SendAsync(HttpMethod.Delete, uri, (object?)null);
            response.EnsureSuccessStatusCode();
            SetEditorStatus(editor, "Record deleted.", error: false);
            await LoadFormRecordsAsync(editor);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            SetEditorStatus(editor, exception.Message);
        }
    }

    private static object? ReadFieldValue(AdminFormField field, View control)
    {
        switch (field.Kind)
        {
            case "boolean":
                return (control as HorizontalStackLayout)?.BindingContext is CheckBox checkBox && checkBox.IsChecked;
            case "picker":
                var selected = (control as Picker)?.SelectedItem?.ToString();
                return string.IsNullOrWhiteSpace(selected) ? null : selected;
            case "number":
                var numberText = (control as Entry)?.Text?.Trim();
                if (string.IsNullOrWhiteSpace(numberText))
                    return null;
                if (!double.TryParse(numberText, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
                    throw new FormatException($"{field.Label} must be a valid number.");
                return number;
            case "csv":
                var values = (control as Entry)?.Text?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                return values is { Length: > 0 } ? values : null;
            case "json":
            {
                var json = (control as Entry)?.Text?.Trim();
                if (string.IsNullOrWhiteSpace(json))
                    return null;
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                    throw new FormatException($"{field.Label} must be a JSON array.");
                return document.RootElement.Clone();
            }
            default:
                var text = (control as Entry)?.Text?.Trim();
                return string.IsNullOrWhiteSpace(text) ? null : text;
        }
    }

    private static void LoadRecordIntoForm(AdminFormEditor editor, JsonElement record)
    {
        editor.EditingId = GetString(record, "id");
        foreach (var field in editor.Definition.Fields)
        {
            if (!record.TryGetProperty(field.Name, out var value))
                continue;
            var control = editor.Fields[field.Name];
            switch (field.Kind)
            {
                case "boolean":
                    if (control is HorizontalStackLayout { BindingContext: CheckBox checkBox })
                        checkBox.IsChecked = value.ValueKind == JsonValueKind.True;
                    break;
                case "picker":
                    if (control is Picker picker)
                        picker.SelectedItem = value.ToString();
                    break;
                case "csv":
                    if (control is Entry csvEntry && value.ValueKind == JsonValueKind.Array)
                        csvEntry.Text = string.Join(", ", value.EnumerateArray().Select(item =>
                            item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out var name)
                                ? name.ToString()
                                : item.ToString()));
                    break;
                default:
                    if (control is Entry entry)
                        entry.Text = value.ValueKind == JsonValueKind.Null ? string.Empty : value.ToString();
                    break;
            }
        }
        SetEditorStatus(editor, $"Editing {GetRecordTitle(record)}.", error: false);
    }

    private static void ClearForm(AdminFormEditor editor)
    {
        editor.EditingId = null;
        foreach (var field in editor.Definition.Fields)
        {
            switch (editor.Fields[field.Name])
            {
                case Entry entry:
                    entry.Text = string.Empty;
                    break;
                case Picker picker:
                    picker.SelectedIndex = -1;
                    break;
                case HorizontalStackLayout { BindingContext: CheckBox checkBox }:
                    checkBox.IsChecked = false;
                    break;
            }
        }
        editor.Status.IsVisible = false;
    }

    private static string GetRecordTitle(JsonElement record)
    {
        foreach (var name in new[] { "name", "title", "code", "email", "message", "address", "id" })
        {
            var value = GetString(record, name);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }
        return "Record";
    }

    private static string GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(propertyName, out var property)
        && property.ValueKind != JsonValueKind.Null
            ? property.ToString()
            : string.Empty;

    private static void SetEditorStatus(AdminFormEditor editor, string message, bool error = true)
    {
        editor.Status.Text = message;
        editor.Status.TextColor = ThemeColor(error ? "ThemeDestructiveLight" : "ThemeForegroundLight", error ? Colors.Red : Colors.Green);
        editor.Status.IsVisible = true;
    }

    private View CreateOrdersSection()
    {
        var section = new VerticalStackLayout { Spacing = TailwindScale.Space(3) };
        var intro = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children =
            {
                new Label { Text = "Order management", FontSize = TailwindScale.Text("2xl"), FontAttributes = FontAttributes.Bold },
                new Label { Text = "Review paid and awaiting-confirmation orders, inspect details, and confirm eligible payments." }
            }
        };
        _orderSearch = new Entry
        {
            Placeholder = "Search customer, email, or status...",
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing
        };
        _orderSearch.TextChanged += (_, _) => RenderOrders();
        var controls = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = FlexDirection.Row,
            Wrap = FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            HorizontalOptions = LayoutOptions.Fill
        };
        controls.Children.Add(_orderSearch);
        controls.Children.Add(CreateButton("Refresh orders", async () => await LoadOrdersAsync(), outline: true));
        var header = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = FlexDirection.Column,
            Wrap = FlexWrap.Wrap,
            Gap = TailwindScale.Space(4)
        };
        EEE.Components.UI.TailwindStyle.SetClasses(header, "flex-col md:flex-row md:items-end md:justify-between gap-4");
        header.Children.Add(intro);
        header.Children.Add(controls);
        section.Children.Add(header);
        _ordersContainer.Children.Add(new Label { Text = "Loading orders..." });
        section.Children.Add(_ordersContainer);
        return section;
    }

    private async Task LoadOrdersAsync()
    {
        try
        {
            var uri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/dbhandler?model=cart&status=paid,unconfirmed");
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null);
            response.EnsureSuccessStatusCode();
            var orders = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<List<CommerceCart>>(response.Content, JsonOptions);
            if (orders is null)
                throw new JsonException("The order endpoint returned no records.");
            _orders = orders.OrderByDescending(order => order.CreatedAt).ToList();
            RenderOrders();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            _ordersContainer.Children.Clear();
            _ordersContainer.Children.Add(new Label { Text = $"Could not load orders: {exception.Message}", TextColor = ThemeColor("ThemeDestructiveLight", Colors.Red) });
        }
    }

    private void RenderOrders()
    {
        _ordersContainer.Children.Clear();
        var query = _orderSearch?.Text?.Trim() ?? string.Empty;
        var orders = _orders.Where(order =>
                string.IsNullOrWhiteSpace(query)
                || (order.User?.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
                || (order.User?.Email?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
                || order.Status.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (orders.Count == 0)
        {
            _ordersContainer.Children.Add(new Label { Text = string.IsNullOrWhiteSpace(query) ? "No paid or awaiting-confirmation orders." : "No matching orders." });
            return;
        }

        var lastWeek = -1;
        foreach (var order in orders)
        {
            var created = order.CreatedAt == default ? DateTime.Now : order.CreatedAt.ToLocalTime();
            var week = ISOWeek.GetWeekOfYear(created);
            if (week != lastWeek)
            {
                var firstDay = ISOWeek.ToDateTime(ISOWeek.GetYear(created), week, DayOfWeek.Monday);
                _ordersContainer.Children.Add(new Label
                {
                    Text = $"WEEK {week} - Starts {firstDay.ToString("d", CultureInfo.CurrentCulture)}",
                    FontAttributes = FontAttributes.Bold,
                    Margin = new Thickness(0, TailwindScale.Space(2), 0, 0)
                });
                lastWeek = week;
            }

            var row = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(GridLength.Auto)
                },
                ColumnSpacing = TailwindScale.Space(2),
                Padding = new Thickness(TailwindScale.Space(2)),
                BackgroundColor = ThemeColor("ThemeSurfaceLight", Colors.White)
            };
            row.Add(new Label
            {
                Text = $"{order.User?.Name ?? order.Name ?? "Guest"}  •  {order.Status.ToUpperInvariant()}  •  {created.ToString("g", CultureInfo.CurrentCulture)}",
                VerticalTextAlignment = TextAlignment.Center,
                LineBreakMode = LineBreakMode.WordWrap
            }, 0);
            row.Add(new Label
            {
                Text = $"₦{order.Total:N0}",
                FontAttributes = FontAttributes.Bold,
                VerticalTextAlignment = TextAlignment.Center
            }, 1);
            row.Add(CreateButton("Details", () => OpenOrderDetails(order), outline: true), 2);
            _ordersContainer.Children.Add(row);
        }
    }

    private Task OpenOrderDetails(CommerceCart order)
    {
        _cartDetails.Cart = order;
        _cartDetails.IsOpen = true;
        return Task.CompletedTask;
    }

    private void AddLabel(string text, double size = 14, bool bold = false, bool error = false) =>
        Workspace.Children.Add(new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            TextColor = ThemeColor(error ? "ThemeDestructiveLight" : "ThemeForegroundLight", error ? Colors.Red : Colors.Black)
        });

    private static MauiButton CreateButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new MauiButton
        {
            Text = text,
            Style = Application.Current?.Resources[outline ? "ThemeButtonOutline" : "ThemeButtonPrimary"] as Style,
            FontSize = TailwindScale.Text("sm"),
            Padding = new Thickness(TailwindScale.Space(4), TailwindScale.Space(2.5))
        };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }

    private static Color ThemeColor(string key, Color fallback)
    {
        var dark = Application.Current is { } themeApp
            && (themeApp.UserAppTheme == AppTheme.Dark
                || (themeApp.UserAppTheme == AppTheme.Unspecified && themeApp.RequestedTheme == AppTheme.Dark));
        var resourceKey = dark ? key.Replace("Light", "Dark", StringComparison.Ordinal) : key;
        if (Application.Current is { } app
            && app.Resources.TryGetValue(resourceKey, out var value)
            && value is Color color)
            return color;
        return fallback;
    }

    private sealed class AdminFormEditor(AdminFormDefinition definition, VerticalStackLayout card)
    {
        public AdminFormDefinition Definition { get; } = definition;
        public VerticalStackLayout Card { get; } = card;
        public Dictionary<string, View> Fields { get; } = new(StringComparer.Ordinal);
        public Label Status { get; set; } = new();
        public VerticalStackLayout Records { get; set; } = new();
        public string? EditingId { get; set; }
    }
}
