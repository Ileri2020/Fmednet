using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class AnalyticsPage : RoutedView, IQueryAttributable
{
    private bool _inventoryMode;
    private DateTime _from = DateTime.Today.AddDays(-30);
    private DateTime _to = DateTime.Today;
    private DatePicker? _fromPicker;
    private DatePicker? _toPicker;
    private VerticalStackLayout? _results;
    private Button? _exportButton;
    private JsonElement? _analyticsData;

    public AnalyticsPage()
    {
        InitializeComponent();
        PageLayout.CurrentPath = "/admin/analytics";
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _inventoryMode = query.TryGetValue("mode", out var value)
            && string.Equals(value?.ToString(), "inventory", StringComparison.OrdinalIgnoreCase);
        PageLayout.CurrentPath = _inventoryMode ? "/inventory/analytics" : "/admin/analytics";
        if (IsLoaded)
            _ = RenderAsync();
    }

    private async Task RenderAsync()
    {
        WorkspaceTitle.Text = _inventoryMode ? "Inventory analytics" : "Analytics dashboard";
        WorkspaceSubtitle.Text = _inventoryMode
            ? "Inventory, sales, purchasing, expense, and profit summary."
            : "Store performance and activity for the selected period.";
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            var isAdmin = string.Equals(user?.Role, "admin", StringComparison.OrdinalIgnoreCase);
            var allowed = isAdmin || (_inventoryMode && string.Equals(user?.Role, "staff", StringComparison.OrdinalIgnoreCase));
            if (!allowed)
            {
                WorkspaceNavigation.Content = null;
                Workspace.Children.Clear();
                _results = null;
                AddLabel(_inventoryMode ? "Staff access is required." : "Administrator access is required.", TailwindScale.Text("base"), true, true);
                Workspace.Children.Add(CreateButton("Open my account", async () => await PageLayout.NavigateToAsync("/account")));
                return;
            }

            if (WorkspaceNavigation.Content is null)
            {
                _fromPicker = new DatePicker { Date = _from };
                _toPicker = new DatePicker { Date = _to };
                var dateRange = new FlexLayout
                {
                    Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
                    Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                    AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.End
                };
                dateRange.Children.Add(DateControl("From", _fromPicker));
                dateRange.Children.Add(DateControl("To", _toPicker));
                dateRange.Children.Add(CreateButton("Load analytics", LoadAnalyticsAsync));
                _exportButton = CreateButton("Export CSV", ExportAnalyticsAsync);
                dateRange.Children.Add(_exportButton);
                WorkspaceNavigation.Content = dateRange;
            }
            if (_exportButton is not null) _exportButton.IsVisible = !_inventoryMode;
            if (_results is null)
            {
                Workspace.Children.Clear();
                _results = new VerticalStackLayout { Spacing = TailwindScale.Space(6) };
                Workspace.Children.Add(_results);
            }
            await LoadAnalyticsAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddLabel($"Analytics could not be loaded: {exception.Message}", error: true);
        }
    }

    private async Task LoadAnalyticsAsync()
    {
        if (_fromPicker is null || _toPicker is null || _results is null)
            return;
        _from = _fromPicker.Date.GetValueOrDefault().Date;
        _to = _toPicker.Date.GetValueOrDefault().Date;
        if (_from > _to)
        {
            await DisplayAlertAsync("Analytics", "The start date must be on or before the end date.", "OK");
            return;
        }

        _results.Children.Clear();
        _analyticsData = null;
        var placeholderCards = new EEE.Components.UI.TailwindGrid
        {
            Gap = TailwindScale.Space(4),
            RowGap = TailwindScale.Space(4)
        };
        EEE.Components.UI.TailwindStyle.SetClasses(placeholderCards, "grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-4");
        for (var i = 0; i < 4; i++)
        {
            var placeholder = new Border
            {
                Padding = TailwindScale.Space(4),
                StrokeThickness = 1,
                Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                Content = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 20, WidthRequest = 180 },
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 14, HorizontalOptions = LayoutOptions.Fill },
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 14, WidthRequest = 240 }
                    }
                }
            };
            placeholderCards.Children.Add(placeholder);
        }
        _results.Children.Add(placeholderCards);
        try
        {
            var endpoint = _inventoryMode ? "api/inventory/analytics" : "api/analytics";
            var fromText = new DateTimeOffset(_from.Date).ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
            var toText = new DateTimeOffset(_to.Date.AddDays(1).AddTicks(-1)).ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
            var data = await InventoryApi.GetAsync<JsonElement>(
                PageLayout.ApiBaseUrl, $"{endpoint}?from={Uri.EscapeDataString(fromText)}&to={Uri.EscapeDataString(toText)}");
            _results.Children.Clear();
            _analyticsData = data;
            if (_inventoryMode)
            {
                AddJsonSection(data, "summary");
                AddJsonArrays(data);
            }
            else
                RenderAdminAnalytics(data);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            _results.Children.Clear();
            AddLabel($"Analytics could not be loaded: {exception.Message}", error: true);
        }
    }

    private static View DateControl(string label, DatePicker picker)
    {
        var container = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Margin = new Thickness(0, 0, TailwindScale.Space(2), 0),
            Children = { SectionLabel(label), picker }
        };
        return container;
    }

        private void RenderAdminAnalytics(JsonElement data)
        {
            if (!data.TryGetProperty("kpis", out var kpis) || kpis.ValueKind != JsonValueKind.Object)
            {
                AddLabel("The analytics service returned no KPI data.", error: true);
                return;
            }

            AddLabel("Key metrics", TailwindScale.Text("xl"), true);
            var metricCards = new EEE.Components.UI.TailwindGrid { Gap = TailwindScale.Space(4), RowGap = TailwindScale.Space(4) };
            EEE.Components.UI.TailwindStyle.SetClasses(metricCards, "grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-4");
            var metrics = new[]
            {
                ("totalRevenue", "Revenue", true),
                ("totalOrders", "Paid orders", false),
                ("totalRefunds", "Refunds", true),
                ("newUsers", "New users", false),
                ("totalUsers", "Total users", false),
                ("newProducts", "New products", false),
                ("totalProducts", "Total products", false),
                ("newPosts", "New posts", false),
                ("totalPosts", "Total posts", false),
                ("totalBrands", "Brands", false),
                ("totalVisits", "Site visits", false),
                ("totalUniqueBrowsers", "Unique browsers", false)
            };
            foreach (var (key, title, currency) in metrics)
            {
                var value = kpis.TryGetProperty(key, out var item) ? item : default;
                var text = currency ? FormatCurrency(GetNumber(value)) : FormatValue(value);
                var card = MetricCard(title, text);
                metricCards.Children.Add(card);
            }
            _results?.Children.Add(metricCards);

            AddChartPair(data,
                ("revenueOverTime", "Revenue over time", "date", "revenue", true, (string[]?)null),
                ("cartStatusCounts", "Cart status distribution", "name", "value", false, (string[]?)null));
            AddChartPair(data,
                ("profitOverTime", "Profit and revenue analysis", "date", "profit", true, new[] { "revenue", "cost" }),
                ("topProducts", "Top selling products", "name", "quantity", false, (string[]?)null));
            AddChartPair(data,
                ("dailyVisits", "Daily site visits", "date", "count", false, (string[]?)null),
                ("refunds", "Refund reasons", "reason", "count", false, (string[]?)null));
            AddChartPair(data,
                ("postsByCategory", "Posts by category", "name", "value", false, (string[]?)null),
                ("userRoles", "User roles distribution", "name", "value", false, (string[]?)null));
            AddAdditionalMetricCards(kpis);
        }

        private void AddChartPair(
            JsonElement data,
            (string Property, string Title, string Label, string Value, bool Currency, string[]? Secondary) left,
            (string Property, string Title, string Label, string Value, bool Currency, string[]? Secondary) right)
        {
            var grid = new EEE.Components.UI.TailwindGrid
            {
                Gap = TailwindScale.Space(4),
                RowGap = TailwindScale.Space(4)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(grid, "grid-cols-1 md:grid-cols-2 lg:grid-cols-7 gap-4");
            var leftCard = CreateChartCard(data, left.Property, left.Title, left.Label, left.Value, left.Currency, left.Secondary);
            if (leftCard is not null)
            {
                EEE.Components.UI.TailwindStyle.SetClasses(leftCard, "lg:col-span-4");
                grid.Children.Add(leftCard);
            }
            var rightCard = CreateChartCard(data, right.Property, right.Title, right.Label, right.Value, right.Currency, right.Secondary);
            if (rightCard is not null)
            {
                EEE.Components.UI.TailwindStyle.SetClasses(rightCard, "lg:col-span-3");
                grid.Children.Add(rightCard);
            }
            if (grid.Children.Count > 0)
                _results?.Children.Add(grid);
        }

        private static Border? CreateChartCard(
            JsonElement data,
            string propertyName,
            string title,
            string labelKey,
            string valueKey,
            bool currency,
            string[]? secondaryKeys)
        {
            if (!data.TryGetProperty(propertyName, out var rows)
                || rows.ValueKind != JsonValueKind.Array)
                return null;

            var entries = rows.EnumerateArray().ToArray();
            var maximum = entries.Select(item => GetNumber(item, valueKey)).DefaultIfEmpty(0).Max();
            var content = new VerticalStackLayout
            {
                Padding = TailwindScale.Space(4),
                Spacing = TailwindScale.Space(2)
            };
            content.Children.Add(new Label
            {
                Text = title,
                FontSize = TailwindScale.Text("lg"),
                FontAttributes = FontAttributes.Bold,
                TextColor = ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
            });
            if (entries.Length == 0)
                content.Children.Add(new Label { Text = "No data for this period." });
            foreach (var item in entries)
            {
                var label = GetString(item, labelKey);
                var value = GetNumber(item, valueKey);
                var row = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(1),
                    Padding = new Thickness(TailwindScale.Space(2)),
                    BackgroundColor = ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White)
                };
                var heading = new Grid
                {
                    ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                    ColumnSpacing = TailwindScale.Space(2)
                };
                heading.Add(new Label { Text = label, LineBreakMode = LineBreakMode.TailTruncation }, 0);
                heading.Add(new Label
                {
                    Text = currency ? FormatCurrency(value) : value.ToString("N0", CultureInfo.CurrentCulture),
                    FontAttributes = FontAttributes.Bold
                }, 1);
                row.Children.Add(heading);
                row.Children.Add(new ProgressBar
                {
                    Progress = maximum <= 0 ? 0 : Math.Clamp(value / maximum, 0, 1),
                    ProgressColor = ThemeColor("ThemePrimaryLight", "ThemePrimaryDark", Colors.CornflowerBlue),
                    BackgroundColor = ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray)
                });
                if (secondaryKeys is not null)
                {
                    var details = secondaryKeys
                        .Where(key => item.TryGetProperty(key, out _))
                        .Select(key =>
                        {
                            item.TryGetProperty(key, out var secondary);
                            return $"{Humanize(key)} {FormatCurrency(GetNumber(secondary))}";
                        });
                    row.Children.Add(new Label { Text = string.Join(" · ", details), FontSize = TailwindScale.Text("xs") });
                }
                content.Children.Add(row);
            }
            return new Border
            {
                Padding = 0,
                Stroke = ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.Gray),
                BackgroundColor = ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(3) },
                Content = content
            };
        }

        private void AddAdditionalMetricCards(JsonElement kpis)
        {
            var cards = new EEE.Components.UI.TailwindGrid
            {
                Gap = TailwindScale.Space(4),
                RowGap = TailwindScale.Space(4)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(cards, "grid-cols-1 md:grid-cols-2 lg:grid-cols-5 gap-4");
            AddMetric("New users", "newUsers", "totalUsers");
            AddMetric("New products", "newProducts", "totalProducts");
            AddMetric("Unique browsers", "totalUniqueBrowsers", null, fullWidth: false);
            AddMetric("Brands", "totalBrands", null);
            AddMetric("New posts", "newPosts", "totalPosts");
            AddMetric("Site visits", "totalVisits", null);
            _results?.Children.Add(cards);

            void AddMetric(string title, string key, string? totalKey, bool fullWidth = true)
            {
                var value = kpis.TryGetProperty(key, out var item) ? FormatValue(item) : "0";
                var cardContent = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    HorizontalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Label { Text = value, FontSize = TailwindScale.Text("3xl"), FontAttributes = FontAttributes.Bold,
                            TextColor = ThemeColor("ThemePrimaryLight", "ThemePrimaryDark", Colors.Blue) },
                        new Label { Text = title, HorizontalTextAlignment = TextAlignment.Center,
                            TextColor = ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray) }
                    }
                };
                if (totalKey is not null)
                {
                    var total = kpis.TryGetProperty(totalKey, out var totalValue) ? FormatValue(totalValue) : "0";
                    cardContent.Children.Add(new Label
                    {
                        Text = $"Total: {total}",
                        FontSize = TailwindScale.Text("xs"),
                        HorizontalTextAlignment = TextAlignment.Center,
                        TextColor = ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray)
                    });
                }
                var card = new Border
                {
                    Padding = TailwindScale.Space(4),
                    Stroke = ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.Gray),
                    BackgroundColor = ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(3) },
                    Content = cardContent
                };
                if (fullWidth)
                    EEE.Components.UI.TailwindStyle.SetClasses(card, "lg:col-span-2");
                cards.Children.Add(card);
            }
        }

        private async Task ExportAnalyticsAsync()
        {
            if (_analyticsData is not { ValueKind: JsonValueKind.Object } data)
            {
                await DisplayAlertAsync("Analytics export", "Load analytics before exporting.", "OK");
                return;
            }

            try
            {
                var csv = BuildAnalyticsCsv(data);
                var filePath = Path.Combine(FileSystem.CacheDirectory, $"{AppEnvironment.AppSlug}-analytics-{_from:yyyyMMdd}-{_to:yyyyMMdd}.csv");
                await File.WriteAllTextAsync(filePath, csv);
                await Share.Default.RequestAsync(new ShareFileRequest("Export analytics", new ShareFile(filePath)));
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException or TaskCanceledException)
            {
                await DisplayAlertAsync("Analytics export failed", exception.Message, "OK");
            }
        }

        private string BuildAnalyticsCsv(JsonElement data)
        {
            var builder = new System.Text.StringBuilder();
            builder.AppendLine("Date range,From,To");
            builder.AppendLine($"Selected period,{Csv(_from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))},{Csv(_to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}");
            builder.AppendLine();
            foreach (var section in data.EnumerateObject())
            {
                if (section.Value.ValueKind == JsonValueKind.Object)
                {
                    builder.AppendLine(Csv(section.Name));
                    builder.AppendLine("Metric,Value");
                    foreach (var metric in section.Value.EnumerateObject())
                        builder.AppendLine($"{Csv(metric.Name)},{Csv(FormatValue(metric.Value))}");
                }
                else if (section.Value.ValueKind == JsonValueKind.Array)
                {
                    builder.AppendLine(Csv(section.Name));
                    var rows = section.Value.EnumerateArray().ToArray();
                    if (rows.Length == 0 || rows[0].ValueKind != JsonValueKind.Object)
                    {
                        builder.AppendLine("Value");
                        foreach (var row in rows)
                            builder.AppendLine(Csv(FormatValue(row)));
                    }
                    else
                    {
                        var columns = rows[0].EnumerateObject().Select(property => property.Name).ToArray();
                        builder.AppendLine(string.Join(",", columns.Select(Csv)));
                        foreach (var row in rows)
                            builder.AppendLine(string.Join(",", columns.Select(column =>
                                row.TryGetProperty(column, out var value) ? Csv(FormatValue(value)) : string.Empty)));
                    }
                }
            }
            return builder.ToString();
        }

        private static string Csv(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

        private static double GetNumber(JsonElement item, string propertyName) =>
            item.ValueKind == JsonValueKind.Object
            && item.TryGetProperty(propertyName, out var value)
            && value.TryGetDouble(out var number)
                ? number
                : 0;

        private static double GetNumber(JsonElement value) =>
            value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : 0;

        private static string GetString(JsonElement item, string propertyName) =>
            item.ValueKind == JsonValueKind.Object
            && item.TryGetProperty(propertyName, out var value)
                ? FormatValue(value)
                : string.Empty;

        private static string FormatCurrency(double value) => $"₦{value:N0}";

    private void AddJsonSection(JsonElement data, string key)
    {
        if (!data.TryGetProperty(key, out var summary) || summary.ValueKind != JsonValueKind.Object)
        {
            AddLabel("The analytics service returned no summary data.");
            return;
        }
        AddLabel(key.Equals("kpis", StringComparison.OrdinalIgnoreCase) ? "Key metrics" : "Inventory summary", TailwindScale.Text("xl"), true);
        var cards = new EEE.Components.UI.TailwindGrid { Gap = TailwindScale.Space(4), RowGap = TailwindScale.Space(4) };
        EEE.Components.UI.TailwindStyle.SetClasses(cards, "grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4");
        foreach (var property in summary.EnumerateObject())
        {
            var card = MetricCard(property.Name, FormatValue(property.Value));
            cards.Children.Add(card);
        }
        (_results ?? Workspace).Children.Add(cards);
    }

    private void AddJsonArrays(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object)
            return;
        foreach (var property in data.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Array || property.Value.GetArrayLength() == 0)
                continue;
            AddLabel($"{Humanize(property.Name)} · {property.Value.GetArrayLength()} records", TailwindScale.Text("lg"), true);
            foreach (var item in property.Value.EnumerateArray().Take(12))
            {
                if (item.ValueKind == JsonValueKind.Object)
                {
                    var fields = item.EnumerateObject().Take(5)
                        .Select(field => $"{Humanize(field.Name)}: {FormatValue(field.Value)}");
                    (_results ?? Workspace).Children.Add(new Border
                    {
                        Padding = TailwindScale.Space(3),
                        Margin = new Thickness(0, TailwindScale.Space(0.5)),
                        Stroke = ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.Gray),
                        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(2.5) },
                        BackgroundColor = ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
                        Content = new Label
                        {
                            Text = string.Join(" · ", fields), FontSize = TailwindScale.Text("sm"),
                            TextColor = ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
                        }
                    });
                }
                else
                    (_results ?? Workspace).Children.Add(new Label
                    {
                        Text = FormatValue(item), FontSize = TailwindScale.Text("sm"),
                        TextColor = ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
                    });
            }
        }
    }

    private static Border MetricCard(string title, string value) =>
        new()
        {
            Padding = TailwindScale.Space(4),
            Stroke = ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.Gray),
            BackgroundColor = ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
            HorizontalOptions = LayoutOptions.Fill,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(3) },
            Content = new VerticalStackLayout
            {
                Children =
                {
                    new Label { Text = Humanize(title), FontSize = TailwindScale.Text("xs"), TextColor = ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray) },
                    new Label { Text = value, FontSize = TailwindScale.Text("xl"), FontAttributes = FontAttributes.Bold, TextColor = ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black) }
                }
            }
        };

    private void AddLabel(string text, double size = 14, bool bold = false, bool error = false) =>
        (_results ?? Workspace).Children.Add(new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            TextColor = ThemeColor(error ? "ThemeDestructiveLight" : "ThemeForegroundLight", error ? "ThemeDestructiveDark" : "ThemeForegroundDark", error ? Colors.Red : Colors.Black)
        });

    private static Label SectionLabel(string text) => new()
    {
        Text = text,
        FontSize = TailwindScale.Text("sm"),
        FontAttributes = FontAttributes.Bold,
        TextColor = ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
    };

    private static string FormatValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDouble(out var number) => number.ToString("N0", CultureInfo.CurrentCulture),
        JsonValueKind.String => value.GetString() ?? string.Empty,
        JsonValueKind.True => "Yes",
        JsonValueKind.False => "No",
        JsonValueKind.Null => "—",
        JsonValueKind.Array => $"{value.GetArrayLength()} items",
        JsonValueKind.Object => "Details",
        _ => value.ToString()
    };

    private static string Humanize(string text) =>
        string.Concat(text.Select((character, index) =>
            index > 0 && char.IsUpper(character) ? $" {character}" : character.ToString())).Replace('_', ' ');

    private static Button CreateButton(string text, Func<Task> onClick)
    {
        var button = new Button
        {
            Text = text,
            Style = Application.Current?.Resources["ThemeButtonPrimary"] as Style,
            FontSize = TailwindScale.Text("sm")
        };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }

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
}
