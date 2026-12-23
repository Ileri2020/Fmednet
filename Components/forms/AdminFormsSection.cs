using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using EEE.Components.Utility;
using EEE.Components.UI;
using Microsoft.Maui.Layouts;
using Button = Microsoft.Maui.Controls.Button;
using CheckBox = Microsoft.Maui.Controls.CheckBox;
using Label = Microsoft.Maui.Controls.Label;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.Components.Forms;

public sealed class AdminFormsSection : VerticalStackLayout
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<string, FormEditor> _editors = new(StringComparer.Ordinal);
    private readonly VerticalStackLayout _editorsHost = new() { Spacing = TailwindScale.Space(3) };
    private Entry? _search;

    public AdminFormsSection()
    {
        Spacing = TailwindScale.Space(3);
        Children.Add(new Label
        {
            Text = "Administration forms",
            FontSize = TailwindScale.Text("2xl"),
            FontAttributes = FontAttributes.Bold
        });
        Children.Add(new Label
        {
            Text = "Search for a model, select it to open its form, then create, edit, or delete records."
        });

        _search = new Entry
        {
            Placeholder = "Search forms...",
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing
        };
        var choices = new TailwindGrid { Gap = TailwindScale.Space(2), RowGap = TailwindScale.Space(2) };
        TailwindStyle.SetClasses(choices, "grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-2 md:gap-5");
        foreach (var definition in AdminFormCatalog.All)
        {
            var toggle = new CheckBox();
            var label = new Label
            {
                Text = definition.Name,
                VerticalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, TailwindScale.Space(3), 0)
            };
            var choice = new HorizontalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children = { toggle, label },
                Margin = new Thickness(0, 0, TailwindScale.Space(2), 0)
            };
            toggle.CheckedChanged += (_, args) =>
            {
                if (args.Value)
                    AddEditor(definition);
                else if (_editors.Remove(definition.Name, out var editor))
                    _editorsHost.Children.Remove(editor.Card);
            };
            _search.TextChanged += (_, args) =>
            {
                var query = args.NewTextValue?.Trim() ?? string.Empty;
                choice.IsVisible = definition.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
            };
            choices.Children.Add(choice);
        }

        Children.Add(_search);
        Children.Add(choices);
        Children.Add(_editorsHost);
    }

    public string ApiBaseUrl { get; set; } = AppEnvironment.ApiBaseUrl;
    public Func<string, Task<bool>>? ConfirmDeleteAsync { get; set; }

    private void AddEditor(AdminFormDefinition definition)
    {
        if (_editors.ContainsKey(definition.Name))
            return;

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
        var fieldsGrid = new TailwindGrid { Gap = TailwindScale.Space(2), RowGap = TailwindScale.Space(2) };
        TailwindStyle.SetClasses(fieldsGrid, "grid-cols-1 md:grid-cols-2 gap-2");
        var editor = new FormEditor(definition, card);
        foreach (var field in definition.Fields)
        {
            View control = field.Kind switch
            {
                "picker" => CreatePicker(field),
                "boolean" => CreateBooleanField(field),
                _ => new Entry
                {
                    Placeholder = field.Required ? $"{field.Label} *" : field.Label,
                    Keyboard = field.Kind == "number" ? Keyboard.Numeric : Keyboard.Default,
                    IsPassword = field.Name == "password",
                    ClearButtonVisibility = ClearButtonVisibility.WhileEditing
                }
            };
            editor.Fields[field.Name] = control;
            fieldsGrid.Children.Add(control);
        }
        card.Children.Add(fieldsGrid);
        editor.Status = new Label
        {
            IsVisible = false,
            TextColor = ThemeColor("ThemeDestructiveLight", Colors.Red)
        };
        card.Children.Add(editor.Status);
        var actions = new TailwindFlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, Gap = TailwindScale.Space(2) };
        TailwindStyle.SetClasses(actions, "flex-col md:flex-row gap-2");
        actions.Children.Add(CreateButton("Save record", async () => await SaveAsync(editor)));
        actions.Children.Add(CreateButton("Clear form", () =>
        {
            Clear(editor);
            return Task.CompletedTask;
        }, outline: true));
        card.Children.Add(actions);
        card.Children.Add(new Label
        {
            Text = "Existing records",
            FontAttributes = FontAttributes.Bold,
            Margin = new Thickness(0, TailwindScale.Space(2), 0, 0)
        });
        editor.Records = new VerticalStackLayout { Spacing = TailwindScale.Space(1) };
        card.Children.Add(editor.Records);
        _editors.Add(definition.Name, editor);
        _editorsHost.Children.Add(card);
        _ = LoadRecordsAsync(editor);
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

    private async Task LoadRecordsAsync(FormEditor editor)
    {
        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl,
                $"api/dbhandler?model={Uri.EscapeDataString(editor.Definition.Model)}");
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null);
            response.EnsureSuccessStatusCode();
            var records = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<List<JsonElement>>(response.Content, JsonOptions)
                ?? throw new JsonException($"The {editor.Definition.Name} endpoint returned no records.");
            editor.Records.Children.Clear();
            foreach (var record in records.Take(30))
                editor.Records.Children.Add(CreateRecordRow(editor, record));
            if (records.Count == 0)
                editor.Records.Children.Add(new Label { Text = "No records found." });
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus(editor, $"Could not load records: {exception.Message}");
        }
    }

    private View CreateRecordRow(FormEditor editor, JsonElement record)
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
        row.Add(CreateButton("Edit", () =>
        {
            LoadRecord(editor, record);
            return Task.CompletedTask;
        }, outline: true), 1);
        row.Add(CreateButton("Delete", async () => await DeleteAsync(editor, id, title), outline: true), 2);
        return row;
    }

    private async Task SaveAsync(FormEditor editor)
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
                    SetStatus(editor, $"{field.Label} is required.");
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

            var uri = UtilityApi.CreateUri(ApiBaseUrl,
                $"api/dbhandler?model={Uri.EscapeDataString(editor.Definition.Model)}");
            HttpResponseMessage response;
            if (isEditing)
            {
                values["id"] = editor.EditingId;
                response = await UtilityApi.SendAsync(HttpMethod.Put, uri, values);
            }
            else
            {
                response = await UtilityApi.SendAsync(HttpMethod.Post, uri, values);
            }
            using (response)
                response.EnsureSuccessStatusCode();

            Clear(editor);
            SetStatus(editor, isEditing ? "Record updated." : "Record created.", error: false);
            await LoadRecordsAsync(editor);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException or FormatException)
        {
            SetStatus(editor, exception.Message);
        }
    }

    private async Task DeleteAsync(FormEditor editor, string id, string title)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            SetStatus(editor, "This record has no ID and cannot be deleted.");
            return;
        }
        if (ConfirmDeleteAsync is null || !await ConfirmDeleteAsync(title))
            return;

        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl,
                $"api/dbhandler?model={Uri.EscapeDataString(editor.Definition.Model)}&id={Uri.EscapeDataString(id)}");
            using var response = await UtilityApi.SendAsync(HttpMethod.Delete, uri, (object?)null);
            response.EnsureSuccessStatusCode();
            SetStatus(editor, "Record deleted.", error: false);
            await LoadRecordsAsync(editor);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            SetStatus(editor, exception.Message);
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
                var json = (control as Entry)?.Text?.Trim();
                if (string.IsNullOrWhiteSpace(json))
                    return null;
                using (var document = JsonDocument.Parse(json))
                {
                    if (document.RootElement.ValueKind != JsonValueKind.Array)
                        throw new FormatException($"{field.Label} must be a JSON array.");
                    return document.RootElement.Clone();
                }
            default:
                var text = (control as Entry)?.Text?.Trim();
                return string.IsNullOrWhiteSpace(text) ? null : text;
        }
    }

    private static void LoadRecord(FormEditor editor, JsonElement record)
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
        SetStatus(editor, $"Editing {GetRecordTitle(record)}.", error: false);
    }

    private static void Clear(FormEditor editor)
    {
        editor.EditingId = null;
        foreach (var control in editor.Fields.Values)
        {
            switch (control)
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

    private static void SetStatus(FormEditor editor, string message, bool error = true)
    {
        editor.Status.Text = message;
        editor.Status.TextColor = ThemeColor(error ? "ThemeDestructiveLight" : "ThemeForegroundLight", error ? Colors.Red : Colors.Green);
        editor.Status.IsVisible = true;
    }

    private static Button CreateButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new Button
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
        var dark = Application.Current is { } app
            && (app.UserAppTheme == AppTheme.Dark
                || (app.UserAppTheme == AppTheme.Unspecified && app.RequestedTheme == AppTheme.Dark));
        var resourceKey = dark ? key.Replace("Light", "Dark", StringComparison.Ordinal) : key;
        return Application.Current is { } application
            && application.Resources.TryGetValue(resourceKey, out var value)
            && value is Color color
                ? color
                : fallback;
    }

    private sealed class FormEditor(AdminFormDefinition definition, VerticalStackLayout card)
    {
        public AdminFormDefinition Definition { get; } = definition;
        public VerticalStackLayout Card { get; } = card;
        public Dictionary<string, View> Fields { get; } = new(StringComparer.Ordinal);
        public Label Status { get; set; } = new();
        public VerticalStackLayout Records { get; set; } = new();
        public string? EditingId { get; set; }
    }
}
