using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class VitalsPage : RoutedView
{
    private readonly List<string> _customers = [];
    private Picker? _customerPicker;
    private Entry? _search;
    private Entry? _systolic;
    private Entry? _diastolic;
    private Entry? _pulse;
    private Entry? _bloodSugar;
    private DatePicker? _date;
    private VerticalStackLayout? _readingList;
    private Label? _customerSelectionSummary;
    private string? _selectedCustomer;

    public VitalsPage()
    {
        InitializeComponent();
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    private async Task RenderAsync()
    {
        Workspace.Children.Clear();
        AddLabel("Vitals", 30, true);
        AddLabel("Record blood pressure and pulse, and review a customer's saved readings.");
        var loadingShell = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            Children =
            {
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 24, WidthRequest = 180 },
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 110 }
            }
        };
        Workspace.Children.Add(loadingShell);
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (!string.Equals(user?.Role, "admin", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(user?.Role, "staff", StringComparison.OrdinalIgnoreCase))
            {
                Workspace.Children.Remove(loadingShell);
                AddLabel("Only authorized staff can record or view customer vital readings.", 16, true, true);
                return;
            }

            _customers.Clear();
            _customers.AddRange(await InventoryApi.GetAsync<List<string>>(PageLayout.ApiBaseUrl, "api/inventory/customers"));
            Workspace.Children.Remove(loadingShell);
            _search = new Entry { Placeholder = "Search customer name" };
            _customerPicker = new Picker { Title = "Select customer", ItemsSource = _customers };
            _search.TextChanged += (_, args) =>
            {
                var match = _customers.Where(name => string.IsNullOrWhiteSpace(args.NewTextValue)
                    || name.Contains(args.NewTextValue.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                _customerPicker.ItemsSource = match;
                _customerPicker.SelectedItem = null;
                _selectedCustomer = null;
                UpdateCustomerSelectionSummary();
                _readingList?.Children.Clear();
            };
            _customerPicker.SelectedIndexChanged += async (_, _) =>
            {
                _selectedCustomer = _customerPicker.SelectedItem?.ToString();
                UpdateCustomerSelectionSummary();
                if (!string.IsNullOrWhiteSpace(_selectedCustomer))
                    await LoadReadingsAsync(_selectedCustomer);
            };
            _date = new DatePicker { Date = DateTime.Today, MaximumDate = DateTime.Today };
            var customerField = new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(2),
                Children = { AddFieldLabel("Customer"), _search, _customerPicker }
            };
            var dateField = new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(2),
                Children = { AddFieldLabel("Reading date"), _date }
            };
            _customerSelectionSummary = new Label
            {
                Text = "Choose a customer to view saved readings.",
                VerticalOptions = LayoutOptions.End,
                FontSize = TailwindScale.Text("sm"),
                TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray)
            };
            var selectionGrid = new EEE.Components.UI.TailwindGrid
            {
                Gap = TailwindScale.Space(4),
                RowGap = TailwindScale.Space(4)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(selectionGrid, "grid-cols-1 md:grid-cols-3 gap-4");
            selectionGrid.Children.Add(customerField);
            selectionGrid.Children.Add(dateField);
            selectionGrid.Children.Add(_customerSelectionSummary);
            Workspace.Children.Add(selectionGrid);

            AddLabel("Measurements", 20, true);
            _systolic = NumberEntry("Systolic pressure (30–300 mmHg)");
            _diastolic = NumberEntry("Diastolic pressure (20–200 mmHg)");
            _pulse = NumberEntry("Pulse (20–250 bpm)");
            _bloodSugar = NumberEntry("Blood sugar (optional, mg/dL)");
            var measurements = new EEE.Components.UI.TailwindGrid
            {
                Gap = TailwindScale.Space(4),
                RowGap = TailwindScale.Space(4)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(measurements, "grid-cols-1 sm:grid-cols-2 xl:grid-cols-4 gap-4");
            measurements.Children.Add(_systolic);
            measurements.Children.Add(_diastolic);
            measurements.Children.Add(_pulse);
            measurements.Children.Add(_bloodSugar);
            Workspace.Children.Add(measurements);
            Workspace.Children.Add(CreateButton("Save reading", SaveReadingAsync));
            AddLabel("Reading history", 20, true);
            _readingList = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
            Workspace.Children.Add(_readingList);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            Workspace.Children.Remove(loadingShell);
            AddLabel($"Vitals service unavailable: {exception.Message}", error: true);
        }
    }

    private Label AddFieldLabel(string text) => new()
    {
        Text = text,
        FontAttributes = FontAttributes.Bold,
        TextColor = TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
    };

    private void UpdateCustomerSelectionSummary()
    {
        if (_customerSelectionSummary is not null)
            _customerSelectionSummary.Text = string.IsNullOrWhiteSpace(_selectedCustomer)
                ? "Choose a customer to view saved readings."
                : $"Showing readings for {_selectedCustomer}.";
    }

    private async Task LoadReadingsAsync(string customerName)
    {
        if (_readingList is null)
            return;
        _readingList.Children.Clear();
        try
        {
            var readings = await InventoryApi.GetAsync<List<VitalReading>>(
                PageLayout.ApiBaseUrl, $"api/vitals?customerName={Uri.EscapeDataString(customerName)}");
            if (readings.Count == 0)
            {
                _readingList.Children.Add(new Label { Text = "No saved readings for this customer." });
                return;
            }

            foreach (var reading in readings.OrderByDescending(item => item.RecordedAt))
            {
                var bloodSugar = reading.BloodSugar.HasValue ? $" · Blood sugar {reading.BloodSugar.Value:N1} mg/dL" : string.Empty;
                _readingList.Children.Add(new Border
                {
                    Padding = TailwindScale.Space(3),
                    Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                    BackgroundColor = TailwindScale.ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(2.5) },
                    Content = new VerticalStackLayout
                    {
                        Spacing = TailwindScale.Space(1.25),
                        Children =
                        {
                            new Label { Text = reading.RecordedAt.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture), FontAttributes = FontAttributes.Bold },
                            new Label { Text = $"Blood pressure {reading.Systolic}/{reading.Diastolic} mmHg · Pulse {reading.Pulse} bpm{bloodSugar}" }
                        }
                    }
                });
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            _readingList.Children.Add(new Label { Text = $"Unable to load readings: {exception.Message}", TextColor = TailwindScale.ThemeColor("ThemeDestructiveLight", "ThemeDestructiveDark", Colors.Red) });
        }
    }

    private async Task SaveReadingAsync()
    {
        if (string.IsNullOrWhiteSpace(_selectedCustomer) || _systolic is null || _diastolic is null || _pulse is null || _date is null)
        {
            await DisplayAlertAsync("Vitals", "Select a customer before saving.", "OK");
            return;
        }
        if (!int.TryParse(_systolic.Text, out var systolic)
            || !int.TryParse(_diastolic.Text, out var diastolic)
            || !int.TryParse(_pulse.Text, out var pulse)
            || systolic is < 30 or > 300
            || diastolic is < 20 or > 200
            || systolic <= diastolic
            || pulse is < 20 or > 250)
        {
            await DisplayAlertAsync("Vitals", "Enter valid blood pressure and pulse values within the displayed ranges.", "OK");
            return;
        }
        double? sugar = null;
        if (!string.IsNullOrWhiteSpace(_bloodSugar?.Text))
        {
            if (!double.TryParse(_bloodSugar.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
                || !double.IsFinite(parsed) || parsed is < 20 or > 1000)
            {
                await DisplayAlertAsync("Vitals", "Blood sugar must be between 20 and 1000 mg/dL.", "OK");
                return;
            }
            sugar = parsed;
        }

        try
        {
            await InventoryApi.SendAsync<VitalReading>(PageLayout.ApiBaseUrl, HttpMethod.Post, "api/vitals", new
            {
                customerName = _selectedCustomer,
                date = _date.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                systolic,
                diastolic,
                pulse,
                bloodSugar = sugar
            });
            _systolic.Text = string.Empty;
            _diastolic.Text = string.Empty;
            _pulse.Text = string.Empty;
            _bloodSugar!.Text = string.Empty;
            await LoadReadingsAsync(_selectedCustomer);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to save reading", exception.Message, "OK");
        }
    }

    private static Entry NumberEntry(string placeholder) =>
        new() { Placeholder = placeholder, Keyboard = Keyboard.Numeric };

    private void AddLabel(string text, double size = 14, bool bold = false, bool error = false) =>
        Workspace.Children.Add(new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            TextColor = error ? TailwindScale.ThemeColor("ThemeDestructiveLight", "ThemeDestructiveDark", Colors.Red) : TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
        });

    private static Button CreateButton(string text, Func<Task> onClick)
    {
        var button = new Button { Text = text, Style = Application.Current?.Resources["ThemeButtonPrimary"] as Style, FontSize = TailwindScale.Text("sm") };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }
}
