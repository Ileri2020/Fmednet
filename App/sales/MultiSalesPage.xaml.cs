using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text;
using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class MultiSalesPage : RoutedView, IQueryAttributable
{
    private const double SalesTableWidth = 1175;
    private readonly List<SaleLineEditor> _lineEditors = [];
    private readonly Dictionary<string, InventorySalePricing> _stockPricing = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _saleProductNames = [];
    private bool _saleCatalogLoaded;
    private string _path = string.Empty;
    private string? _editId;
    private string? _saleId;
    private string? _queryFrom;
    private string? _queryTo;
    private DateTime _selectedDate = DateTime.Today;
    private DateTime? _rangeTo;
    private int _renderVersion;
    private string? _afterReceiptNavigation;
    private Button? _saleAddRowButton;
    private Func<string, Task>? _embeddedNavigation;

    public MultiSalesPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ReceiptDialog.Dismissed += async (_, _) => await FinishReceiptFlowAsync();
        ReceiptPreview.Navigated += (_, args) =>
        {
            ReceiptPrintButton.IsEnabled = args.Result == WebNavigationResult.Success;
            if (args.Result != WebNavigationResult.Success)
            {
                ReceiptPrintStatus.Text = "The receipt preview could not be loaded.";
                ReceiptPrintStatus.IsVisible = true;
            }
        };
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _path = GetQueryValue(query, "path") ?? string.Empty;
        _editId = GetQueryValue(query, "edit");
        _saleId = GetQueryValue(query, "id");
        _queryFrom = GetQueryValue(query, "from");
        _queryTo = GetQueryValue(query, "to");
        if (DateTime.TryParse(GetQueryValue(query, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            _selectedDate = date.Date;
        RefreshInitialLoadForRouteChange(RenderAsync);
    }

    internal void ConfigureEmbeddedNavigation(Func<string, Task> navigate) =>
        _embeddedNavigation = navigate;

    internal void SetEmbeddedActive(bool isActive) =>
        SetRouteActive(isActive);

    private Task NavigateWithinSalesAsync(string path) =>
        _embeddedNavigation is not null
            && (path.StartsWith("/sales", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/multisales", StringComparison.OrdinalIgnoreCase))
            ? _embeddedNavigation(path)
            : PageLayout.NavigateToAsync(path);

    private async Task RenderAsync()
    {
        var version = ++_renderVersion;
        Workspace.IsVisible = false;
        AccessLoading.IsVisible = AccessLoading.IsRunning = true;
        AddHeading(GetPageTitle(), "Track daily and range-based sales.");
        AddNavigation();
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (version != _renderVersion) return;
            Workspace.Children.Clear();
            Workspace.IsVisible = true;
            if (user is null)
            {
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(GetReturnRoute()));
                return;
            }
            if (!HasSalesAccess(user.Role))
            {
                AddHeading("Access restricted", $"You are signed in as {user.Role}, but Multisales is limited to staff and administrators.");
                WorkspaceNavigation.IsVisible = false;
                Workspace.Children.Add(CreateButton("Open my account", async () => await PageLayout.NavigateToAsync("/account")));
                return;
            }
            if (!string.IsNullOrWhiteSpace(_editId) && !string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase))
            {
                AddHeading("Multisales", "Only administrators can edit saved multisales.");
                WorkspaceNavigation.IsVisible = true;
                AddNavigation();
                return;
            }

            WorkspaceNavigation.IsVisible = true;
            AddHeading(GetPageTitle(), "Track daily and range-based sales.");
            AddNavigation();
            if (string.Equals(_path, "daily", StringComparison.OrdinalIgnoreCase))
                await RenderHistoryAsync("daily");
            else if (string.Equals(_path, "unstocked", StringComparison.OrdinalIgnoreCase))
                await RenderUnstockedAsync();
            else if (_path.StartsWith("view/", StringComparison.OrdinalIgnoreCase))
                await RenderSaleDetailAsync(_path["view/".Length..]);
            else if (!string.IsNullOrWhiteSpace(_saleId))
                await RenderSaleDetailAsync(_saleId);
            else if (IsRangePath(_path))
                await RenderHistoryAsync("range");
            else
                await RenderSaleFormAsync(_editId);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (version != _renderVersion) return;
            Workspace.Children.Clear();
            Workspace.IsVisible = true;
            WorkspaceNavigation.IsVisible = true;
            var isForbidden = exception is HttpRequestException { StatusCode: HttpStatusCode.Forbidden };
            var isUnauthorized = exception is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized };
            AddHeading(
                isForbidden ? "Access denied" : "Unable to load sales",
                GetSignInFailureMessage(exception));
            if (isUnauthorized)
            {
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(GetReturnRoute()));
            }
            else if (isForbidden)
                Workspace.Children.Add(CreateButton("Open my account", async () => await PageLayout.NavigateToAsync("/account")));
            else
                Workspace.Children.Add(CreateButton("Retry", async () =>
                {
                    CommerceSessionState.ResetFailedSessionCheck();
                    await RunInitialLoadAsync(RenderAsync);
                }));
            AddNavigation();
        }
        finally
        {
            if (version == _renderVersion) AccessLoading.IsVisible = AccessLoading.IsRunning = false;
        }
    }

    private static bool HasSalesAccess(string role) =>
        string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
        || string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase);

    private static string GetSignInFailureMessage(Exception exception) =>
        exception switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } =>
                "You are not signed in or your session expired. Sign in with a staff or administrator account.",
            HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
                "You are signed in, but this account is not authorized to use Multisales. Contact an administrator.",
            JsonException =>
                "We couldn't verify your sign-in because the session service returned invalid data. Check your connection and try again.",
            TaskCanceledException =>
                "We couldn't verify your sign-in because the service timed out. Check your connection and try again.",
            HttpRequestException =>
                "We couldn't verify your sign-in because the service is unreachable. Check your connection and try again.",
            _ =>
                "We couldn't verify your sign-in status. Please try again.",
        };

    private static string GetSalesOperationFailureMessage(Exception exception, string operation) =>
        exception switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } =>
                $"Your session expired. Sign in again to {operation}.",
            HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
                $"You are signed in, but your account isn't authorized to {operation}. Contact an administrator.",
            JsonException =>
                $"The server returned invalid data while trying to {operation}. Please retry.",
            TaskCanceledException =>
                $"The request to {operation} timed out. Check your connection and retry.",
            HttpRequestException =>
                $"Unable to connect to the service to {operation}. Check your network and retry.",
            _ =>
                $"Unable to {operation}. Please try again.",
        };

    private string GetPageTitle() =>
        _path.Equals("unstocked", StringComparison.OrdinalIgnoreCase) ? "Unstocked sales"
        : _path.Equals("daily", StringComparison.OrdinalIgnoreCase) ? "Daily sales"
        : _path.StartsWith("view/", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(_saleId) ? "Sale details"
        : IsRangePath(_path) ? "Sales history"
        : string.IsNullOrWhiteSpace(_editId) ? "Multisales" : "Edit multisale";

    private string GetReturnRoute()
    {
        var route = _embeddedNavigation is null ? "/multisales" : "/sales";
        var query = new List<string>();
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                query.Add($"{name}={Uri.EscapeDataString(value)}");
        }

        Add("path", _path);
        Add("edit", _editId);
        Add("id", _saleId);
        Add("from", _queryFrom);
        Add("to", _queryTo);
        Add("date", _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return query.Count == 0 ? route : $"{route}?{string.Join("&", query)}";
    }

    private void AddNavigation()
    {
        if (_embeddedNavigation is not null)
        {
            WorkspaceNavigation.IsVisible = false;
            return;
        }
        if (WorkspaceNavigation.Content is not null) return;
        var links = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        AddNavigationButton(links, "Quick sales", async () => await NavigateWithinSalesAsync("/sales"));
        AddNavigationButton(links, "Multisales", () => Task.CompletedTask, selected: true);
        AddNavigationButton(links, "Today's sales", async () => await NavigateWithinSalesAsync($"/multisales/daily?date={DateTime.Today:yyyy-MM-dd}"));
        AddNavigationButton(links, "View sales", async () => await NavigateWithinSalesAsync("/multisales/all"));
        AddNavigationButton(links, "Unstocked", async () => await NavigateWithinSalesAsync("/multisales/unstocked"));
        WorkspaceNavigation.Content = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = links,
            HeightRequest = TailwindScale.Space(11),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        };
    }

    private async Task RenderSaleFormAsync(string? editId)
    {
        var datePicker = new DatePicker
        {
            Date = _selectedDate,
            MaximumDate = DateTime.Today.AddYears(2),
            BackgroundColor = Colors.Transparent,
            MaximumWidthRequest = 320
        };
        SetThemeColor(datePicker, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        datePicker.DateSelected += (_, args) =>
        {
            _selectedDate = args.NewDate.GetValueOrDefault().Date;
            _rangeTo = null;
        };
        var dateField = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            WidthRequest = 220,
            Children = { CreateLabel("Date", 13, true), datePicker }
        };
        var customerAutocomplete = new EEE.Components.UI.AutocompleteEntry("Enter customer name");
        var customer = customerAutocomplete.Input;
        var customerField = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            WidthRequest = 340,
            Children = { CreateLabel("Customer name", 13, true), customerAutocomplete }
        };
        var staffName = CommerceSessionState.CurrentUser?.Name ?? "Signed-in user";
        var saleMeta = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.End,
            HorizontalOptions = LayoutOptions.Fill,
            Children =
            {
                dateField,
                customerField,
                CreateLabel($"Staff: {staffName}", 13)
            }
        };

        var lineContainer = new VerticalStackLayout
        {
            Spacing = 0,
            Padding = new Thickness(0, TailwindScale.Space(2)),
            WidthRequest = SalesTableWidth
        };
        var salesRows = new ScrollView
        {
            Orientation = ScrollOrientation.Vertical,
            Content = lineContainer,
            MaximumHeightRequest = GetTableBodyMaxHeight(),
            VerticalScrollBarVisibility = ScrollBarVisibility.Always
        };
        var stickyTable = new Grid
        {
            WidthRequest = SalesTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            Children = { CreateSalesTableHeader(), salesRows }
        };
        Grid.SetRow(salesRows, 1);
        var table = new EEE.Components.UI.Table
        {
            BodyContent = stickyTable,
            WidthRequest = SalesTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        var tableScroll = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        };
        var tableSection = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                CreateLabel("Products", 19, true),
                tableScroll
            }
        };
        var totalSales = CreateLabel("Total sales: ₦0", 17, true);
        var payment = new Picker
        {
            Title = "Payment method",
            ItemsSource = new[] { "cash", "pos", "cash&pos" },
            SelectedIndex = 0,
            BackgroundColor = Colors.Transparent
        };
        SetThemeColor(payment, Picker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        var cashPaid = NumberEntry("Cash paid");
        var posPaid = NumberEntry("POS / transfer paid");
        var change = NumberEntry("Change");
        var paymentGrid = new Grid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Star)
            ],
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            ColumnSpacing = TailwindScale.Space(2),
            RowSpacing = TailwindScale.Space(1),
            MaximumWidthRequest = 880,
            HorizontalOptions = LayoutOptions.Center
        };
        AddFormField(paymentGrid, "Payment method", payment, 0);
        AddFormField(paymentGrid, "Cash paid", cashPaid, 1);
        AddFormField(paymentGrid, "POS / transfer paid", posPaid, 2);
        AddFormField(paymentGrid, "Change", change, 3);

        _saleAddRowButton = CreateActionButton("Add row", () =>
        {
            AddSaleLine(lineContainer, totalSales);
            RefreshSaleTotal(totalSales);
        });
        var buttons = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        buttons.Children.Add(CreateButton(editId is null ? "Save sale" : "Save changes", async () =>
            await SaveSaleAsync(editId, customer.Text, payment.SelectedItem?.ToString() ?? string.Empty, cashPaid.Text, posPaid.Text, change.Text)));

        var form = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(4),
            Children =
            {
                saleMeta,
                tableSection,
#if INVENTORY_LOCAL_DB
                CreateSyncNavigationButton(),
#endif
                CreateDivider(),
                totalSales,
                paymentGrid,
                buttons
            }
        };
        Workspace.Children.Add(CreateCard(form));

        for (var index = 0; index < 4; index++)
            AddSaleLine(lineContainer, totalSales);
        lineContainer.Children.Add(_saleAddRowButton);
        RefreshSaleTotal(totalSales);
        await Task.WhenAll(
            LoadSaleCatalogAsync(),
            LoadCustomerNamesAsync(customerAutocomplete));
        if (editId is null)
            return;

        var loading = AddSkeletonCards(2);
        var record = await InventoryApi.GetAsync<InventorySaleRecord>(PageLayout.ApiBaseUrl, $"api/inventory/sales/{Uri.EscapeDataString(editId)}");
        foreach (var skeleton in loading)
            Workspace.Children.Remove(skeleton);
        _selectedDate = record.Date?.ToLocalTime().Date ?? record.RangeFrom?.ToLocalTime().Date ?? _selectedDate;
        _rangeTo = record.Date is null ? record.RangeTo?.ToLocalTime().Date : null;
        datePicker.Date = _selectedDate;
        datePicker.IsEnabled = !_rangeTo.HasValue;
        var savedRows = record.Sales;
        if (savedRows.Count > 0)
        {
            lineContainer.Children.Clear();
            _lineEditors.Clear();
            foreach (var row in savedRows)
            {
                var editor = AddSaleLine(lineContainer, totalSales);
                editor.Product.Text = row.ProductName;
                editor.Carton.IsChecked = row.Carton;
                editor.CartonQuantity.Text = row.CartonQty?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.Pack.IsChecked = row.Pack;
                editor.PackQuantity.Text = row.PackQty?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                var piecesQuantity = row.PcsQty ?? row.Qty ?? ((!row.Carton && !row.Pack) ? row.TotalPcs : null);
                editor.Quantity.Text = piecesQuantity?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.Price.Text = (row.SalesPrice ?? row.Price)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                editor.HasManualPrice = editor.Price.Text.Length > 0;
                RefreshSaleLine(editor, true);
            }
            lineContainer.Children.Add(_saleAddRowButton);
            customer.Text = savedRows.FirstOrDefault()?.CustomerName ?? record.CustomerName;
        }
        else
            AddSaleLine(lineContainer, totalSales);
        RefreshSaleTotal(totalSales);
        payment.SelectedItem = string.IsNullOrWhiteSpace(record.PaymentMethod) ? "cash" : record.PaymentMethod;
        cashPaid.Text = record.CashPaid?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        posPaid.Text = record.PosPayment?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        change.Text = record.Change?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private async Task LoadSaleCatalogAsync()
    {
        _saleCatalogLoaded = false;
        _saleProductNames = [];
        _stockPricing.Clear();
        try
        {
            var syncStatus = string.Empty;
            if (!InventoryApi.IsOfflineInventoryMode)
            {
                try
                {
                    var syncedCount = await InventoryApi.SyncPendingSalesAsync(PageLayout.ApiBaseUrl);
                    if (syncedCount > 0)
                        syncStatus = $"Synced {syncedCount} offline sale(s).";
                }
                catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
                {
                    syncStatus = GetSalesOperationFailureMessage(exception, "sync pending sales");
                }
            }

            List<InventoryProductSnapshot> importedProducts = [];
            InventorySalesCatalog catalog;
            var missingOfflineCatalog = false;
            if (InventoryApi.IsOfflineInventoryMode)
            {
                importedProducts = await InventoryApi.GetImportedProductSnapshotsAsync();
                if (importedProducts.Count == 0)
                    throw new InvalidOperationException("No server-imported products are available locally. Go online and sync the Products database before recording offline sales.");

                var cachedCatalog = await InventoryApi.GetOfflineCachedOrDefaultAsync<InventorySalesCatalog>(
                    PageLayout.ApiBaseUrl, "api/inventory/sales/catalog");
                catalog = cachedCatalog ?? new InventorySalesCatalog();
                missingOfflineCatalog = cachedCatalog is null;
            }
            else
            {
                catalog = await InventoryApi.GetAsync<InventorySalesCatalog>(
                    PageLayout.ApiBaseUrl, "api/inventory/sales/catalog");
            }

            var importedNames = importedProducts.Select(product => product.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            _saleProductNames = catalog.ProductNames
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Where(name => !InventoryApi.IsOfflineInventoryMode || importedNames.Contains(name.Trim()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (InventoryApi.IsOfflineInventoryMode && _saleProductNames.Count == 0)
                _saleProductNames = importedProducts.Select(product => product.Name)
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            foreach (var (name, pricing) in catalog.StockPricing)
                _stockPricing[name.Trim()] = pricing;
            if (InventoryApi.IsOfflineInventoryMode)
            {
                foreach (var product in importedProducts)
                {
                    if (product.Price.HasValue && !_stockPricing.ContainsKey(product.Name))
                    {
                        _stockPricing[product.Name] = new InventorySalePricing
                        {
                            PcsSalesPrice = product.Price,
                        };
                    }
                }
            }
            foreach (var editor in _lineEditors)
            {
                editor.ProductAutocomplete.SetSuggestions(_saleProductNames);
                RefreshSaleLine(editor, true);
            }
            _saleCatalogLoaded = _saleProductNames.Count > 0;
            if (!_saleCatalogLoaded)
                AddMessage("The product catalog returned no products. Sales cannot be saved until it is available.", true);
            if (missingOfflineCatalog)
                AddMessage("Offline sales are limited to products synced from the database; local catalog pricing is used where available.");
            if (!string.IsNullOrWhiteSpace(syncStatus))
                AddMessage(syncStatus);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            foreach (var editor in _lineEditors)
                editor.ProductAutocomplete.SetSuggestions([]);
            AddMessage(GetSalesOperationFailureMessage(exception, "load the product catalog"), true);
        }
    }

    private async Task LoadCustomerNamesAsync(EEE.Components.UI.AutocompleteEntry customerAutocomplete)
    {
        try
        {
            var customerNames = await InventoryApi.GetAsync<List<string>>(PageLayout.ApiBaseUrl, "api/inventory/customers");
            customerAutocomplete.SetSuggestions(customerNames);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(GetSalesOperationFailureMessage(exception, "load customer suggestions"), true);
        }
    }

    private SaleLineEditor AddSaleLine(VerticalStackLayout container, Label totalSales)
    {
        var productAutocomplete = new EEE.Components.UI.AutocompleteEntry("Product name");
        productAutocomplete.MinimumQueryLength = 1;
        productAutocomplete.SuggestionLabelSelector = GetSaleProductSuggestionLabel;
        productAutocomplete.SetSuggestions(_saleProductNames);
        var editor = new SaleLineEditor
        {
            Product = productAutocomplete.Input,
            ProductAutocomplete = productAutocomplete,
            CartonQuantity = NumberEntry("Qty"),
            PackQuantity = NumberEntry("Qty"),
            Quantity = NumberEntry("Pcs qty"),
            TotalPcs = CreateFormEntry("Total pcs", Keyboard.Numeric),
            Price = NumberEntry("Sales price"),
            Total = CreateFormEntry("Total price", Keyboard.Numeric)
        };
        editor.TotalPcs.IsReadOnly = true;
        editor.Total.IsReadOnly = true;
        editor.CartonQuantity.IsVisible = false;
        editor.PackQuantity.IsVisible = false;

        editor.Product.Unfocused += (_, _) => RefreshSaleLine(editor, true);
        editor.Product.TextChanged += (_, _) => RefreshSaleLine(editor, true);
        editor.Carton.CheckedChanged += (_, _) =>
        {
            editor.CartonQuantity.IsVisible = editor.Carton.IsChecked;
            RefreshSaleLine(editor, true);
        };
        editor.Pack.CheckedChanged += (_, _) =>
        {
            editor.PackQuantity.IsVisible = editor.Pack.IsChecked;
            RefreshSaleLine(editor, true);
        };
        editor.CartonQuantity.TextChanged += (_, _) => RefreshSaleLine(editor, false);
        editor.PackQuantity.TextChanged += (_, _) => RefreshSaleLine(editor, false);
        editor.Quantity.TextChanged += (_, _) => RefreshSaleLine(editor, false);
        editor.Price.TextChanged += (_, _) =>
        {
            if (!editor.IsSettingPrice)
                editor.HasManualPrice = true;
            RefreshSaleLine(editor, false);
        };

        var row = CreateSalesTableRow();
        editor.Row = row;
        editor.SerialNumber = CreateLabel((_lineEditors.Count + 1).ToString(CultureInfo.InvariantCulture), 13);
        editor.SerialNumber.HorizontalTextAlignment = TextAlignment.Center;
        AddTableCell(row, editor.SerialNumber, 0);
        AddTableCell(row, editor.ProductAutocomplete, 1);
        AddTableCell(row, CreateQuantityToggleCell(editor.Carton, editor.CartonQuantity), 2);
        AddTableCell(row, CreateQuantityToggleCell(editor.Pack, editor.PackQuantity), 3);
        AddTableCell(row, editor.Quantity, 4);
        AddTableCell(row, editor.TotalPcs, 5);
        AddTableCell(row, editor.Price, 6);
        AddTableCell(row, editor.Total, 7);
        AddTableCell(row, CreateActionButton("Remove", () =>
        {
            container.Children.Remove(row);
            _lineEditors.Remove(editor);
            UpdateSaleRowNumbers();
            RefreshSaleTotal(totalSales);
        }), 8);
        var addButtonIndex = container.Children.IndexOf(_saleAddRowButton);
        if (addButtonIndex >= 0)
            container.Children.Insert(addButtonIndex, row);
        else
            container.Children.Add(row);
        _lineEditors.Add(editor);
        return editor;
    }

    private string GetSaleProductSuggestionLabel(string productName)
    {
        if (!_stockPricing.TryGetValue(productName.Trim(), out var pricing))
            return productName;

        static string FormatPrice(double? price) =>
            price.HasValue ? $"₦{price.Value:N0}" : "-";

        var retail = pricing.PcsSalesPrice ?? pricing.PackSalesPrice ?? pricing.CartonSalesPrice;
        return $"(Retail {FormatPrice(retail)}) {productName}";
    }

    private static View CreateSalesTableHeader()
    {
        var header = CreateSalesTableRow();
        var labels = new[] { "S/N", "Product name", "Carton", "Pack", "Pcs Qty", "Total Pcs", "Sales Price", "Total Price", "Action" };
        for (var index = 0; index < labels.Length; index++)
        {
            var label = CreateLabel(labels[index], 12, true);
            label.HorizontalTextAlignment = TextAlignment.Center;
            AddTableCell(header, label, index, true);
        }
        return header;
    }

    private static double GetTableBodyMaxHeight()
    {
        var windowHeight = Application.Current?.Windows.FirstOrDefault()?.Height ?? 0;
        return Math.Max(240, (windowHeight > 0 ? windowHeight : 800) * 0.65);
    }

    private static Grid CreateSalesTableRow()
    {
        var grid = new Grid
        {
            WidthRequest = SalesTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto)],
            ColumnDefinitions =
            [
                new ColumnDefinition(55),
                new ColumnDefinition(310),
                new ColumnDefinition(105),
                new ColumnDefinition(105),
                new ColumnDefinition(115),
                new ColumnDefinition(115),
                new ColumnDefinition(145),
                new ColumnDefinition(145),
                new ColumnDefinition(80)
            ],
            ColumnSpacing = 0
        };
        SetThemeColor(grid, Grid.BackgroundColorProperty, "ThemeMutedLight", "ThemeMutedDark");
        return grid;
    }

    private static void AddTableCell(Grid row, View content, int column, bool isHeader = false)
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

    private static View CreateQuantityToggleCell(CheckBox checkBox, Entry quantity)
    {
        var layout = new VerticalStackLayout
        {
            Spacing = 2,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Children = { checkBox, quantity }
        };
        return layout;
    }

    private void RefreshSaleLine(SaleLineEditor editor, bool updateCatalogPrice)
    {
        var productName = editor.Product.Text?.Trim() ?? string.Empty;
        var productChanged = !string.Equals(productName, editor.LastProductName, StringComparison.OrdinalIgnoreCase);
        if (productChanged)
        {
            editor.LastProductName = productName;
            editor.HasManualPrice = false;
            SetSalePrice(editor, null);
        }

        _stockPricing.TryGetValue(productName, out var pricing);
        editor.PacksPerCarton = Math.Max(1, pricing?.PacksPerCarton ?? 1);
        editor.PcsCount = Math.Max(1, pricing?.PcsCount ?? 1);
        var cartonQuantity = editor.Carton.IsChecked ? ParseNumber(editor.CartonQuantity.Text) : 0;
        var packQuantity = editor.Pack.IsChecked ? ParseNumber(editor.PackQuantity.Text) : 0;
        var piecesQuantity = ParseNumber(editor.Quantity.Text);
        var totalPieces = cartonQuantity * editor.PacksPerCarton * editor.PcsCount
            + packQuantity * editor.PcsCount
            + piecesQuantity;
        editor.TotalPcs.Text = totalPieces > 0
            ? totalPieces.ToString("0.##", CultureInfo.InvariantCulture)
            : string.Empty;

        if (pricing is not null && updateCatalogPrice && !editor.HasManualPrice)
        {
            var unitPrice = editor.Carton.IsChecked
                ? pricing.CartonSalesPrice
                : editor.Pack.IsChecked
                    ? pricing.PackSalesPrice
                    : pricing.PcsSalesPrice;
            if (unitPrice.HasValue)
                SetSalePrice(editor, unitPrice.Value);
        }

        var price = ParseNumber(editor.Price.Text);
        var total = editor.Carton.IsChecked
            ? cartonQuantity * price + packQuantity * price / editor.PacksPerCarton
                + piecesQuantity * price / (editor.PacksPerCarton * editor.PcsCount)
            : editor.Pack.IsChecked
                ? cartonQuantity * editor.PacksPerCarton * price + packQuantity * price
                    + piecesQuantity * price / editor.PcsCount
                : totalPieces * price;
        editor.Total.Text = total > 0 ? total.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;
        if (_lineEditors.Contains(editor))
            RefreshSaleTotalFromEditor(editor);
    }

    private void RefreshSaleTotalFromEditor(SaleLineEditor editor)
    {
        var totalSales = _lineEditors.FirstOrDefault()?.TotalSalesLabel;
        if (totalSales is not null)
            RefreshSaleTotal(totalSales);
    }

    private void RefreshSaleTotal(Label totalSales)
    {
        var total = _lineEditors.Sum(editor => ParseNumber(editor.Total.Text));
        totalSales.Text = $"Total sales: ₦{total:N2}";
        foreach (var editor in _lineEditors)
            editor.TotalSalesLabel = totalSales;
    }

    private static void SetSalePrice(SaleLineEditor editor, double? price)
    {
        editor.IsSettingPrice = true;
        editor.Price.Text = price?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        editor.IsSettingPrice = false;
    }

    private void UpdateSaleRowNumbers()
    {
        for (var index = 0; index < _lineEditors.Count; index++)
            _lineEditors[index].SerialNumber.Text = (index + 1).ToString(CultureInfo.InvariantCulture);
    }

    private static void AddFormField(Grid grid, string label, View field, int column)
    {
        grid.Add(CreateLabel(label, 12, true), column);
        grid.Add(field, column, 1);
    }

    private static Entry CreateFormEntry(string placeholder, Keyboard keyboard)
    {
        var entry = new Entry
        {
            Placeholder = placeholder,
            Keyboard = keyboard,
            HeightRequest = 42
        };
        SetThemeColor(entry, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        SetThemeColor(entry, Entry.PlaceholderColorProperty, "ThemeMutedForegroundLight", "ThemeMutedForegroundDark");
        SetThemeColor(entry, Entry.BackgroundColorProperty, "ThemeBackgroundLight", "ThemeBackgroundDark");
        return entry;
    }

    private static BoxView CreateDivider()
    {
        var divider = new BoxView { HeightRequest = 1 };
        SetThemeColor(divider, BoxView.ColorProperty, "ThemeBorderLight", "ThemeBorderDark");
        return divider;
    }

    private static void AddNavigationButton(HorizontalStackLayout links, string text, Func<Task> onClick, bool selected = false)
    {
        var button = CreateButton(text, onClick);
        button.Style = (Style)Application.Current!.Resources[selected ? "ThemeButtonPrimary" : "ThemeButtonOutline"];
        button.FontSize = 13;
        button.Padding = new Thickness(12, 6);
        button.MinimumHeightRequest = 38;
        button.HeightRequest = 38;
        links.Children.Add(button);
    }

#if INVENTORY_LOCAL_DB
    private Button CreateSyncNavigationButton()
    {
        var button = CreateButton("Open database sync", async () => await PageLayout.NavigateToAsync("/sync"));
        button.Style = (Style)Application.Current!.Resources["ThemeButtonOutline"];
        button.CornerRadius = 4;
        return button;
    }
#endif

    private async Task SaveSaleAsync(string? editId, string? customerName, string payment, string? cashText, string? posText, string? changeText)
    {
        if (!_saleCatalogLoaded || _saleProductNames.Count == 0)
        {
            AddMessage("The database product catalog is unavailable. Reload the product list before saving a sale.", true);
            return;
        }

        var rows = _lineEditors
            .Select((editor, index) => new
            {
                sn = index + 1,
                productName = _saleProductNames.FirstOrDefault(name =>
                    string.Equals(name, editor.Product.Text?.Trim(), StringComparison.OrdinalIgnoreCase))
                    ?? editor.Product.Text?.Trim()
                    ?? string.Empty,
                carton = editor.Carton.IsChecked,
                cartonQty = editor.Carton.IsChecked ? ParseNumber(editor.CartonQuantity.Text) : 0,
                packsPerCarton = editor.Carton.IsChecked ? editor.PacksPerCarton : 0,
                pack = editor.Pack.IsChecked,
                packQty = editor.Pack.IsChecked ? ParseNumber(editor.PackQuantity.Text) : 0,
                pcsCount = editor.Carton.IsChecked || editor.Pack.IsChecked ? editor.PcsCount : 1,
                pcsQty = ParseNumber(editor.Quantity.Text),
                totalPcs = ParseNumber(editor.TotalPcs.Text),
                wholesale = false,
                salesPrice = ParseNumber(editor.Price.Text),
                total = ParseNumber(editor.Total.Text)
            })
            .Where(row => row.productName.Length > 0 && row.totalPcs > 0)
            .ToList();
        if (rows.Count == 0)
        {
            AddMessage("Enter at least one product and a quantity greater than zero.", true);
            return;
        }
        var unknownProducts = rows
            .Select(row => row.productName)
            .Where(name => !_saleProductNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (unknownProducts.Length > 0)
        {
            AddMessage($"Cannot sell products missing from the database: {string.Join(", ", unknownProducts)}", true);
            return;
        }
        if (rows.Any(row => row.salesPrice < 0))
        {
            AddMessage("Sales price cannot be negative.", true);
            return;
        }

        try
        {
            var section = new
            {
                staffId = CommerceSessionState.CurrentUser?.Id ?? string.Empty,
                staffName = CommerceSessionState.CurrentUser?.Name ?? AppEnvironment.DesktopStaffName,
                customerName = customerName?.Trim() ?? string.Empty,
                paymentMethod = payment,
                cashPaid = ParseNumber(cashText),
                posPayment = ParseNumber(posText),
                change = ParseNumber(changeText),
                rows
            };
            var date = _rangeTo.HasValue
                ? new Dictionary<string, string>
                {
                    ["from"] = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["to"] = _rangeTo.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                }
                : new Dictionary<string, string>
                {
                    ["date"] = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                };
            var request = new
            {
                staffId = CommerceSessionState.CurrentUser?.Id ?? string.Empty,
                staffName = CommerceSessionState.CurrentUser?.Name ?? AppEnvironment.DesktopStaffName,
                date,
                sections = new[] { section }
            };
            var isOffline = InventoryApi.IsOfflineInventoryMode;
            string? localSaleId = null;
            if (isOffline)
            {
                if (editId is not null)
                    throw new InvalidOperationException("Existing sales cannot be edited while offline.");
                localSaleId = await InventoryApi.QueueOfflineSaleAsync(request);
            }
            else
            {
                await InventoryApi.SyncPendingSalesAsync(PageLayout.ApiBaseUrl);
                var path = editId is null ? "api/inventory/sales" : $"api/inventory/sales/{Uri.EscapeDataString(editId)}";
                await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, editId is null ? HttpMethod.Post : HttpMethod.Put, path, request);
            }
            var destination = _rangeTo.HasValue
                ? $"/multisales/{_selectedDate:yyyy-MM-dd}_to_{_rangeTo.Value:yyyy-MM-dd}"
                : $"/multisales/daily?date={_selectedDate:yyyy-MM-dd}";
            var receiptRows = rows.Select(row => new ReceiptLine(
                row.productName,
                FormatReceiptQuantity(row.cartonQty, row.packQty, row.pcsQty, row.totalPcs),
                row.salesPrice,
                row.total)).ToList();
            _afterReceiptNavigation = destination;
            ShowReceiptPreview(
                localSaleId is null
                    ? $"HC-{DateTimeOffset.Now:yyyyMMddHHmmssfff}"
                    : $"FM-{localSaleId[^Math.Min(8, localSaleId.Length)..].ToUpperInvariant()}",
                customerName?.Trim() ?? string.Empty,
                InventoryApi.DateText(_selectedDate),
                receiptRows,
                ParseNumber(cashText),
                ParseNumber(posText),
                ParseNumber(changeText),
                receiptRows.Sum(row => row.Total));
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(GetSalesOperationFailureMessage(exception, "save the sale"), true);
        }
    }

    private async void OnPrintReceiptClicked(object? sender, EventArgs args)
    {
        try
        {
            await ReceiptPreview.EvaluateJavaScriptAsync("window.print()");
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            ReceiptPrintStatus.Text = $"The system print dialog could not be opened: {exception.Message}";
            ReceiptPrintStatus.IsVisible = true;
        }
    }

    private async void OnReceiptDoneClicked(object? sender, EventArgs args)
    {
        ReceiptDialog.IsOpen = false;
        await FinishReceiptFlowAsync();
    }

    private async Task FinishReceiptFlowAsync()
    {
        var destination = _afterReceiptNavigation;
        _afterReceiptNavigation = null;
        if (!string.IsNullOrWhiteSpace(destination))
            await NavigateWithinSalesAsync(destination);
    }

    private void ShowReceiptPreview(
        string receiptNumber,
        string customerName,
        string date,
        IReadOnlyList<ReceiptLine> rows,
        double cashPaid,
        double posPayment,
        double change,
        double total)
    {
        ReceiptPrintButton.IsEnabled = false;
        ReceiptPreview.Source = new HtmlWebViewSource
        {
            BaseUrl = AppEnvironment.Origin,
            Html = BuildReceiptHtml(receiptNumber, customerName, date, rows, cashPaid, posPayment, change, total)
        };
        ReceiptPrintStatus.Text = string.Empty;
        ReceiptPrintStatus.IsVisible = false;
        ReceiptDialog.IsOpen = true;
    }

    private void ShowReceiptPreview(InventorySaleRecord sale)
    {
        var sourceRows = sale.Sales.Count > 0 ? sale.Sales : sale.Rows;
        var rows = sourceRows.Select(row => new ReceiptLine(
            row.ProductName,
            FormatReceiptQuantity(
                row.CartonQty.GetValueOrDefault(),
                row.PackQty.GetValueOrDefault(),
                row.PcsQty ?? row.Qty ?? 0,
                row.TotalPcs.GetValueOrDefault()),
            row.SalesPrice ?? row.Price ?? 0,
            row.Total ?? row.Amount ?? 0)).ToList();
        var suffix = sale.Id.Length > 8 ? sale.Id[^8..] : sale.Id;
        var receiptNumber = string.IsNullOrWhiteSpace(suffix)
            ? $"HC-{DateTimeOffset.Now:yyyyMMddHHmmssfff}"
            : $"HC-{suffix.ToUpperInvariant()}";

        _afterReceiptNavigation = null;
        ShowReceiptPreview(
            receiptNumber,
            sale.CustomerName,
            GetReceiptDate(sale),
            rows,
            sale.CashPaid.GetValueOrDefault(),
            sale.PosPayment.GetValueOrDefault(),
            sale.Change.GetValueOrDefault(),
            sale.Total ?? rows.Sum(row => row.Total));
    }

    private static string GetReceiptDate(InventorySaleRecord sale)
    {
        if (sale.Date.HasValue || !sale.RangeFrom.HasValue || !sale.RangeTo.HasValue || sale.RangeFrom == sale.RangeTo)
            return InventoryApi.DateText(sale.Date ?? sale.RangeFrom);
        return $"{InventoryApi.DateText(sale.RangeFrom)} – {InventoryApi.DateText(sale.RangeTo)}";
    }

    private static string FormatReceiptQuantity(double cartonQty, double packQty, double pcsQty, double totalPcs)
    {
        var parts = new List<string>(3);
        AddQuantity(parts, cartonQty, "carton");
        AddQuantity(parts, packQty, "pack");
        AddQuantity(parts, pcsQty, "piece");
        return parts.Count > 0 ? string.Join(" + ", parts) : $"{totalPcs:0.##} pieces";
    }

    private static void AddQuantity(List<string> parts, double quantity, string unit)
    {
        if (quantity > 0)
            parts.Add($"{quantity:0.##} {unit}{(quantity == 1 ? string.Empty : "s")}");
    }

    private static string BuildReceiptHtml(
        string receiptNumber,
        string customerName,
        string date,
        IReadOnlyList<ReceiptLine> rows,
        double cashPaid,
        double posPayment,
        double change,
        double total)
    {
        static string Encode(string value) => System.Net.WebUtility.HtmlEncode(value);
        static string Money(double value) => $"₦{value.ToString("N2", CultureInfo.GetCultureInfo("en-NG"))}";
        var displayCustomer = Encode(string.IsNullOrWhiteSpace(customerName) ? "Walk-in customer" : customerName);
        var received = Math.Max(0, cashPaid + posPayment - change);
        var balance = Math.Max(0, total - received);
        var rowMarkup = new StringBuilder();
        foreach (var row in rows)
        {
            rowMarkup.Append("<tr><td><span class=\"product\">")
                .Append(Encode(row.ProductName))
                .Append("</span><span class=\"qty\">")
                .Append(Encode(row.Quantity))
                .Append("</span></td><td>")
                .Append(Money(row.UnitPrice))
                .Append("</td><td>")
                .Append(Money(row.Total))
                .Append("</td></tr>");
        }

        return $$$"""
                <!doctype html>
                <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
                <title>{{{Encode(AppEnvironment.Name)}}} receipt - {{{displayCustomer}}}</title>
                <style>
                *{box-sizing:border-box}body{margin:0;background:{{{TailwindScale.ThemeHex("ThemeMutedLight")}}};color:{{{TailwindScale.ThemeHex("ThemeForegroundLight")}}};font:13px/1.45 Arial,Helvetica,sans-serif}
                .receipt{width:80mm;max-width:100%;margin:10px auto;padding:4mm;background:{{{TailwindScale.ThemeHex("ThemeSurfaceLight")}}};border:1px solid {{{TailwindScale.ThemeHex("ThemeBorderLight")}}};box-shadow:0 8px 20px {{{TailwindScale.ThemeHex("ThemeShadowLight")}}}}
                .brand{text-align:center;padding-bottom:6px;border-bottom:1px dashed {{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}}}.brand-logo{display:block;width:42mm;max-width:100%;height:auto;margin:0 auto 3px}.brand p{margin:1px 0;color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};font-size:8px;line-height:1.25}.brand .tagline{font-size:8px;letter-spacing:1px;text-transform:uppercase}.brand a{color:{{{TailwindScale.ThemeHex("ThemePrimaryLight")}}};text-decoration:none}
                .meta{display:grid;grid-template-columns:1fr 1fr;gap:5px;margin:7px 0;font-size:10px}.meta div:last-child{text-align:right}.muted{color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}}}.meta strong{display:block;color:{{{TailwindScale.ThemeHex("ThemeForegroundLight")}}};font-size:10px}
                .customer{margin:6px 0 7px;padding:5px 7px;border-radius:6px;background:{{{TailwindScale.ThemeHex("ThemeFeatureTileLight")}}};font-size:10px}.customer strong{display:block;margin-top:1px;font-size:11px}
                table{width:100%;border-collapse:collapse;font-size:9px}th{padding:3px 2px;border-bottom:1px solid {{{TailwindScale.ThemeHex("ThemeBorderLight")}}};color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};text-align:left;font-size:8px;text-transform:uppercase;letter-spacing:.3px}td{padding:4px 2px;border-bottom:1px solid {{{TailwindScale.ThemeHex("ThemeBorderLight")}}};vertical-align:top}th:last-child,td:last-child{text-align:right;white-space:nowrap}.product{font-weight:700;color:{{{TailwindScale.ThemeHex("ThemeForegroundLight")}}}}.qty{display:block;margin-top:1px;color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};font-size:8px}.totals{margin:6px 0 0;font-size:9px;display:grid;grid-template-columns:1fr 1fr;column-gap:10px;row-gap:1px}.totals div{display:flex;justify-content:space-between;gap:5px;padding:1px 0}.totals .grand{grid-column:1/-1;margin-top:2px;padding-top:4px;border-top:1px solid {{{TailwindScale.ThemeHex("ThemeBorderLight")}}};color:{{{TailwindScale.ThemeHex("ThemePrimaryLight")}}};font-size:12px;font-weight:800}.thanks{margin-top:8px;padding-top:6px;border-top:1px dashed {{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};text-align:center;color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};font-size:8px}.thanks strong{display:block;margin-bottom:1px;color:{{{TailwindScale.ThemeHex("ThemePrimaryLight")}}};font-size:10px}
                @page{size:80mm auto;margin:0}@media print{html,body{background:{{{TailwindScale.ThemeHex("ThemeBackgroundLight")}}};width:80mm;height:auto;min-height:0;margin:0;padding:0;-webkit-print-color-adjust:exact;print-color-adjust:exact}.receipt{width:80mm;max-width:100%;height:auto;min-height:0;margin:0 auto;padding:2mm;border:0;box-shadow:none;overflow:visible}}
                </style></head><body><article class="receipt">
                <header class="brand"><img class="brand-logo" src="{{{Encode(AppEnvironment.LogoUrl)}}}" alt="{{{Encode(AppEnvironment.Name)}}}"><p class="tagline">Pharmacy · Sales receipt</p><p>{{{Encode(AppEnvironment.PharmacyAddress)}}}</p><p>Tel: {{{Encode(AppEnvironment.SupportPhoneDisplay)}}} · {{{Encode(AppEnvironment.SecondarySupportPhoneDisplay)}}}</p><p><a href="{{{Encode(AppEnvironment.Url)}}}">{{{Encode(AppEnvironment.DisplayDomain)}}}</a></p></header>
                <section class="meta"><div><span class="muted">Receipt</span><strong>{{{Encode(receiptNumber)}}}</strong></div><div><span class="muted">Date</span><strong>{{{Encode(date)}}}</strong></div></section>
                <div class="customer"><span class="muted">Customer</span><strong>{{{displayCustomer}}}</strong></div>
                <table><thead><tr><th>Item</th><th>Price</th><th>Amount</th></tr></thead><tbody>{{{rowMarkup}}}</tbody></table>
                <section class="totals"><div><span>Cash</span><span>{{{Money(cashPaid)}}}</span></div><div><span>POS / transfer</span><span>{{{Money(posPayment)}}}</span></div><div><span>Change</span><span>{{{Money(change)}}}</span></div><div><span>Balance due</span><span>{{{Money(balance)}}}</span></div><div class="grand"><span>Total</span><span>{{{Money(total)}}}</span></div></section>
                <footer class="thanks"><strong>Thank you for patronizing us!</strong>We appreciate your trust in {{{Encode(AppEnvironment.Name)}}}. Please keep this receipt for your records.</footer>
                </article></body></html>
            """;
    }

    private async Task RenderHistoryAsync(string mode)
    {
        var from = string.Empty;
        var to = string.Empty;
        if (mode == "daily")
        {
            if (!string.IsNullOrWhiteSpace(_queryFrom) && !string.IsNullOrWhiteSpace(_queryTo))
            {
                from = _queryFrom;
                to = _queryTo;
                var rangeInputs = CreateDateRangeInputs(from, to);
                Workspace.Children.Add(rangeInputs.View);
                Workspace.Children.Add(CreateButton("Apply date range", async () =>
                    await NavigateWithinSalesAsync($"/multisales/daily?from={rangeInputs.From.Date:yyyy-MM-dd}&to={rangeInputs.To.Date:yyyy-MM-dd}")));
            }
            else
            {
                from = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                to = from;
                var datePicker = new DatePicker { Date = _selectedDate };
                datePicker.DateSelected += async (_, args) =>
                {
                    _selectedDate = args.NewDate.GetValueOrDefault().Date;
                    await NavigateWithinSalesAsync($"/multisales/daily?date={_selectedDate:yyyy-MM-dd}");
                };
                Workspace.Children.Add(datePicker);
            }
        }
        else if (_path != "all")
        {
            var dateParts = _path.Split("_to_", StringSplitOptions.None);
            from = dateParts[0];
            to = dateParts.Length > 1 ? dateParts[1] : from;
        }

        if (mode == "range")
        {
            var rangeInputs = CreateDateRangeInputs(from, to);
            Workspace.Children.Add(rangeInputs.View);
            Workspace.Children.Add(CreateButton("Apply date range", async () =>
            {
                var start = rangeInputs.From.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var end = rangeInputs.To.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                await NavigateWithinSalesAsync($"/multisales/{start}_to_{end}");
            }));
        }

        var query = string.IsNullOrWhiteSpace(from) ? string.Empty : $"?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
        var loading = AddSkeletonCards(4);
        var sales = await InventoryApi.GetAsync<List<InventorySaleRecord>>(PageLayout.ApiBaseUrl, $"api/inventory/sales{query}");
        foreach (var skeleton in loading)
            Workspace.Children.Remove(skeleton);
        var total = sales.Sum(sale => sale.Total ?? sale.Rows.Sum(row => row.Amount ?? row.Total ?? 0));
        Workspace.Children.Add(CreateLabel($"{sales.Count} transactions · Total {InventoryApi.MoneyText(total)}", 16, true));
        if (sales.Count == 0)
        {
            AddMessage("No sales found for this date range.");
            return;
        }

        foreach (var sale in sales)
        {
            var detail = new VerticalStackLayout { Spacing = TailwindScale.Space(1) };
            detail.Children.Add(CreateLabel((sale.CustomerName.Length == 0 ? "Sale" : sale.CustomerName), 17, true));
            detail.Children.Add(CreateLabel($"{InventoryApi.DateText(sale.Date ?? sale.RangeFrom)} · {sale.Rows.Count} products · {InventoryApi.MoneyText(sale.Total)}"));
            detail.Children.Add(CreateLabel($"Payment: {(string.IsNullOrWhiteSpace(sale.PaymentMethod) ? "—" : sale.PaymentMethod)} · Staff: {(string.IsNullOrWhiteSpace(sale.StaffName) ? "—" : sale.StaffName)}"));
            Workspace.Children.Add(CreateCard(detail));
            Workspace.Children.Add(CreateButton("Print receipt", () =>
            {
                ShowReceiptPreview(sale);
                return Task.CompletedTask;
            }));
            Workspace.Children.Add(CreateButton("View sale", async () => await NavigateWithinSalesAsync($"/multisales/view/{Uri.EscapeDataString(sale.Id)}")));
        }
    }

    private async Task RenderSaleDetailAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            AddMessage("A sale ID is required.", true);
            return;
        }
        var loading = AddSkeletonCards(3);
        var sale = await InventoryApi.GetAsync<InventorySaleRecord>(PageLayout.ApiBaseUrl, $"api/inventory/sales/{Uri.EscapeDataString(id)}");
        foreach (var skeleton in loading)
            Workspace.Children.Remove(skeleton);
        var date = sale.Date ?? sale.RangeFrom;
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1.5),
            Children =
            {
                CreateLabel($"Date: {InventoryApi.DateText(date)}"),
                CreateLabel($"Customer: {(string.IsNullOrWhiteSpace(sale.CustomerName) ? sale.Sales.FirstOrDefault()?.CustomerName : sale.CustomerName)}"),
                CreateLabel($"Staff: {sale.StaffName}"),
                CreateLabel($"Payment: {sale.PaymentMethod}"),
                CreateLabel($"Cash: {InventoryApi.MoneyText(sale.CashPaid)} · POS: {InventoryApi.MoneyText(sale.PosPayment)}"),
                CreateLabel($"Change: {InventoryApi.MoneyText(sale.Change)} · Total: {InventoryApi.MoneyText(sale.Total)}", 16, true)
            }
        }));
        foreach (var row in sale.Sales)
            Workspace.Children.Add(CreateCard(new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    CreateLabel(row.ProductName, 16, true),
                    CreateLabel($"{row.TotalPcs ?? row.Qty ?? 0:N0} pcs × {InventoryApi.MoneyText(row.SalesPrice ?? row.Price)} = {InventoryApi.MoneyText(row.Total)}")
                }
            }));
        if (string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase))
            Workspace.Children.Add(CreateButton("Edit sale", async () => await NavigateWithinSalesAsync($"/multisales?edit={Uri.EscapeDataString(sale.Id)}")));
    }

    private async Task RenderUnstockedAsync()
    {
        var loading = AddSkeletonCards(4);
        var report = await InventoryApi.GetAsync<InventoryUnstockedReport>(PageLayout.ApiBaseUrl, "api/inventory/products/unstocked-sales");
        foreach (var skeleton in loading)
            Workspace.Children.Remove(skeleton);
        Workspace.Children.Add(CreateLabel($"{report.Rows.Count} unstocked sale rows · {report.LossRows.Count} loss rows", 16, true));
        foreach (var row in report.Rows)
        {
            Workspace.Children.Add(CreateCard(new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    CreateLabel(row.ProductName, 16, true),
                    CreateLabel($"{InventoryApi.DateText(row.Date)} · Qty {row.Quantity.GetValueOrDefault():N0} · {InventoryApi.MoneyText(row.Amount)}")
                }
            }));
        }
        if (report.Rows.Count == 0)
            AddMessage("No unstocked sales were found.");
    }

    private void AddHeading(string title, string subtitle)
    {
        WorkspaceTitle.Text = title;
        WorkspaceSubtitle.Text = subtitle;
    }

    private void AddMessage(string text, bool isError = false) =>
        Workspace.Children.Add(CreateLabel(text, 14, false, isError));

    private List<View> AddSkeletonCards(int count)
    {
        var cards = new List<View>(count);
        for (var i = 0; i < count; i++)
        {
            var card = new Border
            {
                StrokeThickness = 1,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                Padding = TailwindScale.Space(4),
                Content = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 20, WidthRequest = 190 },
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 14, HorizontalOptions = LayoutOptions.Fill },
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 14, WidthRequest = 240 }
                    }
                }
            };
            SetThemeColor(card, Border.BackgroundColorProperty, "ThemeSurfaceLight", "ThemeSurfaceDark");
            var stroke = new SolidColorBrush();
            stroke.SetAppThemeColor(SolidColorBrush.ColorProperty,
                (Color)Application.Current!.Resources["ThemeBorderLight"],
                (Color)Application.Current.Resources["ThemeBorderDark"]);
            card.Stroke = stroke;
            Workspace.Children.Add(card);
            cards.Add(card);
        }
        return cards;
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

    private static Entry NumberEntry(string placeholder) => CreateFormEntry(placeholder, Keyboard.Numeric);

    private static Button CreateButton(string text, Func<Task> onClick)
    {
        var button = new Button { Text = text };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }

    private static Button CreateActionButton(string text, Action onClick)
    {
        var button = new Button
        {
            Text = text,
            FontSize = 12,
            Padding = new Thickness(8, 4),
            MinimumHeightRequest = 34,
            Style = (Style)Application.Current!.Resources["ThemeButtonOutline"]
        };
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

    private static Color ThemeColor(string lightKey, string darkKey, Color fallback) =>
        TailwindScale.ThemeColor(lightKey, darkKey, fallback);

    private static (View View, DatePicker From, DatePicker To) CreateDateRangeInputs(string from, string to)
    {
        var start = ParseDate(from) ?? DateTime.Today.AddDays(-7);
        var end = ParseDate(to) ?? DateTime.Today;
        var fromPicker = new DatePicker { Date = start };
        var toPicker = new DatePicker { Date = end };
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

    private static DateTime? ParseDate(string? value) =>
        DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date.Date : null;

    private static double ParseNumber(string? value) =>
        double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : 0;

    private static string? GetQueryValue(IDictionary<string, object> query, string key) =>
        query.TryGetValue(key, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;

    private sealed class SaleLineEditor
    {
        public Entry Product { get; init; } = new();
        public EEE.Components.UI.AutocompleteEntry ProductAutocomplete { get; init; } = new("Product name");
        public CheckBox Carton { get; } = new() { HorizontalOptions = LayoutOptions.Center };
        public Entry CartonQuantity { get; init; } = new();
        public CheckBox Pack { get; } = new() { HorizontalOptions = LayoutOptions.Center };
        public Entry PackQuantity { get; init; } = new();
        public Entry Quantity { get; init; } = new();
        public Entry TotalPcs { get; init; } = new();
        public Entry Price { get; init; } = new();
        public Entry Total { get; init; } = new();
        public Label SerialNumber { get; set; } = new();
        public Grid Row { get; set; } = new();
        public Label? TotalSalesLabel { get; set; }
        public string LastProductName { get; set; } = string.Empty;
        public double PacksPerCarton { get; set; } = 1;
        public double PcsCount { get; set; } = 1;
        public bool IsSettingPrice { get; set; }
        public bool HasManualPrice { get; set; }
    }

    private sealed record ReceiptLine(string ProductName, string Quantity, double UnitPrice, double Total);
}
