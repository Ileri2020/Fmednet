using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Maui.ApplicationModel;
using EEE.Components.Utility;
using Microsoft.Maui.Storage;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class DatabaseMigrationPage
{

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (_importButton is not null)
            _importButton.IsEnabled = _selectedIds.Count > 0 && !busy;
        if (_csvImportButton is not null)
            _csvImportButton.IsEnabled = _selectedCsv is not null && !busy;
    }

    private void SetStatus(string message, bool error = false)
    {
        if (_status is null)
            return;
        _status.Text = message;
        _status.Themed("TextColor", error ? "ThemeDestructive" : "ThemeMutedForeground");
        _status.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    private void AddText(string text, double fontSize = 14, bool bold = false, bool error = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = fontSize,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None
        };
        if (error)
            label.Themed("TextColor", "ThemeDestructive");
        Workspace.Children.Add(label);
    }

    private static void AddTextTo(VerticalStackLayout host, string text) =>
        host.Children.Add(new Label { Text = text, FontSize = 13 });

    private static Border CreateCard(View content) => new Border
    {
        Padding = TailwindScale.Space(3),
        StrokeThickness = 1,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(10) },
        Content = content
    }.Themed("Stroke", "ThemeBorder");

    private static Button CreateButton(string text, Func<Task> action, bool outline = false, bool enabled = true)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[outline ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            IsEnabled = enabled,
            HorizontalOptions = LayoutOptions.Start
        };
        button.Clicked += async (_, _) => await action();
        return button;
    }

    private string GetRecordDetails(MigrationItem item) => _section switch
    {
        "products" => item.Category?.Name ?? "Uncategorized",
        "categories" => item.Description ?? string.Empty,
        "doYouKnow" => string.Join(" · ", new[] { item.CategoryTag, item.Active ? "Active" : string.Empty }.Where(value => !string.IsNullOrWhiteSpace(value))),
        "packs" => $"{item.ProductIds.Length} referenced products · {item.CategoryTag ?? "Health Pack"}",
        _ => item.Category?.Name ?? string.Empty
    };

    private static string FormatPrice(double? price) =>
        price is null ? "—" : $"₦{Math.Round(price.Value).ToString("N0", CultureInfo.InvariantCulture)}";

    private static List<T> ReadArray<T>(JsonElement payload, string property)
    {
        if (!TryGetProperty(payload, property, out var array) || array.ValueKind != JsonValueKind.Array)
            throw new JsonException($"The migration service did not return a '{property}' list.");
        return JsonSerializer.Deserialize<List<T>>(array.GetRawText(), JsonOptions) ?? [];
    }

    private static int GetInt(JsonElement payload, string property) =>
        TryGetProperty(payload, property, out var value) && value.TryGetInt32(out var result) ? result : 0;

    private static int GetCount(JsonElement payload, string property)
    {
        if (!TryGetProperty(payload, property, out var value))
            return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count))
            return count;
        return value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() : 0;
    }

    private static bool TryGetBoolean(JsonElement payload, string property, out bool value)
    {
        value = false;
        if (!TryGetProperty(payload, property, out var element)
            || element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;
        value = element.GetBoolean();
        return true;
    }

    private static bool TryGetStrings(JsonElement payload, string property, out string[] values)
    {
        values = [];
        if (!TryGetProperty(payload, property, out var element) || element.ValueKind != JsonValueKind.Array)
            return false;
        values = ReadStrings(element);
        return true;
    }

    private static string[] ReadStrings(JsonElement array) =>
        array.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? string.Empty)
            .ToArray();

    private static string[] ReadErrorMessages(JsonElement array) =>
        array.EnumerateArray()
            .Select(item =>
            {
                if (item.ValueKind == JsonValueKind.String)
                    return item.GetString() ?? string.Empty;
                return TryGetProperty(item, "error", out var error) && error.ValueKind == JsonValueKind.String
                    ? error.GetString() ?? string.Empty
                    : string.Empty;
            })
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .ToArray();

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }
}
