using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage : RoutedView, IQueryAttributable
{
    private readonly Dictionary<string, List<Microsoft.Maui.IView>> _stockModeViews = new(StringComparer.Ordinal);
    private bool _stockModeContentReady;
    private const double StockTableWidth = 1875;
    private const double StockHistoryTableWidth = 1280;
    private const double StockCountTableWidth = 1420;
    private const int StockCountPageSize = 75;
    private readonly List<StockLineEditor> _stockEditors = [];
    private readonly Dictionary<string, Entry> _countEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Entry> _countExpiryEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Label> _countDifferenceLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, InventoryStockPrice> _stockPricing = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _stockProductNames = [];
    private List<InventoryCompany> _stockCompanies = [];
    private Label? _stockTotalLabel;
    private Label? _stockBalanceLabel;
    private Entry? _amountPaidEntry;
    private Button? _stockAddRowButton;
    private EEE.Components.UI.AutocompleteEntry? _stockCompanyAutocomplete;
    private EEE.Components.UI.AutocompleteEntry? _individualStockCompanyAutocomplete;
    private EEE.Components.UI.TailwindGrid? _stockSupplierFields;
    private VerticalStackLayout? _stockCompanyField;
    private VerticalStackLayout? _stockRepresentativeField;
    private string _path = string.Empty;
    private string? _editId;
    private DateTime _selectedDate = DateTime.Today;
    private DateTime? _rangeTo;
    private List<InventoryCountProduct> _countProducts = [];
    private List<InventoryShelf> _countShelves = [];
    private VerticalStackLayout? _countRows;
    private Entry? _countSearch;
    private Picker? _countShelfFilter;
    private Picker? _countSaveShelf;
    private Picker? _countSort;
    private Label? _countPageStatus;
    private int _countPage = 1;
    private int _renderVersion;

    public StockPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += (_, _) =>
        {
            UtilityApi.RouteDataChanged -= OnStockRouteDataChanged;
            UtilityApi.RouteDataChanged += OnStockRouteDataChanged;
        };
        Unloaded += (_, _) => UtilityApi.RouteDataChanged -= OnStockRouteDataChanged;
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _path = GetQueryValue(query, "path") ?? string.Empty;
        _editId = GetQueryValue(query, "edit");
        if (DateTime.TryParse(GetQueryValue(query, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            _selectedDate = date.Date;
        RefreshInitialLoadForRouteChange(RenderAsync);
    }

    private async Task RenderAsync()
    {
        _stockModeViews.Clear();
        _stockModeContentReady = false;
        var version = ++_renderVersion;
        Workspace.Children.Clear();
        Workspace.IsVisible = true;
        AccessLoading.IsVisible = !string.IsNullOrWhiteSpace(_path) || _editId is not null;
        AddHeading(GetPageTitle(), $"Connected to the {AppEnvironment.Name} inventory service.");
        AddNavigation();
        SetStockNavigationEnabled(false);
        if (string.IsNullOrWhiteSpace(_path))
            AddStockFormLoadingShell();
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (version != _renderVersion) return;
            Workspace.Children.Clear();
            Workspace.IsVisible = true;
            if (user is null)
            {
                var returnTo = CreateRouteWithQuery("/stock",
                    ("path", _path),
                    ("edit", _editId),
                    ("date", _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(returnTo));
                return;
            }
            if (!string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(user.Role, "staff", StringComparison.OrdinalIgnoreCase))
            {
                AccessLoading.IsVisible = false;
                AddHeading("Stock", "Stock management is available to signed-in staff and administrators.");
                WorkspaceNavigation.IsVisible = false;
                Workspace.Children.Add(CreateButton("Open my account", async () => await PageLayout.NavigateToAsync("/account")));
                return;
            }
            if (!string.IsNullOrWhiteSpace(_editId) && !string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(_path) && _editId is null)
                    AccessLoading.IsVisible = false;
                AddHeading("Stock", "Only administrators can edit saved stock purchases.");
                WorkspaceNavigation.IsVisible = true;
                AddNavigation();
                SetStockNavigationEnabled(true);
                return;
            }

            AccessLoading.IsVisible = false;
            WorkspaceNavigation.IsVisible = true;
            SetStockNavigationEnabled(true);
            AddHeading(GetPageTitle(), $"Connected to the {AppEnvironment.Name} inventory service.");
            AddNavigation();
            if (_path.Equals("products", StringComparison.OrdinalIgnoreCase))
                await RenderProductsAsync();
            else if (_path.Equals("count", StringComparison.OrdinalIgnoreCase))
                await RenderCountAsync();
            else if (_path.StartsWith("count/", StringComparison.OrdinalIgnoreCase))
                await RenderCountHistoryAsync(_path["count/".Length..]);
            else if (_path.StartsWith("purchase/", StringComparison.OrdinalIgnoreCase))
                await RenderPurchaseAsync(_path["purchase/".Length..]);
            else if (IsRangePath(_path))
                await RenderHistoryAsync();
            else
            {
                await RenderStockFormAsync(_editId, version);
                if (version == _renderVersion && string.IsNullOrWhiteSpace(_path) && _editId is null)
                {
                    _stockModeViews[_activeStockMode] = Workspace.Children.ToList();
                    _stockModeContentReady = true;
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (version != _renderVersion) return;
            Workspace.Children.Clear();
            Workspace.IsVisible = true;
            if (exception is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized })
            {
                var returnTo = CreateRouteWithQuery("/stock",
                    ("path", _path),
                    ("edit", _editId),
                    ("date", _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(returnTo));
                return;
            }
            WorkspaceNavigation.IsVisible = true;
            SetStockNavigationEnabled(true);
            AddHeading(GetPageTitle(), "The inventory service could not complete this request.");
            AddMessage(exception.Message, true);
            AddNavigation();
        }
        finally
        {
            if (version == _renderVersion) AccessLoading.IsVisible = false;
        }
    }

    private string GetPageTitle() =>
        _path.Equals("products", StringComparison.OrdinalIgnoreCase) ? "Stock products"
        : _path.Equals("count", StringComparison.OrdinalIgnoreCase) ? "Stock count"
        : _path.StartsWith("count/", StringComparison.OrdinalIgnoreCase) ? "Stock count history"
        : _path.StartsWith("purchase/", StringComparison.OrdinalIgnoreCase) ? "Stock purchase"
        : IsRangePath(_path) ? "Stock history"
        : string.IsNullOrWhiteSpace(_editId) ? "Record stock purchase" : "Edit stock purchase";

    private void AddStockFormLoadingShell()
    {
        var productRows = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        for (var index = 0; index < 4; index++)
        {
            var row = new Grid
            {
                ColumnDefinitions =
                [
                    new ColumnDefinition(new GridLength(2, GridUnitType.Star)),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star)
                ],
                ColumnSpacing = TailwindScale.Space(2)
            };
            for (var column = 0; column < 4; column++)
            {
                var placeholder = new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 34 };
                Grid.SetColumn(placeholder, column);
                row.Children.Add(placeholder);
            }
            productRows.Children.Add(row);
        }

        var supplierFields = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = TailwindScale.Space(3)
        };
        for (var column = 0; column < 2; column++)
        {
            var placeholder = new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 42 };
            Grid.SetColumn(placeholder, column);
            supplierFields.Children.Add(placeholder);
        }

        var shell = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            Children =
            {
                new HorizontalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        new EEE.Components.UI.SkeletonPlaceholder { WidthRequest = 22, HeightRequest = 22 },
                        CreateLabel("Preparing stock purchase form…", 14)
                    }
                },
                supplierFields,
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 38, WidthRequest = 170 },
                CreateLabel("Products", 19, true),
                productRows,
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 44, WidthRequest = 150 }
            }
        };
        Workspace.Children.Add(CreateCard(shell));
    }

    private void SetStockNavigationEnabled(bool enabled)
    {
        if (WorkspaceNavigation.Content is not ScrollView { Content: HorizontalStackLayout links })
            return;

        foreach (var button in links.Children.OfType<Microsoft.Maui.Controls.Button>())
            button.IsEnabled = enabled;
    }

    private void OnStockRouteDataChanged()
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _stockModeViews.Clear();
            _stockModeContentReady = false;
        });
    }

    private void AddNavigation()
    {
        if (WorkspaceNavigation.Content is not null) return;
        var links = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        links.Children.Add(CreateStockModeButton("Individual stock", "individual"));
        links.Children.Add(CreateStockModeButton("Multi stock", "multi"));
        links.Children.Add(CreateButton("History", async () => await PageLayout.NavigateToAsync("/stock/all")));
        links.Children.Add(CreateButton("Products", async () => await PageLayout.NavigateToAsync("/stock/products")));
        WorkspaceNavigation.Content = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = links,
            HeightRequest = TailwindScale.Space(12),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        };
    }

    private async Task RenderSelectedStockModeAsync(int renderVersion)
    {
        _stockModeContentReady = false;
        try
        {
            await RenderStockFormAsync(null, renderVersion);
            if (renderVersion == _renderVersion)
            {
                _stockModeViews[_activeStockMode] = Workspace.Children.ToList();
                _stockModeContentReady = true;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion != _renderVersion)
                return;
            _stockModeContentReady = false;
            Workspace.Children.Clear();
            AddHeading(GetPageTitle(), "The inventory service could not complete this request.");
            AddMessage(exception.Message, true);
            AddNavigation();
        }
    }

    private async Task RenderStockFormAsync(string? editId, int renderVersion)
    {
        if (editId is null)
        {
            if (_activeStockMode == "individual")
            {
                await RenderIndividualStockFormAsync(renderVersion);
                return;
            }
        }

        _stockEditors.Clear();
        var datePicker = new DatePicker
        {
            Date = _selectedDate,
            MaximumDate = DateTime.Today.AddYears(2),
            BackgroundColor = Colors.Transparent
        };
        SetThemeColor(datePicker, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        datePicker.DateSelected += (_, args) =>
        {
            _selectedDate = args.NewDate.GetValueOrDefault().Date;
            _rangeTo = null;
        };

        var companyAutocomplete = new EEE.Components.UI.AutocompleteEntry("Supplier company");
        _stockCompanyAutocomplete = companyAutocomplete;
        var company = companyAutocomplete.Input;
        var representative = new Entry { Placeholder = "Supplier representative" };
        var amountPaid = NumberEntry("Amount paid");
        _amountPaidEntry = amountPaid;
        foreach (var entry in new[] { representative, amountPaid })
        {
            entry.BackgroundColor = Colors.Transparent;
            SetThemeColor(entry, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        }
        companyAutocomplete.SuggestionSelected += (_, selectedCompany) =>
        {
            var match = _stockCompanies.FirstOrDefault(item =>
                string.Equals(item.CompanyName, selectedCompany, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(match?.RepName))
                representative.Text = match.RepName;
        };
        company.TextChanged += (_, _) =>
        {
            var match = _stockCompanies.FirstOrDefault(item =>
                string.Equals(item.CompanyName, company.Text?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrWhiteSpace(representative.Text) && !string.IsNullOrWhiteSpace(match?.RepName))
                representative.Text = match.RepName;
        };
        amountPaid.WidthRequest = TailwindScale.Space(36);
        amountPaid.TextChanged += (_, _) => UpdateStockTotals();

        _stockCompanyField = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children = { CreateLabel("Company name", 13, true), companyAutocomplete }
        };
        _stockRepresentativeField = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children = { CreateLabel("Rep name", 13, true), representative }
        };
        _stockSupplierFields = new EEE.Components.UI.TailwindGrid
        {
            Gap = TailwindScale.Space(3),
            RowGap = TailwindScale.Space(3),
            HorizontalOptions = LayoutOptions.Center
        };
        EEE.Components.UI.TailwindStyle.SetClasses(_stockSupplierFields, "w-full max-w-lg mx-auto grid-cols-1 md:grid-cols-2 gap-3");
        _stockSupplierFields.Children.Add(_stockCompanyField);
        _stockSupplierFields.Children.Add(_stockRepresentativeField);

        var stockDate = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Center,
            Children = { CreateLabel("Stock date", 13, true), datePicker }
        };

        var form = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            HorizontalOptions = LayoutOptions.Fill
        };
        form.Children.Add(_stockSupplierFields);
        form.Children.Add(stockDate);

        var lineContainer = new VerticalStackLayout
        {
            Spacing = 0,
            Padding = new Thickness(0, TailwindScale.Space(2)),
            WidthRequest = StockTableWidth
        };
        var stockRows = new ScrollView
        {
            Orientation = ScrollOrientation.Vertical,
            Content = lineContainer,
            MaximumHeightRequest = GetTableBodyMaxHeight(),
            VerticalScrollBarVisibility = ScrollBarVisibility.Always
        };
        var stickyTable = new Grid
        {
            WidthRequest = StockTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            Children = { CreateStockTableHeader(), stockRows }
        };
        Grid.SetRow(stockRows, 1);
        var table = new EEE.Components.UI.Table
        {
            BodyContent = stickyTable,
            WidthRequest = StockTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        form.Children.Add(CreateLabel("Products", 19, true));
        form.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        });
        _stockAddRowButton = CreateActionButton("Add product", () => AddStockLine(lineContainer));
        var buttons = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(3),
            HorizontalOptions = LayoutOptions.Fill
        };
        buttons.Children.Add(CreateButton(editId is null ? "Save purchase" : "Save changes", async () =>
            await SaveStockAsync(company.Text, representative.Text, amountPaid.Text)));
        form.Children.Add(buttons);
        _stockTotalLabel = CreateLabel("Total: ₦0", 16, true);
        _stockBalanceLabel = CreateLabel("Balance: ₦0", 14, true);
        var paymentSummary = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(3),
            Items = EEE.Components.UI.TailwindItems.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children =
            {
                _stockTotalLabel,
                CreateLabel("Amount paid", 13, true),
                amountPaid,
                _stockBalanceLabel
            }
        };
        form.Children.Add(paymentSummary);
