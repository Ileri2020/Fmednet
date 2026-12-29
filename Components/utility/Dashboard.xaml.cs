using EEE.ClientApp.Pages;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.Components.Utility;

public partial class Dashboard : ContentView
{
    public static readonly BindableProperty ApiBaseUrlProperty =
        BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(Dashboard), string.Empty,
            propertyChanged: OnApiBaseUrlChanged);
    public static readonly BindableProperty IsLoadingProperty =
        BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(Dashboard), false);
    public static readonly BindableProperty HasStatusProperty =
        BindableProperty.Create(nameof(HasStatus), typeof(bool), typeof(Dashboard), false);
    public static readonly BindableProperty StatusMessageProperty =
        BindableProperty.Create(nameof(StatusMessage), typeof(string), typeof(Dashboard), string.Empty);

    public Dashboard()
    {
        InitializeComponent();
        Loaded += async (_, _) => await LoadAsync();
    }

    public string ApiBaseUrl
    {
        get => (string)GetValue(ApiBaseUrlProperty);
        set => SetValue(ApiBaseUrlProperty, value);
    }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); private set => SetValue(IsLoadingProperty, value); }
    public bool HasStatus { get => (bool)GetValue(HasStatusProperty); private set => SetValue(HasStatusProperty, value); }
    public string StatusMessage { get => (string)GetValue(StatusMessageProperty); private set => SetValue(StatusMessageProperty, value); }

    private static void OnApiBaseUrlChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((Dashboard)bindable).OnApiChanged();

    private void OnApiChanged()
    {
        if (IsLoaded)
            _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (IsLoading || string.IsNullOrWhiteSpace(ApiBaseUrl))
            return;
        IsLoading = true;
        HasStatus = false;
        try
        {
            var from = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var to = DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var data = await InventoryApi.GetAsync<System.Text.Json.JsonElement>(
                ApiBaseUrl,
                $"api/analytics?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}");
            MetricCards.Children.Clear();
            if (data.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                if (data.TryGetProperty("kpis", out var kpis) && kpis.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    foreach (var item in kpis.EnumerateObject())
                        MetricCards.Children.Add(CreateMetricCard(Humanize(item.Name), Format(item.Value)));
                }
            }
            if (MetricCards.Children.Count == 0)
                MetricCards.Children.Add(CreateMetricCard("Status", "Analytics ready"));
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or TaskCanceledException)
        {
            StatusMessage = exception.Message;
            HasStatus = true;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private static Border CreateMetricCard(string title, string value) => new()
    {
        Padding = TailwindScale.Space(4),
        HorizontalOptions = LayoutOptions.Fill,
        Stroke = ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.Gray),
        BackgroundColor = ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(3) },
        Content = new VerticalStackLayout
        {
            Children =
            {
                new Label { Text = title, FontSize = TailwindScale.Text("xs"), TextColor = ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray) },
                new Label { Text = value, FontSize = TailwindScale.Text("lg"), FontAttributes = FontAttributes.Bold, TextColor = ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black) }
            }
        }
    };

    private static Color ThemeColor(string lightKey, string darkKey, Color fallback)
    {
        var dark = Application.Current is { } app
            && (app.UserAppTheme == AppTheme.Dark
                || (app.UserAppTheme == AppTheme.Unspecified && app.RequestedTheme == AppTheme.Dark));
        if (Application.Current is { } current
            && current.Resources.TryGetValue(dark ? darkKey : lightKey, out var value)
            && value is Color color)
            return color;
        return fallback;
    }

    private static string Format(System.Text.Json.JsonElement value) => value.ValueKind switch
    {
        System.Text.Json.JsonValueKind.Number when value.TryGetDecimal(out var number) => $"₦{number:N0}",
        System.Text.Json.JsonValueKind.String => value.GetString() ?? string.Empty,
        System.Text.Json.JsonValueKind.Null => "—",
        _ => value.ToString()
    };

    private static string Humanize(string text) =>
        string.Concat(text.Select((character, index) =>
            index > 0 && char.IsUpper(character) ? $" {character}" : character.ToString())).Replace('_', ' ');
}
