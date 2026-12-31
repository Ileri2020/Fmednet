using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class ExpensesPage : RoutedView, IQueryAttributable
{
    private const double ExpenseFormTableWidth = 940;
    private const double ExpenseHistoryTableWidth = 1040;
    private readonly List<ExpenseDraft> _drafts = [];
    private string _path = string.Empty;
    private string _activeExpenseMode = "quick";
    private string? _from;
    private string? _to;
    private DateTime _date = DateTime.Today;
    private DatePicker? _viewDatePicker;
    private DatePicker? _rangeFromPicker;
    private DatePicker? _rangeToPicker;
    private Label? _draftTotal;
    private Button? _expenseAddRowButton;

    public ExpensesPage()
    {
        InitializeComponent();
        ConfigureViewDialog();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _path = Query(query, "path") ?? string.Empty;
        var mode = Query(query, "mode");
        if (mode is "quick" or "multi")
            _activeExpenseMode = mode;
        _from = Query(query, "from");
        _to = Query(query, "to");
        RefreshInitialLoadForRouteChange(RenderAsync);
    }

    private async Task RenderAsync()
    {
        Workspace.Children.Clear();
        AddHeading(IsHistory ? "Expense history" : "Expense ledger",
            IsHistory ? $"Saved expense records from the {AppEnvironment.Name} service." : "Capture one-off costs and expenses shared over a time frame.");
        AddNavigation();
        if (IsHistory)
            Workspace.Children.Add(CreateButton("Back to expenses", async () =>
                await PageLayout.NavigateToAsync("/expenses"), outline: true));
        var initialLoadingShell = IsHistory
            ? CreateExpenseHistorySkeleton()
            : CreateExpenseFormSkeleton();
        Workspace.Children.Add(initialLoadingShell);

        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (user is null)
            {
                var returnTo = CreateRouteWithQuery("/expenses",
                    ("path", _path),
                    ("mode", _activeExpenseMode),
                    ("from", _from),
                    ("to", _to));
                Workspace.Children.Remove(initialLoadingShell);
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(returnTo));
                return;
            }

            if (IsHistory)
            {
                var expenses = await LoadExpensesAsync();
                Workspace.Children.Remove(initialLoadingShell);
                AddExpenseList(expenses);
                return;
            }

            Workspace.Children.Remove(initialLoadingShell);
            AddExpenseForm(_activeExpenseMode == "multi");
            var loadingShell = CreateExpenseHistorySkeleton();
            Workspace.Children.Add(loadingShell);
            var saved = await LoadExpensesAsync();
            Workspace.Children.Remove(loadingShell);
            AddLabel($"Saved expenses · {saved.Count} record(s)", 20, true);
            AddExpenseList(saved);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            Workspace.Children.Remove(initialLoadingShell);
            Workspace.Children.Remove(Workspace.Children.OfType<VerticalStackLayout>()
                .FirstOrDefault(layout => layout.AutomationId == "ExpenseHistoryLoadingShell"));
            if (exception is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized })
            {
                var returnTo = CreateRouteWithQuery("/expenses",
                    ("path", _path),
                    ("mode", _activeExpenseMode),
                    ("from", _from),
                    ("to", _to));
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(returnTo));
                return;
            }
            AddLabel($"Expense service unavailable: {exception.Message}", 14, false, true);
        }
    }

    private bool IsHistory => !string.IsNullOrWhiteSpace(_path);

    private static View CreateExpenseHistorySkeleton() => new VerticalStackLayout
    {
        AutomationId = "ExpenseHistoryLoadingShell",
        Spacing = TailwindScale.Space(2),
        Children =
        {
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 }
        }
    };

    private static View CreateExpenseFormSkeleton() => new VerticalStackLayout
    {
        AutomationId = "ExpenseFormLoadingShell",
        Spacing = TailwindScale.Space(3),
        Children =
        {
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 100 },
            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 }
        }
    };

    private void ConfigureViewDialog()
    {
        _viewDatePicker = new DatePicker { Date = DateTime.Today };
        _rangeFromPicker = new DatePicker { Date = DateTime.Today };
        _rangeToPicker = new DatePicker { Date = DateTime.Today };
        ViewExpensesDialog.BodyContent = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                CreateInlineLabel("Single date", 13, true),
                _viewDatePicker,
                CreateInlineLabel("Range from", 13, true),
                _rangeFromPicker,
                CreateInlineLabel("Range to", 13, true),
                _rangeToPicker
            }
        };
        var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        actions.Children.Add(CreateButton("All", async () =>
        {
            ViewExpensesDialog.IsOpen = false;
            await PageLayout.NavigateToAsync("/expenses/all");
        }, outline: true));
        actions.Children.Add(CreateButton("View", async () =>
        {
            var from = _rangeFromPicker.Date.GetValueOrDefault().Date;
            var to = _rangeToPicker.Date.GetValueOrDefault().Date;
            var path = from != DateTime.Today || to != DateTime.Today
                ? $"/expenses/{from:yyyy-MM-dd}_to_{to:yyyy-MM-dd}"
                : $"/expenses/{_viewDatePicker.Date:yyyy-MM-dd}";
            ViewExpensesDialog.IsOpen = false;
            await PageLayout.NavigateToAsync(path);
        }));
        ViewExpensesDialog.FooterContent = actions;
    }

    private void AddExpenseForm(bool isMulti)
    {
        var datePicker = new DatePicker
        {
            Date = _date,
            MaximumDate = DateTime.Today.AddYears(2),
            MaximumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize40", 160),
            BackgroundColor = Colors.Transparent
        };
        SetThemeColor(datePicker, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        datePicker.DateSelected += (_, args) => _date = args.NewDate.GetValueOrDefault().Date;

        _draftTotal = CreateInlineLabel("Draft total: ₦0", 18, true);
        var form = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            HorizontalOptions = LayoutOptions.Fill
        };
        form.Children.Add(new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = TailwindScale.Space(2),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(0.5),
                    Children =
                    {
                        CreateInlineLabel(isMulti ? "Multiple expenses" : "Quick expense", 19, true),
                        CreateInlineLabel(isMulti
                            ? "Record several costs together, including expenses shared over a date range."
                            : "Record one expense quickly, including an optional shared date range.", 13)
                    }
                },
                _draftTotal
            }
        });
        Grid.SetColumn(_draftTotal, 1);
        var dateField = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(0.5),
            MaximumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize40", 160)
        };
        dateField.Children.Add(CreateInlineLabel("Expense date", 13, true));
        dateField.Children.Add(datePicker);
        form.Children.Add(dateField);
        var rows = new VerticalStackLayout { Spacing = 0, WidthRequest = ExpenseFormTableWidth };
        rows.Children.Add(CreateExpenseFormHeader());
        var table = new EEE.Components.UI.Table
        {
            BodyContent = rows,
            WidthRequest = ExpenseFormTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        form.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        });
        _drafts.Clear();
        _expenseAddRowButton = null;
        if (isMulti)
        {
            var addRowButton = CreateButton("Add row", () =>
            {
                AddDraft(rows, allowRemove: true);
                return Task.CompletedTask;
            }, outline: true);
            _expenseAddRowButton = addRowButton;
            AddDraft(rows, allowRemove: true);
            AddDraft(rows, allowRemove: true);
            AddDraft(rows, allowRemove: true);
            rows.Children.Add(addRowButton);
        }
        else
            AddDraft(rows, allowRemove: false);

        var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        actions.Children.Add(CreateButton("Save expenses", async () => await SaveAsync(), outline: false));
        form.Children.Add(actions);
        Workspace.Children.Add(CreateCard(form));
    }

    private void AddDraft(VerticalStackLayout container, bool allowRemove)
    {
        var draft = new ExpenseDraft();
        var name = new Entry { Placeholder = "Expense name (e.g. Transport)" };
        var amount = new Entry { Placeholder = "Amount (₦)", Keyboard = Keyboard.Numeric };
        var span = new CheckBox();
        var from = new DatePicker { Date = _date };
        var to = new DatePicker { Date = _date };
        var spanDates = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(170), new ColumnDefinition(170)],
            ColumnSpacing = TailwindScale.Space(1)
        };
        spanDates.Add(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(0.5),
            Children = { new Label { Text = "From", FontSize = 11 }, from }
        });
        spanDates.Add(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(0.5),
            Children = { new Label { Text = "To", FontSize = 11 }, to }
        }, 1);
        spanDates.IsVisible = false;
        span.CheckedChanged += (_, args) => spanDates.IsVisible = args.Value;
        amount.TextChanged += (_, _) => UpdateDraftTotal();

        var row = CreateExpenseTableRow(ExpenseFormTableWidth, 260, 130, 100, 350, 100);
        AddExpenseTableCell(row, name, 0);
        AddExpenseTableCell(row, amount, 1);
        AddExpenseTableCell(row, new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children = { span, new Label { Text = "Shared", VerticalTextAlignment = TextAlignment.Center } }
        }, 2);
        AddExpenseTableCell(row, spanDates, 3);
        if (allowRemove)
        {
            var remove = CreateButton("Remove", () =>
            {
                _drafts.Remove(draft);
                container.Children.Remove(row);
                UpdateDraftTotal();
                return Task.CompletedTask;
            }, outline: true);
            AddExpenseTableCell(row, remove, 4);
        }
        else
            AddExpenseTableCell(row, new Label { Text = "—", HorizontalTextAlignment = TextAlignment.Center }, 4);
        var addButtonIndex = container.Children.IndexOf(_expenseAddRowButton);
        if (addButtonIndex >= 0)
            container.Children.Insert(addButtonIndex, row);
        else
            container.Children.Add(row);
        draft.Name = name;
        draft.Amount = amount;
        draft.Span = span;
        draft.SpanFrom = from;
        draft.SpanTo = to;
        _drafts.Add(draft);
    }

    private async Task SaveAsync()
    {
        var validDrafts = _drafts.Where(row =>
            !string.IsNullOrWhiteSpace(row.Name.Text) && !string.IsNullOrWhiteSpace(row.Amount.Text)).ToList();
        if (validDrafts.Count == 0)
        {
            await DisplayAlertAsync("Expenses", "Add an expense name and amount first.", "OK");
            return;
        }
        var rows = new List<ExpenseCreateRow>();
        foreach (var draft in validDrafts)
        {
            if (!double.TryParse(draft.Amount.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
                || !double.IsFinite(amount) || amount < 0)
            {
                await DisplayAlertAsync("Expenses", $"Enter a valid non-negative amount for {draft.Name.Text}.", "OK");
                return;
            }
            if (draft.Span.IsChecked && draft.SpanFrom.Date.GetValueOrDefault().Date > draft.SpanTo.Date.GetValueOrDefault().Date)
            {
                await DisplayAlertAsync("Expenses", $"The date range for {draft.Name.Text} is invalid.", "OK");
                return;
            }
            rows.Add(new ExpenseCreateRow
            {
                Name = draft.Name.Text!.Trim(),
                Amount = amount,
                Span = draft.Span.IsChecked,
                SpanFrom = draft.Span.IsChecked ? draft.SpanFrom.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
                SpanTo = draft.Span.IsChecked ? draft.SpanTo.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null
            });
        }

        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Post, "api/expenses",
                new { date = _date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), rows });
            await DisplayAlertAsync("Expenses", "Expenses saved.", "OK");
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to save expenses", exception.Message, "OK");
        }
    }

    private async Task<List<ExpenseRecord>> LoadExpensesAsync()
    {
        var path = "api/expenses";
        if (IsHistory && _path.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(_from) || !string.IsNullOrWhiteSpace(_to))
            {
                var from = _from ?? _to!;
                var to = _to ?? _from!;
                path += $"?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
            }
        }
        else if (IsHistory && (!string.IsNullOrWhiteSpace(_from) || !string.IsNullOrWhiteSpace(_to)))
        {
            var from = _from ?? _to!;
            var to = _to ?? _from!;
            path += $"?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
        }
        else if (IsHistory)
        {
            var range = _path.Split("_to_", StringSplitOptions.None);
            var from = range[0];
            var to = range.Length > 1 ? range[1] : from;
            path += $"?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
        }
        return await InventoryApi.GetAsync<List<ExpenseRecord>>(PageLayout.ApiBaseUrl, path);
    }

    private void AddExpenseList(List<ExpenseRecord> expenses)
    {
        if (expenses.Count == 0)
        {
            AddLabel("No saved expenses found.", 14);
            return;
        }

        var rows = new VerticalStackLayout { Spacing = 0, WidthRequest = ExpenseHistoryTableWidth };
        var header = CreateExpenseTableRow(ExpenseHistoryTableWidth, 150, 440, 300, 150);
        var headings = new[] { "Date", "Expenses", "Shared spans", "Total" };
        for (var index = 0; index < headings.Length; index++)
        {
            var label = new Label
            {
                Text = headings[index],
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center
            };
            AddExpenseTableCell(header, label, index, true);
        }
        rows.Children.Add(header);
        foreach (var expense in expenses.OrderByDescending(item => item.Date))
        {
            var names = string.Join(", ", expense.Items.Select(item => $"{item.Name} (₦{item.Amount:N0})"));
            var spans = expense.Items.Where(item => item.Span)
                .Select(item => item.SpanFrom.HasValue && item.SpanTo.HasValue
                    ? $"{item.SpanFrom.Value.ToLocalTime():MMM d}–{item.SpanTo.Value.ToLocalTime():MMM d}"
                    : "Shared").ToList();
            var row = CreateExpenseTableRow(ExpenseHistoryTableWidth, 150, 440, 300, 150);
            AddExpenseTableCell(row, new Label { Text = expense.Date.ToLocalTime().ToString("MMM d, yyyy") }, 0);
            AddExpenseTableCell(row, new Label { Text = string.IsNullOrWhiteSpace(names) ? "No expense items" : names }, 1);
            AddExpenseTableCell(row, new Label { Text = spans.Count > 0 ? string.Join(", ", spans) : "-" }, 2);
            AddExpenseTableCell(row, new Label { Text = $"₦{expense.Total:N0}", FontAttributes = FontAttributes.Bold }, 3);
            rows.Children.Add(row);
        }
        var table = new EEE.Components.UI.Table
        {
            BodyContent = rows,
            WidthRequest = ExpenseHistoryTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        });
    }

    private static Grid CreateExpenseFormHeader()
    {
        var header = CreateExpenseTableRow(ExpenseFormTableWidth, 260, 130, 100, 350, 100);
        var headings = new[] { "Expense name", "Amount", "Span", "Shared dates", "Action" };
        for (var index = 0; index < headings.Length; index++)
        {
            var label = new Label
            {
                Text = headings[index],
                FontAttributes = FontAttributes.Bold,
                HorizontalTextAlignment = TextAlignment.Center
            };
            AddExpenseTableCell(header, label, index, true);
        }
        return header;
    }

    private static Grid CreateExpenseTableRow(double width, params double[] columnWidths)
    {
        var row = new Grid
        {
            WidthRequest = width,
            RowDefinitions = [new RowDefinition(GridLength.Auto)],
            ColumnSpacing = 0
        };
        foreach (var columnWidth in columnWidths)
            row.ColumnDefinitions.Add(new ColumnDefinition(columnWidth));
        return row;
    }

    private static void AddExpenseTableCell(Grid row, View content, int column, bool isHeader = false)
    {
        var border = new Border
        {
            StrokeThickness = 0.5,
            Padding = isHeader ? new Thickness(8, 8) : new Thickness(6, 5),
            Content = content,
            VerticalOptions = LayoutOptions.Fill
        };
        SetThemeColor(border, Border.BackgroundColorProperty,
            isHeader ? "ThemeSecondaryLight" : "ThemeMutedLight",
            isHeader ? "ThemeSecondaryDark" : "ThemeMutedDark");
        SetThemeColor(border, Border.StrokeProperty, "ThemeBorderLight", "ThemeBorderDark");
        row.Add(border, column);
    }

    private static void SetThemeColor(BindableObject target, BindableProperty property, string lightKey, string darkKey)
    {
        var brush = new SolidColorBrush();
        brush.SetAppThemeColor(SolidColorBrush.ColorProperty,
            (Color)Application.Current!.Resources[lightKey],
            (Color)Application.Current.Resources[darkKey]);
        target.SetValue(property, brush);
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
        SetThemeColor(border, Border.StrokeProperty, "ThemeBorderLight", "ThemeBorderDark");
        return border;
    }

    private void AddNavigation()
    {
        ExpenseTabTriggers.Children.Clear();
        ExpenseTabTriggers.Children.Add(CreateExpenseModeButton("Quick expenses", "quick"));
        ExpenseTabTriggers.Children.Add(CreateExpenseModeButton("Multi expenses", "multi"));
        ExpenseTabTriggers.Children.Add(CreateExpenseActionButton("View expenses", () =>
        {
            ViewExpensesDialog.IsOpen = true;
            return Task.CompletedTask;
        }));
        ExpenseTabTriggers.Children.Add(CreateExpenseActionButton("Today", async () =>
            await PageLayout.NavigateToAsync($"/expenses/{DateTime.Today:yyyy-MM-dd}")));
        ExpenseTabScroll.IsVisible = true;
    }

    private Button CreateExpenseModeButton(string text, string mode)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[
                _activeExpenseMode == mode ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120),
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize10", 40),
            CornerRadius = 8
        };
        button.Clicked += async (_, _) =>
            await PageLayout.NavigateToAsync($"/expenses?mode={mode}");
        return button;
    }

    private static Button CreateExpenseActionButton(string text, Func<Task> onClick)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources["ThemeButtonPrimary"],
            MinimumWidthRequest = 110,
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize10", 40),
            CornerRadius = 8
        };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }

    private void UpdateDraftTotal()
    {
        if (_draftTotal is null)
            return;
        var total = _drafts.Sum(row =>
            double.TryParse(row.Amount.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
                ? Math.Max(0, amount)
                : 0);
        _draftTotal.Text = $"Draft total: ₦{total:N0}";
    }

    private void AddHeading(string title, string subtitle)
    {
        AddLabel(title, 28, true);
        AddLabel(subtitle, 14);
    }

    private Label AddLabel(string text, double size = 14, bool bold = false, bool error = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        }.Themed("TextColor", error ? "ThemeDestructive" : "ThemeForeground");
        SetThemeColor(label, Label.TextColorProperty,
            error ? "ThemeDestructiveLight" : "ThemeForegroundLight",
            error ? "ThemeDestructiveDark" : "ThemeForegroundDark");
        Workspace.Children.Add(label);
        return label;
    }

    private static Label CreateInlineLabel(string text, double size = 14, bool bold = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        }.Themed("TextColor", "ThemeForeground");
        SetThemeColor(label, Label.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        return label;
    }

    private static string? Query(IDictionary<string, object> query, string key) =>
        query.TryGetValue(key, out var value) ? Uri.UnescapeDataString(value?.ToString() ?? string.Empty) : null;

    private static Button CreateButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[outline ? "ThemeButtonOutline" : "ThemeButtonPrimary"]
        };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }

    private sealed class ExpenseDraft
    {
        public Entry Name { get; set; } = new();
        public Entry Amount { get; set; } = new();
        public CheckBox Span { get; set; } = new();
        public DatePicker SpanFrom { get; set; } = new();
        public DatePicker SpanTo { get; set; } = new();
    }
}
