using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage
{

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
                        new EEE.Components.UI.SkeletonPlaceholder { WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSpacing5_5", 22), HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSpacing5_5", 22) },
                        CreateLabel("Preparing stock purchase form…", 14)
                    }
                },
                supplierFields,
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 38, WidthRequest = 170 },
                CreateLabel("Products", 19, true),
                productRows,
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44), WidthRequest = 150 }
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

    private void OnStockRouteDataChanged(Uri? mutationUri)
    {
        if (!UtilityApi.MutationAffectsRoute(mutationUri, "stock"))
            return;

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
}