#if WINDOWS
        var syncButton = CreateButton("Open database sync", async () => await PageLayout.NavigateToAsync("/sync"));
        syncButton.Style = (Style)Application.Current!.Resources["ThemeButtonOutline"];
        syncButton.CornerRadius = 4;
        form.Children.Add(syncButton);
#endif
        Workspace.Children.Add(CreateCard(form));
        for (var index = 0; index < 4; index++)
            AddStockLine(lineContainer);
        lineContainer.Children.Add(_stockAddRowButton);
        await LoadStockReferenceDataAsync(renderVersion);
        if (renderVersion != _renderVersion)
            return;

        if (editId is null)
            return;

        var purchase = await InventoryApi.GetAsync<InventoryStockRecord>(PageLayout.ApiBaseUrl, $"api/inventory/stock/{Uri.EscapeDataString(editId)}");
        if (renderVersion != _renderVersion)
            return;
        _selectedDate = purchase.Date?.ToLocalTime().Date ?? _selectedDate;
        _rangeTo = purchase.Date is null ? purchase.RangeTo?.ToLocalTime().Date : null;
        datePicker.Date = _selectedDate;
        datePicker.IsEnabled = !_rangeTo.HasValue;
        company.Text = string.IsNullOrWhiteSpace(purchase.CompanyName) ? purchase.Stocks.FirstOrDefault()?.CompanyName : purchase.CompanyName;
        representative.Text = string.IsNullOrWhiteSpace(purchase.RepName) ? purchase.Stocks.FirstOrDefault()?.RepName : purchase.RepName;
        _amountPaidEntry.Text = purchase.AmountPaid?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        if (purchase.Stocks.Count > 0)
        {
            lineContainer.Children.Clear();
            _stockEditors.Clear();
            foreach (var row in purchase.Stocks)
            {
                var editor = AddStockLine(lineContainer);
                editor.Product.Text = row.ProductName;
                editor.CartonQty.Text = row.CartonQty?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.PacksPerCarton.Text = row.PacksPerCarton?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.PackQty.Text = row.PackQty?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.PiecesPerPack.Text = row.PcsCount?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.Pieces.Text = row.PcsQty?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.SuppressPackagingDialog = true;
                editor.Carton.IsChecked = row.Carton;
                editor.Pack.IsChecked = row.Pack;
                editor.SuppressPackagingDialog = false;
                editor.Wholesale.IsChecked = row.Wholesale;
                editor.Cost.Text = row.CostPrice?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.PiecesRate.Text = row.PcsCostPrice?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.PiecesPrice.Text = (row.Wholesale ? row.WholesalePcsSalesPrice ?? row.PcsSalesPrice : row.PcsSalesPrice)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.PackPrice.Text = (row.Wholesale ? row.WholesalePackSalesPrice ?? row.PackSalesPrice : row.PackSalesPrice)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.CartonPrice.Text = (row.Wholesale ? row.WholesaleCartonSalesPrice ?? row.CartonSalesPrice : row.CartonSalesPrice)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.Expiry.Text = row.Expiry?.ToLocalTime().ToString("yyyy-MM-dd") ?? string.Empty;
            }
            lineContainer.Children.Add(_stockAddRowButton);
        }
        UpdateStockTotals();
    }

    private StockLineEditor AddStockLine(VerticalStackLayout container)
    {
        var productAutocomplete = new EEE.Components.UI.AutocompleteEntry("Product name");
        productAutocomplete.MinimumQueryLength = 1;
        productAutocomplete.SetSuggestions(_stockProductNames);
        var editor = new StockLineEditor
        {
            Product = productAutocomplete.Input,
            ProductAutocomplete = productAutocomplete,
            SerialNumber = CreateLabel((_stockEditors.Count + 1).ToString(CultureInfo.InvariantCulture), 13),
            Carton = new CheckBox { VerticalOptions = LayoutOptions.Center },
            Pack = new CheckBox { VerticalOptions = LayoutOptions.Center },
            CartonQty = NumberEntry("Cartons"),
            PacksPerCarton = NumberEntry("Packs / carton"),
            PackQty = NumberEntry("Packs"),
            PiecesPerPack = NumberEntry("Pieces / pack"),
            Pieces = NumberEntry("Loose pieces"),
            TotalPieces = CreateLabel("0", 13),
            Cost = NumberEntry("Purchase cost"),
            PiecesRate = NumberEntry("Unit cost"),
            PreviousRate = CreateLabel("Prev: —", 11),
            UsePreviousRate = new CheckBox { VerticalOptions = LayoutOptions.Center, IsEnabled = false },
            PreviousPiecesPrice = CreateLabel("Prev: —", 11),
            UsePreviousPiecesPrice = new CheckBox { VerticalOptions = LayoutOptions.Center, IsVisible = false },
            PreviousPackPrice = CreateLabel("Prev: —", 11),
            UsePreviousPackPrice = new CheckBox { VerticalOptions = LayoutOptions.Center, IsVisible = false },
            PreviousCartonPrice = CreateLabel("Prev: —", 11),
            UsePreviousCartonPrice = new CheckBox { VerticalOptions = LayoutOptions.Center, IsVisible = false },
            Wholesale = new CheckBox { VerticalOptions = LayoutOptions.Center },
            PiecesPrice = NumberEntry("Sales price / pc"),
            PackPrice = NumberEntry("Sales price / pack"),
            CartonPrice = NumberEntry("Sales price / carton"),
            Expiry = new Entry { Placeholder = "Expiry date (YYYY-MM-DD)" }
        };
        editor.Row = CreateStockTableRow();
        AddStockTableCell(editor.Row, editor.SerialNumber, 0);
        AddStockTableCell(editor.Row, editor.ProductAutocomplete, 1);
        AddStockTableCell(editor.Row, CreatePackagingToggleCell(editor, isCarton: true), 2);
        AddStockTableCell(editor.Row, CreatePackagingToggleCell(editor, isCarton: false), 3);
        AddStockTableCell(editor.Row, editor.Pieces, 4);
        AddStockTableCell(editor.Row, editor.TotalPieces, 5);
        AddStockTableCell(editor.Row, editor.Cost, 6);
        AddStockTableCell(editor.Row, editor.PiecesRate, 7);
        AddStockTableCell(editor.Row, new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(0.5),
            Children = { editor.UsePreviousRate, editor.PreviousRate }
        }, 8);
        AddStockTableCell(editor.Row, editor.Wholesale, 9);
        AddStockTableCell(editor.Row, CreatePreviousPriceCell(editor.UsePreviousPiecesPrice, editor.PreviousPiecesPrice, editor.PiecesPrice), 10);
        AddStockTableCell(editor.Row, CreatePreviousPriceCell(editor.UsePreviousPackPrice, editor.PreviousPackPrice, editor.PackPrice), 11);
        AddStockTableCell(editor.Row, CreatePreviousPriceCell(editor.UsePreviousCartonPrice, editor.PreviousCartonPrice, editor.CartonPrice), 12);
        AddStockTableCell(editor.Row, editor.Expiry, 13);
        AddStockTableCell(editor.Row, CreateActionButton("Remove", () =>
        {
            container.Children.Remove(editor.Row);
            _stockEditors.Remove(editor);
            UpdateStockRowNumbers();
        }), 14);
        editor.Product.TextChanged += (_, _) =>
        {
            var productName = editor.Product.Text?.Trim() ?? string.Empty;
            if (!string.Equals(productName, editor.LastProductName, StringComparison.OrdinalIgnoreCase))
            {
                editor.LastProductName = productName;
                editor.ManualPiecesPrice = false;
                editor.ManualPackPrice = false;
                editor.ManualCartonPrice = false;
                editor.IsUpdatingSuggestions = true;
                editor.PiecesPrice.Text = string.Empty;
                editor.PackPrice.Text = string.Empty;
                editor.CartonPrice.Text = string.Empty;
                editor.IsUpdatingSuggestions = false;
                editor.UsePreviousPiecesPrice.IsChecked = false;
                editor.UsePreviousPackPrice.IsChecked = false;
                editor.UsePreviousCartonPrice.IsChecked = false;
                editor.UsePreviousRate.IsChecked = false;
                editor.SuppressPackagingDialog = true;
                editor.Carton.IsChecked = false;
                editor.Pack.IsChecked = false;
                editor.SuppressPackagingDialog = false;
                editor.CartonQty.Text = string.Empty;
                editor.PacksPerCarton.Text = string.Empty;
                editor.PackQty.Text = string.Empty;
                editor.PiecesPerPack.Text = string.Empty;
                editor.Cost.Text = string.Empty;
            }
            RefreshStockLine(editor);
        };
        editor.Cost.TextChanged += (_, _) =>
        {
            if (!editor.IsUpdatingCost)
            {
                editor.ManualPiecesPrice = false;
                editor.ManualPackPrice = false;
                editor.ManualCartonPrice = false;
                if (editor.UsePreviousRate.IsChecked)
                {
                    editor.CostBeforePreviousRate = null;
                    editor.UsePreviousRate.IsChecked = false;
                }
            }
            RefreshStockLine(editor);
        };
        editor.PiecesRate.Focused += (_, _) => editor.IsEditingRate = true;
        void ApplyEditedUnitCost()
        {
            if (!editor.IsEditingRate)
                return;
            editor.IsEditingRate = false;
            if (!editor.IsUpdatingRate
                && double.TryParse(editor.PiecesRate.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var unitCost)
                && unitCost >= 0)
            {
                var totalPieces = ParseNumber(editor.TotalPieces.Text);
                if (totalPieces > 0)
                {
                    editor.CostBeforePreviousRate = null;
                    editor.UsePreviousRate.IsChecked = false;
                    editor.IsUpdatingCost = true;
                    editor.Cost.Text = (unitCost * totalPieces).ToString("0.##", CultureInfo.InvariantCulture);
                    editor.IsUpdatingCost = false;
                }
                editor.ManualPiecesPrice = false;
                editor.ManualPackPrice = false;
                editor.ManualCartonPrice = false;
            }
            RefreshStockLine(editor);
        }
        editor.PiecesRate.Completed += (_, _) => ApplyEditedUnitCost();
        editor.PiecesRate.Unfocused += (_, _) => ApplyEditedUnitCost();
        foreach (var entry in new[]
        {
            editor.CartonQty,
            editor.PacksPerCarton,
            editor.PackQty,
            editor.PiecesPerPack,
            editor.Pieces
        })
            entry.TextChanged += (_, _) =>
            {
                editor.ManualPiecesPrice = false;
                editor.ManualPackPrice = false;
                editor.ManualCartonPrice = false;
                RefreshStockLine(editor);
            };
        editor.PiecesPrice.TextChanged += (_, _) =>
        {
            if (!editor.IsUpdatingSuggestions)
            {
                editor.ManualPiecesPrice = true;
                if (editor.UsePreviousPiecesPrice.IsChecked)
                {
                    editor.IsManualPriceEdit = true;
                    editor.UsePreviousPiecesPrice.IsChecked = false;
                    editor.IsManualPriceEdit = false;
                }
            }
        };
        editor.PackPrice.TextChanged += (_, _) =>
        {
            if (!editor.IsUpdatingSuggestions)
            {
                editor.ManualPackPrice = true;
                if (editor.UsePreviousPackPrice.IsChecked)
                {
                    editor.IsManualPriceEdit = true;
                    editor.UsePreviousPackPrice.IsChecked = false;
                    editor.IsManualPriceEdit = false;
                }
            }
        };
        editor.CartonPrice.TextChanged += (_, _) =>
        {
            if (!editor.IsUpdatingSuggestions)
            {
                editor.ManualCartonPrice = true;
                if (editor.UsePreviousCartonPrice.IsChecked)
                {
                    editor.IsManualPriceEdit = true;
                    editor.UsePreviousCartonPrice.IsChecked = false;
                    editor.IsManualPriceEdit = false;
                }
            }
        };
        editor.UsePreviousPiecesPrice.CheckedChanged += (_, _) =>
        {
            if (!editor.IsManualPriceEdit)
                editor.ManualPiecesPrice = false;
            RefreshStockLine(editor);
        };
        editor.UsePreviousPackPrice.CheckedChanged += (_, _) =>
        {
            if (!editor.IsManualPriceEdit)
                editor.ManualPackPrice = false;
            RefreshStockLine(editor);
        };
        editor.UsePreviousCartonPrice.CheckedChanged += (_, _) =>
        {
            if (!editor.IsManualPriceEdit)
                editor.ManualCartonPrice = false;
            RefreshStockLine(editor);
        };
        editor.Wholesale.CheckedChanged += (_, _) =>
        {
            editor.ManualPiecesPrice = false;
            editor.ManualPackPrice = false;
            editor.ManualCartonPrice = false;
            RefreshStockLine(editor);
        };
        editor.UsePreviousRate.CheckedChanged += (_, args) =>
        {
            if (args.Value)
                editor.CostBeforePreviousRate = editor.Cost.Text;
            else if (editor.CostBeforePreviousRate is not null)
            {
                editor.IsUpdatingCost = true;
                editor.Cost.Text = editor.CostBeforePreviousRate;
                editor.IsUpdatingCost = false;
                editor.CostBeforePreviousRate = null;
            }
            editor.ManualPiecesPrice = false;
            editor.ManualPackPrice = false;
            editor.ManualCartonPrice = false;
            RefreshStockLine(editor);
        };
        var addButtonIndex = container.Children.IndexOf(_stockAddRowButton);
        if (addButtonIndex >= 0)
            container.Children.Insert(addButtonIndex, editor.Row);
        else
            container.Children.Add(editor.Row);
        _stockEditors.Add(editor);
        RefreshStockLine(editor);
        return editor;
    }

    private static Grid CreateStockTableHeader()
    {
        var header = CreateStockTableRow();
        var labels = new[]
        {
            "S/N", "Product name", "Carton", "Pack", "Loose pieces", "Total pieces",
            "Purchase cost", "Unit cost", "Previous rate", "Wholesale",
            "Sales / pc", "Sales / pack", "Sales / carton", "Expiry", "Action"
        };
        for (var index = 0; index < labels.Length; index++)
        {
            var label = CreateLabel(labels[index], 12, true);
            label.HorizontalTextAlignment = TextAlignment.Center;
            AddStockTableCell(header, label, index, true);
        }
        return header;
    }

    private static Grid CreateStockTableRow()
    {
        var widths = new double[] { 55, 240, 82, 82, 105, 100, 110, 95, 130, 70, 115, 115, 115, 150, 80 };
        var row = new Grid
        {
            WidthRequest = StockTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto)],
            ColumnSpacing = 0
        };
        foreach (var width in widths)
            row.ColumnDefinitions.Add(new ColumnDefinition(width));
        return row;
    }

    private static double GetTableBodyMaxHeight()
    {
        var windowHeight = Application.Current?.Windows.FirstOrDefault()?.Height ?? 0;
        return Math.Max(240, (windowHeight > 0 ? windowHeight : 800) * 0.65);
    }

    private static void AddStockTableCell(Grid row, View content, int column, bool isHeader = false)
    {
        var border = new Border
        {
            StrokeThickness = 0.5,
            Padding = isHeader ? new Thickness(6, 8) : new Thickness(6, 5),
            Content = content,
            VerticalOptions = LayoutOptions.Fill
        };
        SetThemeColor(border, Border.BackgroundColorProperty,
            isHeader ? "ThemeSecondaryLight" : "ThemeMutedLight",
            isHeader ? "ThemeSecondaryDark" : "ThemeMutedDark");
        var stroke = new SolidColorBrush();
        stroke.SetAppThemeColor(SolidColorBrush.ColorProperty,
            (Color)Application.Current!.Resources["ThemeBorderLight"],
            (Color)Application.Current.Resources["ThemeBorderDark"]);
        border.Stroke = stroke;
        row.Add(border, column);
    }

    private View CreatePackagingToggleCell(StockLineEditor editor, bool isCarton)
    {
        var toggle = isCarton ? editor.Carton : editor.Pack;
        var edit = new Button
        {
            Text = "✎",
            Padding = new Thickness(4, 0),
            MinimumWidthRequest = 28,
            HeightRequest = 30,
            IsVisible = toggle.IsChecked
        };
        SemanticProperties.SetDescription(edit, isCarton ? "Edit carton quantities" : "Edit pack quantities");
        edit.Clicked += (_, _) => OpenStockPackagingDialog(editor, isCarton);
        toggle.CheckedChanged += (_, args) =>
        {
            edit.IsVisible = args.Value;
            RefreshStockLine(editor);
            if (args.Value && !editor.SuppressPackagingDialog)
                OpenStockPackagingDialog(editor, isCarton);
        };
        return new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(0.5),
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Children = { toggle, edit }
        };
    }

    private void OpenStockPackagingDialog(StockLineEditor editor, bool isCarton)
    {
        ShowStockPackagingDialog(
            isCarton ? "Set carton quantities" : "Set pack quantities",
            isCarton,
            isCarton ? editor.CartonQty.Text ?? string.Empty : editor.PackQty.Text ?? string.Empty,
            editor.PacksPerCarton.Text ?? string.Empty,
            editor.PiecesPerPack.Text ?? string.Empty,
            (quantity, packsPerCarton, piecesPerPack) =>
            {
                if (isCarton)
                {
                    editor.CartonQty.Text = quantity;
                    editor.PacksPerCarton.Text = packsPerCarton;
                }
                else
                    editor.PackQty.Text = quantity;
                editor.PiecesPerPack.Text = piecesPerPack;
                RefreshStockLine(editor);
            });
    }

    private void ShowStockPackagingDialog(
        string title,
        bool isCarton,
        string quantity,
        string packsPerCarton,
        string piecesPerPack,
        Action<string, string, string> save)
    {
        var quantityEntry = NumberEntry(isCarton ? "Carton quantity" : "Pack quantity");
        quantityEntry.Text = quantity;
        var piecesPerPackEntry = NumberEntry("Pieces per pack");
        piecesPerPackEntry.Text = piecesPerPack;
        SetThemeColor(quantityEntry, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        SetThemeColor(piecesPerPackEntry, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");

        var fields = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        fields.Children.Add(CreateLabel(isCarton ? "Carton quantity" : "Pack quantity", 13, true));
        fields.Children.Add(quantityEntry);
        Entry? packsPerCartonEntry = null;
        if (isCarton)
        {
            packsPerCartonEntry = NumberEntry("Packs per carton");
            packsPerCartonEntry.Text = packsPerCarton;
            SetThemeColor(packsPerCartonEntry, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
            fields.Children.Add(CreateLabel("Packs per carton", 13, true));
            fields.Children.Add(packsPerCartonEntry);
        }
        fields.Children.Add(CreateLabel("Pieces per pack", 13, true));
        fields.Children.Add(piecesPerPackEntry);

        StockPackagingDialog.Title = title;
        StockPackagingDialog.BodyContent = fields;
        StockPackagingDialog.FooterContent = CreatePackagingDialogFooter(() =>
            save(
                quantityEntry.Text ?? string.Empty,
                packsPerCartonEntry?.Text ?? packsPerCarton,
                piecesPerPackEntry.Text ?? string.Empty));
        StockPackagingDialog.IsOpen = true;
    }

    private View CreatePackagingDialogFooter(Action save)
    {
        var actions = new HorizontalStackLayout
        {
            HorizontalOptions = LayoutOptions.End,
            Spacing = TailwindScale.Space(2)
        };
        var cancel = new Button
        {
            Text = "Cancel",
            Style = (Style)Application.Current!.Resources["ThemeButtonOutline"]
        };
        cancel.Clicked += (_, _) => StockPackagingDialog.IsOpen = false;
        var apply = new Button
        {
            Text = "Apply",
            Style = (Style)Application.Current!.Resources["ThemeButtonPrimary"]
        };
        apply.Clicked += (_, _) =>
        {
            save();
            StockPackagingDialog.IsOpen = false;
        };
        actions.Children.Add(cancel);
        actions.Children.Add(apply);
        return actions;
    }

    private static View CreatePreviousPriceCell(CheckBox usePrevious, Label previousPrice, Entry price)
    {
        var previousRow = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(0.5),
            Children = { usePrevious, previousPrice }
        };
        return new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(0.5),
            Children = { previousRow, price }
        };
    }

    private void RefreshStockLine(StockLineEditor editor)
    {
        var cartonQty = editor.Carton.IsChecked ? ParseNumber(editor.CartonQty.Text) : 0;
        var packsPerCarton = Math.Max(1, ParseNumber(editor.PacksPerCarton.Text));
        var packQty = editor.Pack.IsChecked ? ParseNumber(editor.PackQty.Text) : 0;
        var piecesPerPack = Math.Max(1, ParseNumber(editor.PiecesPerPack.Text));
        var loosePieces = ParseNumber(editor.Pieces.Text);
        var total = cartonQty * packsPerCarton * piecesPerPack + packQty * piecesPerPack + loosePieces;
        editor.TotalPieces.Text = total.ToString("N0", CultureInfo.InvariantCulture);

        _stockPricing.TryGetValue(editor.Product.Text?.Trim() ?? string.Empty, out var savedPricing);
        var previousRate = savedPricing?.CheapestRecentPcsCostPrice ?? savedPricing?.PcsCostPrice;
        editor.PreviousRate.Text = previousRate.HasValue
            ? $"Prev: ₦{previousRate.Value:N2}"
            : "Prev: —";
        editor.UsePreviousRate.IsEnabled = previousRate is > 0;
        editor.UsePreviousRate.IsVisible = previousRate is > 0;
        editor.PreviousRate.IsVisible = previousRate is > 0;
        var previousPiecesPrice = editor.Wholesale.IsChecked
            ? savedPricing?.WholesalePcsSalesPrice ?? savedPricing?.PcsSalesPrice
            : savedPricing?.PcsSalesPrice ?? savedPricing?.WholesalePcsSalesPrice;
        var previousPackPrice = editor.Wholesale.IsChecked
            ? savedPricing?.WholesalePackSalesPrice ?? savedPricing?.PackSalesPrice
            : savedPricing?.PackSalesPrice ?? savedPricing?.WholesalePackSalesPrice;
        var previousCartonPrice = editor.Wholesale.IsChecked
            ? savedPricing?.WholesaleCartonSalesPrice ?? savedPricing?.CartonSalesPrice
            : savedPricing?.CartonSalesPrice ?? savedPricing?.WholesaleCartonSalesPrice;
        if (editor.UsePreviousRate.IsChecked && previousRate is > 0 && total > 0)
        {
            var previousCost = previousRate.Value * total;
            if (!double.TryParse(editor.Cost.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var currentCost)
                || Math.Abs(currentCost - previousCost) > 0.005)
            {
                editor.IsUpdatingCost = true;
                editor.Cost.Text = previousCost.ToString("0.##", CultureInfo.InvariantCulture);
                editor.IsUpdatingCost = false;
            }
        }

        var cost = ParseNumber(editor.Cost.Text);
        var perPieceCost = total > 0 && cost > 0 ? cost / total : 0;
        var rateText = perPieceCost > 0 ? perPieceCost.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;
        if (!editor.IsEditingRate && !string.Equals(editor.PiecesRate.Text, rateText, StringComparison.Ordinal))
        {
            editor.IsUpdatingRate = true;
            editor.PiecesRate.Text = rateText;
            editor.IsUpdatingRate = false;
        }
        const double markup = 1.5;
        var piecesMarkup = perPieceCost > 0 ? perPieceCost * markup : 0;
        var packMarkup = perPieceCost > 0 ? perPieceCost * piecesPerPack * markup : 0;
        var cartonMarkup = perPieceCost > 0 ? perPieceCost * piecesPerPack * packsPerCarton * markup : 0;
        UpdatePreviousPrice(editor, editor.UsePreviousPiecesPrice, editor.PreviousPiecesPrice, previousPiecesPrice, piecesMarkup);
        UpdatePreviousPrice(editor, editor.UsePreviousPackPrice, editor.PreviousPackPrice, previousPackPrice, packMarkup);
        UpdatePreviousPrice(editor, editor.UsePreviousCartonPrice, editor.PreviousCartonPrice, previousCartonPrice, cartonMarkup);
        UpdateSuggestedPrice(editor, editor.PiecesPrice, editor.UsePreviousPiecesPrice, previousPiecesPrice, piecesMarkup, editor.ManualPiecesPrice);
        UpdateSuggestedPrice(editor, editor.PackPrice, editor.UsePreviousPackPrice, previousPackPrice, packMarkup, editor.ManualPackPrice);
        UpdateSuggestedPrice(editor, editor.CartonPrice, editor.UsePreviousCartonPrice, previousCartonPrice, cartonMarkup, editor.ManualCartonPrice);
        UpdateStockTotals();
    }

    private static void UpdatePreviousPrice(StockLineEditor editor, CheckBox usePrevious, Label label, double? previousPrice, double markupPrice)
    {
        label.Text = previousPrice.HasValue ? $"Prev: ₦{previousPrice.Value:N2}" : "Prev: —";
        usePrevious.IsVisible = previousPrice.HasValue
            && (markupPrice <= 0 || Math.Abs(previousPrice.Value - markupPrice) > 0.005);
        label.IsVisible = usePrevious.IsVisible;
        if (!usePrevious.IsVisible && usePrevious.IsChecked)
            usePrevious.IsChecked = false;
    }

    private static void UpdateSuggestedPrice(
        StockLineEditor editor,
        Entry entry,
        CheckBox usePrevious,
        double? previousPrice,
        double markupPrice,
        bool isManual)
    {
        if (usePrevious.IsChecked && previousPrice.HasValue)
            SetSuggestedPrice(editor, entry, previousPrice.Value);
        else if (!isManual && markupPrice > 0)
            SetSuggestedPrice(editor, entry, markupPrice);
    }

    private static void SetSuggestedPrice(StockLineEditor editor, Entry entry, double price)
    {
        var suggested = price.ToString("0.##", CultureInfo.InvariantCulture);
        if (entry.Text == suggested)
            return;
        editor.IsUpdatingSuggestions = true;
        entry.Text = suggested;
        editor.IsUpdatingSuggestions = false;
    }

    private async Task LoadStockReferenceDataAsync(int renderVersion)
    {
        try
        {
            var productsTask = InventoryApi.GetAsync<List<string>>(PageLayout.ApiBaseUrl, "api/inventory/products");
            var pricingTask = InventoryApi.GetAsync<List<InventoryStockPrice>>(PageLayout.ApiBaseUrl, "api/inventory/stock");
            await Task.WhenAll(productsTask, pricingTask);
            if (renderVersion != _renderVersion)
                return;
            _stockProductNames = (await productsTask)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _stockPricing.Clear();
            foreach (var pricing in await pricingTask)
                if (!string.IsNullOrWhiteSpace(pricing.ProductName))
                    _stockPricing[pricing.ProductName.Trim()] = pricing;
            foreach (var editor in _stockEditors)
            {
                editor.ProductAutocomplete.SetSuggestions(_stockProductNames);
                RefreshStockLine(editor);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion == _renderVersion)
                AddMessage($"Stock pricing or product suggestions could not be loaded: {exception.Message}", true);
        }

        if (renderVersion != _renderVersion)
            return;
        try
        {
            var companies = await InventoryApi.GetAsync<List<InventoryCompany>>(PageLayout.ApiBaseUrl, "api/inventory/companies");
            if (renderVersion != _renderVersion)
                return;
            _stockCompanies = companies;
            _stockCompanyAutocomplete?.SetSuggestions(_stockCompanies.Select(company => company.CompanyName));
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion == _renderVersion)
                AddMessage($"Supplier suggestions could not be loaded: {exception.Message}", true);
        }
    }

    private void UpdateStockTotals()
    {
        if (_stockTotalLabel is null || _stockBalanceLabel is null)
            return;
        var total = _stockEditors.Sum(editor => ParseNumber(editor.Cost.Text));
        var paid = ParseNumber(_amountPaidEntry?.Text);
        _stockTotalLabel.Text = $"Total: {InventoryApi.MoneyText(total)}";
        _stockBalanceLabel.Text = paid >= total
            ? "Balance: Paid in full"
            : $"Balance: {InventoryApi.MoneyText(total - paid)}";
    }

    private void UpdateStockRowNumbers()
    {
        for (var index = 0; index < _stockEditors.Count; index++)
            _stockEditors[index].SerialNumber.Text = (index + 1).ToString(CultureInfo.InvariantCulture);
        UpdateStockTotals();
    }

    private async Task SaveStockAsync(string? company, string? representative, string? amountPaid)
    {
        var rows = _stockEditors
            .Select((editor, index) =>
            {
                var cartons = editor.Carton.IsChecked ? ParseNumber(editor.CartonQty.Text) : 0;
                var packsPerCarton = ParseNumber(editor.PacksPerCarton.Text);
                var packs = editor.Pack.IsChecked ? ParseNumber(editor.PackQty.Text) : 0;
                var piecesPerPack = ParseNumber(editor.PiecesPerPack.Text);
                var pieces = ParseNumber(editor.Pieces.Text);
                var totalPieces = cartons * Math.Max(1, packsPerCarton) * Math.Max(1, piecesPerPack)
                    + packs * Math.Max(1, piecesPerPack) + pieces;
                var costPerPiece = totalPieces > 0 ? ParseNumber(editor.Cost.Text) / totalPieces : 0;
                double? SuggestedPrice(double unitFactor, double markup) =>
                    costPerPiece > 0 ? costPerPiece * unitFactor * markup : null;
                _stockPricing.TryGetValue(editor.Product.Text?.Trim() ?? string.Empty, out var savedPricing);
                var enteredPrice = ParseNullableNumber(editor.PiecesPrice.Text);
                var enteredPackPrice = ParseNullableNumber(editor.PackPrice.Text);
                var enteredCartonPrice = ParseNullableNumber(editor.CartonPrice.Text);
                var retailPiecesPrice = editor.Wholesale.IsChecked
                    ? savedPricing?.PcsSalesPrice ?? SuggestedPrice(1, 1.5)
                    : enteredPrice;
                var wholesalePiecesPrice = editor.Wholesale.IsChecked
                    ? enteredPrice
                    : savedPricing?.WholesalePcsSalesPrice ?? SuggestedPrice(1, 1.5);
                var retailPackPrice = editor.Wholesale.IsChecked
                    ? savedPricing?.PackSalesPrice ?? SuggestedPrice(Math.Max(1, piecesPerPack), 1.5)
                    : enteredPackPrice;
                var wholesalePackPrice = editor.Wholesale.IsChecked
                    ? enteredPackPrice
                    : savedPricing?.WholesalePackSalesPrice ?? SuggestedPrice(Math.Max(1, piecesPerPack), 1.5);
                var retailCartonPrice = editor.Wholesale.IsChecked
                    ? savedPricing?.CartonSalesPrice ?? SuggestedPrice(Math.Max(1, piecesPerPack) * Math.Max(1, packsPerCarton), 1.5)
                    : enteredCartonPrice;
                var wholesaleCartonPrice = editor.Wholesale.IsChecked
                    ? enteredCartonPrice
                    : savedPricing?.WholesaleCartonSalesPrice ?? SuggestedPrice(Math.Max(1, piecesPerPack) * Math.Max(1, packsPerCarton), 1.5);
                return new
                {
                    sn = index + 1,
                    productName = editor.Product.Text?.Trim() ?? string.Empty,
                    carton = editor.Carton.IsChecked && cartons > 0,
                    cartonQty = cartons,
                    packsPerCarton,
                    pack = editor.Pack.IsChecked && packs > 0,
                    packQty = packs,
                    pcsCount = piecesPerPack,
                    pcsQty = pieces,
                    totalPcs = cartons * Math.Max(1, packsPerCarton) * Math.Max(1, piecesPerPack)
                        + packs * Math.Max(1, piecesPerPack) + pieces,
                    costPrice = ParseNumber(editor.Cost.Text),
                    pcsCostPrice = costPerPiece,
                    packCostPrice = costPerPiece * piecesPerPack,
                    cartonCostPrice = costPerPiece * piecesPerPack * packsPerCarton,
                    pcsSalesPrice = retailPiecesPrice,
                    wholesalePcsSalesPrice = wholesalePiecesPrice,
                    packSalesPrice = retailPackPrice,
                    wholesalePackSalesPrice = wholesalePackPrice,
                    cartonSalesPrice = retailCartonPrice,
                    wholesaleCartonSalesPrice = wholesaleCartonPrice,
                    wholesale = editor.Wholesale.IsChecked,
                    expiry = editor.Expiry.Text?.Trim() ?? string.Empty
                };
            })
            .Where(row => row.productName.Length > 0 && row.totalPcs > 0)
            .ToList();
        if (rows.Count == 0)
        {
            AddMessage("Enter at least one product and a quantity greater than zero.", true);
            return;
        }
        var missingPricing = _stockEditors.FirstOrDefault(editor =>
        {
            if (string.IsNullOrWhiteSpace(editor.Product.Text))
                return false;
            if (ParseNumber(editor.Cost.Text) <= 0)
                return true;
            var hasCartonPrice = editor.Carton.IsChecked && ParseNumber(editor.CartonQty.Text) > 0 && ParseNumber(editor.CartonPrice.Text) > 0;
            var hasPackPrice = editor.Pack.IsChecked && ParseNumber(editor.PackQty.Text) > 0 && ParseNumber(editor.PackPrice.Text) > 0;
            var hasPiecesPrice = ParseNumber(editor.PiecesPrice.Text) > 0;
            return !hasCartonPrice && !hasPackPrice && !hasPiecesPrice;
        });
        if (missingPricing is not null)
        {
            AddMessage($"Enter a purchase cost and the applicable sales prices for {missingPricing.Product.Text}.", true);
            return;
        }
        if (_stockProductNames.Count > 0 && rows.Any(row =>
                !_stockProductNames.Contains(row.productName, StringComparer.OrdinalIgnoreCase)))
        {
            AddMessage("Select a product from the catalog suggestions.", true);
            return;
        }
        if (rows.Any(row => row.costPrice < 0))
        {
            AddMessage("Purchase cost cannot be negative.", true);
            return;
        }

        try
        {
            var request = new
            {
                date = _rangeTo.HasValue
                    ? new Dictionary<string, string>
                    {
                        ["from"] = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        ["to"] = _rangeTo.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    }
                    : new Dictionary<string, string>
                    {
                        ["date"] = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    },
                companyName = company?.Trim() ?? string.Empty,
                repName = representative?.Trim() ?? string.Empty,
                amountPaid = ParseNumber(amountPaid),
                rows
            };
            var path = _editId is null ? "api/inventory/stock" : $"api/inventory/stock/{Uri.EscapeDataString(_editId)}";
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, _editId is null ? HttpMethod.Post : HttpMethod.Put, path, request);
            var destination = _rangeTo.HasValue
                ? $"/stock/{_selectedDate:yyyy-MM-dd}_to_{_rangeTo.Value:yyyy-MM-dd}"
                : $"/stock/{_selectedDate:yyyy-MM-dd}";
            await PageLayout.NavigateToAsync(destination);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(exception.Message, true);
        }
    }

    private async Task RenderHistoryAsync()
    {
        var from = string.Empty;
        var to = string.Empty;
        if (!string.Equals(_path, "all", StringComparison.OrdinalIgnoreCase))
        {
            var range = _path.Split("_to_", StringSplitOptions.None);
            from = range[0];
            to = range.Length > 1 ? range[1] : from;
        }

        var dates = CreateDateRangeInputs(from, to);
        Workspace.Children.Add(dates.View);
        Workspace.Children.Add(CreateButton("Apply date range", async () =>
        {
            var start = dates.From.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var end = dates.To.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            await PageLayout.NavigateToAsync($"/stock/{start}_to_{end}");
        }));

        var query = string.IsNullOrWhiteSpace(from) ? string.Empty : $"&from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
        var loading = AddLoadingCards(4);
        var stocks = await InventoryApi.GetAsync<List<InventoryStockRecord>>(PageLayout.ApiBaseUrl, $"api/inventory/stock?history=true{query}");
        RemoveLoadingCards(loading);
        Workspace.Children.Add(CreateLabel($"{stocks.Count} purchases · Total {InventoryApi.MoneyText(stocks.Sum(item => item.Total ?? 0))}", 16, true));
        if (stocks.Count == 0)
        {
            AddMessage("No stock purchases found for this date range.");
            return;
        }

        var isAdmin = string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase);
        var rows = new VerticalStackLayout { Spacing = 0, WidthRequest = StockHistoryTableWidth };
        var header = CreateStockHistoryTableRow();
        var headings = new[] { "Date", "Company name", "Rep name", "Total", "Amount paid", "Balance", "Approval", "Actions" };
        for (var index = 0; index < headings.Length; index++)
        {
            var label = CreateLabel(headings[index], 12, true);
            label.HorizontalTextAlignment = TextAlignment.Center;
            AddStockTableCell(header, label, index, true);
        }
        rows.Children.Add(header);
        foreach (var stock in stocks)
        {
            var row = CreateStockHistoryTableRow();
            AddStockTableCell(row, CreateLabel(InventoryApi.DateText(stock.Date ?? stock.RangeFrom)), 0);
            AddStockTableCell(row, CreateLabel(EmptyAsDash(stock.CompanyName)), 1);
            AddStockTableCell(row, CreateLabel(EmptyAsDash(stock.RepName)), 2);
            AddStockTableCell(row, CreateLabel(InventoryApi.MoneyText(stock.Total)), 3);
            AddStockTableCell(row, CreateLabel(InventoryApi.MoneyText(stock.AmountPaid)), 4);
            AddStockTableCell(row, CreateLabel((stock.AmountPaid ?? 0) >= (stock.Total ?? 0)
                ? "✓"
                : InventoryApi.MoneyText(stock.Balance)), 5);
            AddStockTableCell(row, CreateLabel(
                string.Equals(stock.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase) ? "Pending" : "Approved",
                12,
                true), 6);
            var actions = new HorizontalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children = { }
            };
            actions.Children.Add(CreateButton("View", async () =>
                await PageLayout.NavigateToAsync($"/stock/purchase/{Uri.EscapeDataString(stock.Id)}")));
            if (isAdmin)
            {
                if (string.Equals(stock.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase))
                    actions.Children.Add(CreateButton("Approve", async () => await ApprovePurchaseAsync(stock.Id)));
                actions.Children.Add(CreateButton("Delete", async () => await DeletePurchaseAsync(stock.Id)));
            }
            AddStockTableCell(row, actions, 7);
            rows.Children.Add(row);
        }
        var table = new EEE.Components.UI.Table
        {
            BodyContent = rows,
            WidthRequest = StockHistoryTableWidth,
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

    private async Task DeletePurchaseAsync(string id)
    {
        var confirmed = await DisplayAlertAsync("Delete purchase", "Delete this saved stock purchase?", "Delete", "Cancel");
        if (!confirmed)
            return;
        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Delete,
                $"api/inventory/stock/{Uri.EscapeDataString(id)}", null);
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to delete purchase", exception.Message, "OK");
        }
    }

    private async Task ApprovePurchaseAsync(string id)
    {
        var confirmed = await DisplayAlertAsync(
            "Approve stock purchase",
            "Make this staff-submitted stock available for counting and sales?",
            "Approve",
            "Cancel");
        if (!confirmed)
            return;
        try
        {
            await InventoryApi.SendAsync<Dictionary<string, bool>>(
                PageLayout.ApiBaseUrl,
                HttpMethod.Post,
                $"api/inventory/stock/{Uri.EscapeDataString(id)}/approve",
                new { });
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to approve stock purchase", exception.Message, "OK");
        }
    }

    private static Grid CreateStockHistoryTableRow() =>
        new()
        {
            WidthRequest = StockHistoryTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto)],
            ColumnDefinitions = [new ColumnDefinition(130), new ColumnDefinition(175), new ColumnDefinition(175),
                new ColumnDefinition(130), new ColumnDefinition(130), new ColumnDefinition(130), new ColumnDefinition(120),
                new ColumnDefinition(290)],
            ColumnSpacing = 0
        };

    private async Task RenderPurchaseAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            AddMessage("A stock purchase ID is required.", true);
            return;
        }
        var purchase = await InventoryApi.GetAsync<InventoryStockRecord>(PageLayout.ApiBaseUrl, $"api/inventory/stock/{Uri.EscapeDataString(id)}");
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1.5),
            Children =
            {
                CreateLabel($"Purchase date: {InventoryApi.DateText(purchase.Date)}"),
                CreateLabel($"Supplier: {EmptyAsDash(purchase.CompanyName.Length == 0 ? purchase.Stocks.FirstOrDefault()?.CompanyName : purchase.CompanyName)} · Rep: {EmptyAsDash(purchase.RepName.Length == 0 ? purchase.Stocks.FirstOrDefault()?.RepName : purchase.RepName)}"),
                CreateLabel($"Approval: {(string.Equals(purchase.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase) ? "Pending" : "Approved")}"),
                CreateLabel($"Total: {InventoryApi.MoneyText(purchase.Total)} · Paid: {InventoryApi.MoneyText(purchase.AmountPaid)}"),
                CreateLabel($"Balance: {InventoryApi.MoneyText((purchase.Total ?? 0) - (purchase.AmountPaid ?? 0))}", 16, true)
            }
        }));
        foreach (var row in purchase.Stocks)
        {
            Workspace.Children.Add(CreateCard(new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    CreateLabel(row.ProductName, 16, true),
                    CreateLabel($"{row.TotalPcs.GetValueOrDefault():N0} pcs · Cost {InventoryApi.MoneyText(row.CostPrice)}"),
                    CreateLabel($"Retail: pc {InventoryApi.MoneyText(row.PcsSalesPrice)} · pack {InventoryApi.MoneyText(row.PackSalesPrice)} · carton {InventoryApi.MoneyText(row.CartonSalesPrice)}"),
                    CreateLabel($"Expiry: {InventoryApi.DateText(row.Expiry)}")
                }
            }));
        }
        if (string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(purchase.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase))
                Workspace.Children.Add(CreateButton("Approve stock purchase", async () => await ApprovePurchaseAsync(purchase.Id)));
            Workspace.Children.Add(CreateButton("Edit purchase", async () => await PageLayout.NavigateToAsync($"/stock?edit={Uri.EscapeDataString(purchase.Id)}")));
        }
    }

    private async Task RenderProductsAsync()
    {
        var search = new Entry { Placeholder = "Search stock products" };
        Workspace.Children.Add(search);
        var loading = AddLoadingCards(4);
        var products = await InventoryApi.GetAsync<List<InventoryProductAvailability>>(PageLayout.ApiBaseUrl, "api/inventory/products/availability");
        RemoveLoadingCards(loading);
        var resultView = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(resultView);
        void UpdateProducts()
        {
            resultView.Children.Clear();
            var query = search.Text?.Trim() ?? string.Empty;
            var filtered = products.Where(item => item.ProductName.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(150).ToList();
            if (filtered.Count == 0)
            {
                resultView.Children.Add(CreateLabel("No products match this search."));
                return;
            }
            foreach (var product in filtered)
            {
                resultView.Children.Add(CreateCard(new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(1),
                    Children =
                    {
                        CreateLabel(product.ProductName, 16, true),
                        CreateLabel($"Available: {(product.AvailablePieces ?? product.AvailablePcs ?? 0):N0} pcs"),
                        CreateLabel($"Expiry: {InventoryApi.DateText(product.ShortestExpiry ?? product.Expiry)}")
                    }
                }));
            }
        }
        search.TextChanged += (_, _) => UpdateProducts();
        UpdateProducts();
    }

    private async Task RenderCountAsync()
    {
        var role = CommerceSessionState.CurrentUser?.Role;
        var canSave = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase);
        var date = new DatePicker
        {
            Date = _selectedDate,
            MaximumWidthRequest = 160,
            BackgroundColor = Colors.Transparent
        };
        SetThemeColor(date, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        date.DateSelected += async (_, args) =>
        {
            _selectedDate = args.NewDate.GetValueOrDefault().Date;
            await PageLayout.NavigateToAsync($"/stock/count?date={_selectedDate:yyyy-MM-dd}");
        };
        Workspace.Children.Add(CreateLabel("Count date", 13, true));
        Workspace.Children.Add(date);
        var countSearch = new Entry { Placeholder = "Filter products", MaximumWidthRequest = 320, BackgroundColor = Colors.Transparent };
        var shelfFilter = new Picker { Title = "Filter shelf", MaximumWidthRequest = 240, BackgroundColor = Colors.Transparent };
        var countSort = new Picker
        {
            Title = "Sort products",
            ItemsSource = new List<string> { "Uncounted first", "Name", "Sales price", "Shelf" },
            SelectedIndex = 0,
            MaximumWidthRequest = 240,
            BackgroundColor = Colors.Transparent
        };
        var countSaveShelf = new Picker
        {
            Title = "Save count to shelf",
            ItemsSource = new List<string> { "No shelf" },
            SelectedIndex = 0,
            MaximumWidthRequest = 240,
            BackgroundColor = Colors.Transparent
        };
        _countSearch = countSearch;
        _countShelfFilter = shelfFilter;
        _countSort = countSort;
        _countSaveShelf = countSaveShelf;
        foreach (var picker in new[] { shelfFilter, countSort, countSaveShelf })
            SetThemeColor(picker, Picker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        SetThemeColor(countSearch, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        var filters = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)],
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            ColumnSpacing = TailwindScale.Space(2),
            RowSpacing = TailwindScale.Space(1),
            MaximumWidthRequest = 960,
            HorizontalOptions = LayoutOptions.Center
        };
        filters.Add(countSearch);
        filters.Add(shelfFilter, 1);
        filters.Add(countSort, 0, 1);
        filters.Add(countSaveShelf, 1, 1);
        Workspace.Children.Add(filters);
        var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        actions.Children.Add(CreateButton("View counts", async () => await PageLayout.NavigateToAsync("/stock/count/all")));
        if (canSave)
        {
            actions.Children.Add(CreateButton("Create shelf", CreateCountShelfAsync));
            actions.Children.Add(CreateButton("Save stock count", SaveCountAsync));
        }
        Workspace.Children.Add(actions);
        _countRows = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = _countRows
        });
        var paging = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        paging.Children.Add(CreateActionButton("Previous", () =>
        {
            _countPage = Math.Max(1, _countPage - 1);
            RenderCountRows();
        }));
        _countPageStatus = CreateLabel(string.Empty);
        paging.Children.Add(_countPageStatus);
        paging.Children.Add(CreateActionButton("Next", () =>
        {
            _countPage++;
            RenderCountRows();
        }));
        Workspace.Children.Add(paging);
        var loading = AddLoadingCards(5);
        var response = await InventoryApi.GetAsync<InventoryCountProductsResponse>(
            PageLayout.ApiBaseUrl,
            $"api/inventory/stock-counts?mode=products&date={_selectedDate:yyyy-MM-dd}");
        RemoveLoadingCards(loading);
        _countProducts = response.Products;
        _countShelves = response.Shelves;
        _countEntries.Clear();
        _countExpiryEntries.Clear();
        _countDifferenceLabels.Clear();
        foreach (var product in _countProducts)
            product.ExpiryInput = product.Expiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var shelves = _countShelves.OrderBy(shelf => shelf.Name, StringComparer.OrdinalIgnoreCase).ToList();
        _countShelfFilter.ItemsSource = new List<string> { "All shelves", "Unassigned" }
            .Concat(shelves.Select(shelf => shelf.Name)).ToList();
        _countShelfFilter.SelectedIndex = 0;
        _countSaveShelf.ItemsSource = new List<string> { "No shelf" }.Concat(shelves.Select(shelf => shelf.Name)).ToList();
        _countSaveShelf.SelectedIndex = 0;
        _countSearch.TextChanged += (_, _) => { _countPage = 1; RenderCountRows(); };
        _countShelfFilter.SelectedIndexChanged += (_, _) => { _countPage = 1; RenderCountRows(); };
        _countSort.SelectedIndexChanged += (_, _) => { _countPage = 1; RenderCountRows(); };
        RenderCountRows();
    }

    private void RenderCountRows()
    {
        if (_countRows is null)
            return;
        _countRows.Children.Clear();
        _countDifferenceLabels.Clear();
        var query = _countSearch?.Text?.Trim() ?? string.Empty;
        var shelfFilter = _countShelfFilter?.SelectedItem as string;
        var filtered = _countProducts
            .Where(product => product.ProductName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Where(product => shelfFilter == "Unassigned"
                ? string.IsNullOrWhiteSpace(product.ShelfName)
                : shelfFilter is null or "All shelves" || string.Equals(product.ShelfName, shelfFilter, StringComparison.OrdinalIgnoreCase));
        var sorted = (_countSort?.SelectedIndex ?? 0) switch
        {
            1 => filtered.OrderBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase),
            2 => filtered.OrderByDescending(product => product.SalesPrice ?? 0),
            3 => filtered.OrderBy(product => product.ShelfName, StringComparer.OrdinalIgnoreCase).ThenBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase),
            _ => filtered.OrderBy(product => product.CountedPcs.HasValue || _countEntries.ContainsKey(CountProductKey(product)) && ParseNullableNumber(_countEntries[CountProductKey(product)].Text).HasValue)
                .ThenBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase)
        };
        var products = sorted.ToList();
        var pageCount = Math.Max(1, (int)Math.Ceiling(products.Count / (double)StockCountPageSize));
        _countPage = Math.Clamp(_countPage, 1, pageCount);
        if (_countPageStatus is not null)
            _countPageStatus.Text = $"Page {_countPage} of {pageCount} · {products.Count} products";

        var header = CreateCountTableRow();
        var headings = new[] { "Product", "Shelf", "Expected stock", "Expiry", "Sales price", "Count (pcs)", "Difference", "Merge" };
        for (var index = 0; index < headings.Length; index++)
        {
            var label = CreateLabel(headings[index], 12, true);
            label.HorizontalTextAlignment = TextAlignment.Center;
            AddStockTableCell(header, label, index, true);
        }
        _countRows.Children.Add(header);
        var visible = products.Skip((_countPage - 1) * StockCountPageSize).Take(StockCountPageSize);
        foreach (var product in visible)
        {
            var key = CountProductKey(product);
            if (!_countEntries.TryGetValue(key, out var counted))
            {
                counted = NumberEntry("Counted pieces");
                var savedCount = product.SavedCountedPcs ?? product.CountedPcs;
                if (savedCount.HasValue)
                {
                    product.CountedPcs = savedCount;
                    counted.Text = savedCount.Value.ToString(CultureInfo.InvariantCulture);
                }
                counted.TextChanged += (_, args) =>
                {
                    product.CountedPcs = ParseNullableNumber(args.NewTextValue);
                    if (_countDifferenceLabels.TryGetValue(key, out var currentLabel))
                        currentLabel.Text = product.CountedPcs.HasValue
                            ? CountDifferenceText(product.CountedPcs.Value - product.ExpectedPcs, product.PacksPerCarton, product.PcsCount)
                            : "Not counted";
                };
                _countEntries[key] = counted;
            }

            if (!_countExpiryEntries.TryGetValue(key, out var expiry))
            {
                expiry = new Entry
                {
                    Placeholder = "YYYY-MM-DD",
                    Text = product.ExpiryInput,
                    Keyboard = Keyboard.Text
                };
                expiry.TextChanged += (_, args) => product.ExpiryInput = args.NewTextValue;
                _countExpiryEntries[key] = expiry;
            }

            var difference = product.CountedPcs.HasValue ? product.CountedPcs.Value - product.ExpectedPcs : (double?)null;
            var differenceLabel = CreateLabel(difference.HasValue ? CountDifferenceText(difference.Value, product.PacksPerCarton, product.PcsCount) : "Not counted");
            _countDifferenceLabels[key] = differenceLabel;
            var row = CreateCountTableRow();
            AddStockTableCell(row, CreateLabel(product.ProductName, 13, true), 0);
            AddStockTableCell(row, CreateLabel(EmptyAsDash(product.ShelfName)), 1);
            AddStockTableCell(row, CreateLabel($"{product.ExpectedPcs:N0} pcs"), 2);
            AddStockTableCell(row, expiry, 3);
            AddStockTableCell(row, CreateLabel(InventoryApi.MoneyText(product.SalesPrice)), 4);
            AddStockTableCell(row, counted, 5);
            AddStockTableCell(row, differenceLabel, 6);
            if (string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase))
                AddStockTableCell(row, CreateActionButton("Merge", () => _ = MergeCountProductAsync(product)), 7);
            else
                AddStockTableCell(row, CreateLabel("—"), 7);
            _countRows.Children.Add(row);
        }
        if (products.Count == 0)
            _countRows.Children.Add(CreateLabel("No products match this search."));
    }

    private async Task SaveCountAsync()
    {
        var role = CommerceSessionState.CurrentUser?.Role;
        if (!string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase))
        {
            AddMessage("Sign in with an account that can manage stock counts.", true);
            return;
        }
        var rows = _countProducts
            .Select(product =>
            {
                var key = CountProductKey(product);
                _countEntries.TryGetValue(key, out var entry);
                _countExpiryEntries.TryGetValue(key, out var expiryEntry);
                var expiryText = expiryEntry?.Text ?? product.ExpiryInput;
                var expiry = string.IsNullOrWhiteSpace(expiryText) ? product.Expiry : ParseDate(expiryText);
                return new
                {
                    productName = product.ProductName,
                    productKey = key,
                    expectedPcs = product.ExpectedPcs,
                    countedPcs = entry is null ? product.CountedPcs : ParseNullableNumber(entry.Text),
                    expiry = expiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty
                };
            })
            .Where(row => row.countedPcs.HasValue || !string.IsNullOrWhiteSpace(row.expiry))
            .ToList();
        if (rows.Count == 0)
        {
            AddMessage("Enter at least one counted quantity before saving.", true);
            return;
        }
        if (_countExpiryEntries.Values.Any(entry => !string.IsNullOrWhiteSpace(entry.Text) && !ParseDate(entry.Text).HasValue))
        {
            AddMessage("Enter expiry dates in YYYY-MM-DD format.", true);
            return;
        }
        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Post, "api/inventory/stock-counts", new
            {
                date = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                shelfId = _countSaveShelf?.SelectedIndex > 0
                    ? _countShelves.FirstOrDefault(shelf => string.Equals(shelf.Name, _countSaveShelf.SelectedItem as string, StringComparison.OrdinalIgnoreCase))?.Id
                    : null,
                rows
            });
            await PageLayout.NavigateToAsync($"/stock/count/{_selectedDate:yyyy-MM-dd}");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(exception.Message, true);
        }
    }

    private async Task CreateCountShelfAsync()
    {
        var name = await DisplayPromptAsync("Create shelf", "Enter a shelf name.");
        if (string.IsNullOrWhiteSpace(name))
            return;
        try
        {
            var shelf = await InventoryApi.SendAsync<InventoryShelf>(
                PageLayout.ApiBaseUrl,
                HttpMethod.Post,
                "api/inventory/shelves",
                new { name = name.Trim() });
            _countShelves.Add(shelf);
            var shelfNames = (_countShelfFilter?.ItemsSource as IList<string>)?.ToList() ?? new List<string> { "All shelves", "Unassigned" };
            if (!shelfNames.Contains(shelf.Name, StringComparer.OrdinalIgnoreCase))
                shelfNames.Add(shelf.Name);
            if (_countShelfFilter is not null)
            {
                _countShelfFilter.ItemsSource = shelfNames;
                _countShelfFilter.SelectedIndex = 0;
            }
            if (_countSaveShelf is not null)
            {
                var saveNames = (_countSaveShelf.ItemsSource as IList<string>)?.ToList() ?? new List<string> { "No shelf" };
                saveNames.Add(shelf.Name);
                _countSaveShelf.ItemsSource = saveNames;
                _countSaveShelf.SelectedItem = shelf.Name;
            }
            AddMessage("Shelf created.");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(exception.Message, true);
        }
    }

    private async Task MergeCountProductAsync(InventoryCountProduct source)
    {
        var target = await DisplayPromptAsync("Merge product", $"Enter the product name that should keep the records for {source.ProductName}.");
        if (string.IsNullOrWhiteSpace(target) || string.Equals(target.Trim(), source.ProductName, StringComparison.OrdinalIgnoreCase))
            return;
        var confirmed = await DisplayAlertAsync("Confirm merge", $"Merge {source.ProductName} into {target.Trim()}? This changes saved stock, sales, and count records.", "Merge", "Cancel");
        if (!confirmed)
            return;
        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Patch, "api/inventory/stock-counts/merge", new
            {
                sourceProductName = source.ProductName,
                targetProductName = target.Trim()
            });
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(exception.Message, true);
        }
    }

    private static Grid CreateCountTableRow()
    {
        var row = new Grid
        {
            WidthRequest = StockCountTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto)],
            ColumnSpacing = 0
        };
        foreach (var width in new double[] { 320, 145, 145, 160, 130, 145, 250, 125 })
            row.ColumnDefinitions.Add(new ColumnDefinition(width));
        return row;
    }

    private static string CountProductKey(InventoryCountProduct product) =>
        string.IsNullOrWhiteSpace(product.ProductKey) ? product.ProductName : product.ProductKey;

    private static string CountDifferenceText(double difference, double? packsPerCarton, double? piecesPerPack)
    {
        var sign = difference > 0 ? "+" : difference < 0 ? "-" : string.Empty;
        var remaining = Math.Abs(difference);
        var cartonSize = Math.Max(1, (packsPerCarton ?? 1) * (piecesPerPack ?? 1));
        var cartons = (int)Math.Floor(remaining / cartonSize);
        remaining %= cartonSize;
        var packs = (int)Math.Floor(remaining / Math.Max(1, piecesPerPack ?? 1));
        var pieces = (int)(remaining % Math.Max(1, piecesPerPack ?? 1));
        return $"{sign}{cartons} carton(s), {packs} pack(s), {pieces} pcs";
    }

    private async Task RenderCountHistoryAsync(string token)
    {
        var (from, to) = GetRange(token);
        var query = string.IsNullOrWhiteSpace(from) ? string.Empty : $"?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
        var loading = AddLoadingCards(4);
        var counts = await InventoryApi.GetAsync<List<InventoryCountRecord>>(PageLayout.ApiBaseUrl, $"api/inventory/stock-counts{query}");
        RemoveLoadingCards(loading);
        Workspace.Children.Add(CreateLabel($"{counts.Count} saved counts", 16, true));
        if (counts.Count == 0)
        {
            AddMessage("No stock counts found for this date range.");
            return;
        }
        var detailArea = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(detailArea);
        foreach (var count in counts)
        {
            var card = new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    CreateLabel(InventoryApi.DateText(count.Date), 16, true),
                    CreateLabel($"Shelf: {EmptyAsDash(count.Shelf?.Name)} · Products: {count.TotalLines} · Counted: {count.CountedLines}")
                }
            };
            Workspace.Children.Add(CreateCard(card));
            Workspace.Children.Add(CreateActionButton("View count", () =>
            {
                detailArea.Children.Clear();
                detailArea.Children.Add(CreateLabel($"Count details · {InventoryApi.DateText(count.Date)}", 18, true));
                foreach (var line in count.Lines)
                    detailArea.Children.Add(CreateCard(new VerticalStackLayout
                    {
                        Spacing = TailwindScale.Space(1),
                        Children =
                        {
                            CreateLabel(line.ProductName, 15, true),
                            CreateLabel($"Expected: {line.ExpectedPcs:N0} · Counted: {line.CountedPcs?.ToString("N0") ?? "—"} · Difference: {(line.DifferencePcs ?? line.Difference)?.ToString("N0") ?? "—"}")
                        }
                    }));
            }));
        }
    }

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
                Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                Content = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 20, WidthRequest = 210 },
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 14, HorizontalOptions = LayoutOptions.Fill },
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 14, WidthRequest = 260 }
                    }
                }
            };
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

    private sealed class StockLineEditor
    {
        public Entry Product { get; init; } = new();
        public EEE.Components.UI.AutocompleteEntry ProductAutocomplete { get; init; } = new("Product name");
        public Label SerialNumber { get; init; } = new();
        public CheckBox Carton { get; init; } = new();
        public CheckBox Pack { get; init; } = new();
        public Entry CartonQty { get; init; } = new();
        public Entry PacksPerCarton { get; init; } = new();
        public Entry PackQty { get; init; } = new();
        public Entry PiecesPerPack { get; init; } = new();
        public Entry Pieces { get; init; } = new();
        public Label TotalPieces { get; init; } = new();
        public Entry Cost { get; init; } = new();
        public Entry PiecesRate { get; init; } = new();
        public Label PreviousRate { get; init; } = new();
        public CheckBox UsePreviousRate { get; init; } = new();
        public Label PreviousPiecesPrice { get; init; } = new();
        public CheckBox UsePreviousPiecesPrice { get; init; } = new();
        public Label PreviousPackPrice { get; init; } = new();
        public CheckBox UsePreviousPackPrice { get; init; } = new();
        public Label PreviousCartonPrice { get; init; } = new();
        public CheckBox UsePreviousCartonPrice { get; init; } = new();
        public CheckBox Wholesale { get; init; } = new();
        public Entry PiecesPrice { get; init; } = new();
        public Entry PackPrice { get; init; } = new();
        public Entry CartonPrice { get; init; } = new();
        public Entry Expiry { get; init; } = new();
        public Grid Row { get; set; } = new();
        public string? CostBeforePreviousRate { get; set; }
        public bool IsUpdatingCost { get; set; }
        public bool IsUpdatingRate { get; set; }
        public bool IsEditingRate { get; set; }
        public bool SuppressPackagingDialog { get; set; }
        public bool IsUpdatingSuggestions { get; set; }
        public bool IsManualPriceEdit { get; set; }
        public string LastProductName { get; set; } = string.Empty;
        public bool ManualPiecesPrice { get; set; }
        public bool ManualPackPrice { get; set; }
        public bool ManualCartonPrice { get; set; }
    }
}
