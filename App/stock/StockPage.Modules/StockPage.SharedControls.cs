using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage
{

    private void AddHeading(string title, string subtitle)
    {
        WorkspaceTitle.Text = title;
        WorkspaceSubtitle.Text = subtitle;
    }

    private void AddMessage(string text, bool isError = false) =>
        Workspace.Children.Add(CreateLabel(text, 14, false, isError));

    private List<View> AddLoadingCards(int count)
    {
        var cards = new List<View>(count);
        for (var index = 0; index < count; index++)
        {
            var card = new Border
            {
                Padding = TailwindScale.Space(4),
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                Content = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize5", 20), WidthRequest = 210 },
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize3_5", 14), HorizontalOptions = LayoutOptions.Fill },
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize3_5", 14), WidthRequest = 260 }
                    }
                }
            }.Themed("Stroke", "ThemeBorder");
            Workspace.Children.Add(card);
            cards.Add(card);
        }
        return cards;
    }

    private void RemoveLoadingCards(IEnumerable<View> cards)
    {
        foreach (var card in cards) Workspace.Children.Remove(card);
    }

    private static Label CreateLabel(string text, double size = 14, bool bold = false, bool isError = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None
        };
        SetThemeColor(label, Label.TextColorProperty,
            isError ? "ThemeDestructiveLight" : "ThemeForegroundLight",
            isError ? "ThemeDestructiveDark" : "ThemeForegroundDark");
        return label;
    }

    private static void SetThemeColor(BindableObject target, BindableProperty property, string lightKey, string darkKey) =>
        target.SetAppThemeColor(property,
            (Color)Application.Current!.Resources[lightKey],
            (Color)Application.Current.Resources[darkKey]);

    private static Entry NumberEntry(string placeholder) =>
        new() { Placeholder = placeholder, Keyboard = Keyboard.Numeric };

    private static Button CreateButton(string text, Func<Task> onClick)
    {
        var button = new Button { Text = text, CornerRadius = 4 };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }

    private static Button CreateActionButton(string text, Action onClick)
    {
        var button = new Button { Text = text, CornerRadius = 4 };
        button.Clicked += (_, _) => onClick();
        return button;
    }

    private static Border CreateCard(View content)
    {
        var border = new Border
        {
            Content = content,
            Padding = TailwindScale.Space(3),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 }
        };
        SetThemeColor(border, Border.BackgroundColorProperty, "ThemeSurfaceLight", "ThemeSurfaceDark");
        var stroke = new SolidColorBrush();
        stroke.SetAppThemeColor(SolidColorBrush.ColorProperty,
            (Color)Application.Current!.Resources["ThemeBorderLight"],
            (Color)Application.Current.Resources["ThemeBorderDark"]);
        border.Stroke = stroke;
        return border;
    }

    private static (View View, DatePicker From, DatePicker To) CreateDateRangeInputs(string from, string to)
    {
        var fromPicker = new DatePicker { Date = ParseDate(from) ?? DateTime.Today.AddDays(-7) };
        var toPicker = new DatePicker { Date = ParseDate(to) ?? DateTime.Today };
        var grid = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = TailwindScale.Space(2)
        };
        grid.Add(fromPicker);
        grid.Add(toPicker, 1);
        return (grid, fromPicker, toPicker);
    }

    private static bool IsRangePath(string path) =>
        path.Equals("all", StringComparison.OrdinalIgnoreCase)
        || DateTime.TryParse(path.Split("_to_", StringSplitOptions.None)[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static (string From, string To) GetRange(string token)
    {
        if (token.Equals("all", StringComparison.OrdinalIgnoreCase))
            return (string.Empty, string.Empty);
        var parts = token.Split("_to_", StringSplitOptions.None);
        return (parts[0], parts.Length > 1 ? parts[1] : parts[0]);
    }

    private static DateTime? ParseDate(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date.Date : null;

    private static double ParseNumber(string? value) =>
        double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : 0;

    private static double? ParseNullableNumber(string? value) =>
        double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static string EmptyAsDash(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string? GetQueryValue(IDictionary<string, object> query, string key) =>
        query.TryGetValue(key, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
}
