using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text;
using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class MultiSalesPage
{

    private async Task RenderSaleFormAsync(string? editId)
    {
        var datePicker = new DatePicker
        {
            Date = _selectedDate,
            MaximumDate = DateTime.Today.AddYears(2),
            BackgroundColor = Colors.Transparent,
            MaximumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize80", 320)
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
}
