using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using AppButton = EEE.Components.UI.Button;
using AppButtonSize = EEE.Components.UI.ButtonSize;
using AppButtonVariant = EEE.Components.UI.ButtonVariant;
using AutocompleteEntry = EEE.Components.UI.AutocompleteEntry;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage
{
    private readonly Dictionary<string, List<string>> _individualStockBarcodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _individualStockProductIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IndividualStockDraft> _individualStockDrafts = [];
    private readonly List<InventoryProductAvailability> _individualStockAvailability = [];
    private readonly List<InventoryShelf> _individualStockShelves = [];
    private string _activeStockMode = "individual";
    private IndividualStockDraft? _individualStockEntry;
    private IndividualStockDraft? _editingIndividualStockLine;
    private AutocompleteEntry? _individualStockSearch;
    private Entry? _individualStockCompany;
    private Entry? _individualStockRepresentative;
    private Entry? _individualStockAmountPaid;
    private Entry? _individualStockCostEntry;
    private Entry? _individualStockUnitCostEntry;
    private Entry? _individualStockPiecesPriceEntry;
    private Entry? _individualStockPackPriceEntry;
    private Entry? _individualStockCartonPriceEntry;
    private VerticalStackLayout? _individualStockSelectedHost;
    private VerticalStackLayout? _individualStockLinesHost;
    private Border? _individualStockOrderCard;
    private AppButton? _individualStockSaveButton;
    private Label? _individualStockTotalLabel;
    private Label? _individualStockBalanceLabel;
    private Label? _individualStockIncomingLabel;
    private bool _isUpdatingIndividualStockSearch;
    private bool _isSyncingIndividualStockEntries;
    private bool _isSavingIndividualStock;

    private Microsoft.Maui.Controls.Button CreateStockModeButton(string text, string mode)
    {
        var button = new Microsoft.Maui.Controls.Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[
                _activeStockMode == mode ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            HeightRequest = 38,
            MinimumWidthRequest = 112,
            CornerRadius = 6,
            HorizontalOptions = LayoutOptions.Start,
            AutomationId = mode,
            Margin = 0
        };
        button.Clicked += (_, _) =>
        {
            if (_activeStockMode == mode
                && string.IsNullOrWhiteSpace(_path)
                && string.IsNullOrWhiteSpace(_editId))
                return;

            var user = CommerceSessionState.CurrentUser;
            if (user is null
                || (!string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(user.Role, "staff", StringComparison.OrdinalIgnoreCase)))
            {
                _ = RenderAsync();
                return;
            }

            var previousMode = _activeStockMode;
            _activeStockMode = mode;
            _path = string.Empty;
            _editId = null;
            _rangeTo = null;
            UpdateStockModeButtonStyles();
            var renderVersion = ++_renderVersion;
            AccessLoading.IsVisible = false;
            Workspace.IsVisible = true;
            if (_stockModeContentReady)
                _stockModeViews[previousMode] = Workspace.Children.ToList();
            Workspace.Children.Clear();
            AddHeading(GetPageTitle(), $"Connected to the {AppEnvironment.Name} inventory service.");
            AddNavigation();
            if (_stockModeViews.TryGetValue(mode, out var cachedViews))
            {
                foreach (var view in cachedViews)
                    Workspace.Children.Add(view);
                _stockModeContentReady = true;
            }
            else
            {
                _stockModeContentReady = false;
                _ = RenderSelectedStockModeAsync(renderVersion);
            }
        };
        return button;
    }

    private void UpdateStockModeButtonStyles()
    {
        if (WorkspaceNavigation.Content is not ScrollView { Content: HorizontalStackLayout links })
            return;
        foreach (var button in links.Children.OfType<Microsoft.Maui.Controls.Button>())
        {
            var mode = button.AutomationId;
            if (mode is not ("individual" or "multi"))
                continue;
            button.Style = (Style)Application.Current!.Resources[
                _activeStockMode == mode ? "ThemeButtonOutline" : "ThemeButtonPrimary"];
        }
    }

    private Task RenderIndividualStockFormAsync(int renderVersion)
    {
        var companyAutocomplete = new AutocompleteEntry("Supplier company");
        _individualStockCompanyAutocomplete = companyAutocomplete;
        _individualStockCompany = companyAutocomplete.Input;
        companyAutocomplete.SetSuggestions(_stockCompanies.Select(company => company.CompanyName));
        var representative = new Entry { Placeholder = "Supplier representative" };
        _individualStockRepresentative = representative;
        var amountPaid = NumberEntry("Amount paid");
        _individualStockAmountPaid = amountPaid;
        foreach (var entry in new[] { _individualStockCompany, representative, amountPaid })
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
        companyAutocomplete.Input.TextChanged += (_, _) =>
        {
            var match = _stockCompanies.FirstOrDefault(item =>
                string.Equals(item.CompanyName, companyAutocomplete.Input.Text?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrWhiteSpace(representative.Text) && !string.IsNullOrWhiteSpace(match?.RepName))
                representative.Text = match.RepName;
        };
        amountPaid.TextChanged += (_, _) => UpdateIndividualStockTotals();

        var datePicker = new DatePicker { Date = _selectedDate, MaximumDate = DateTime.Today.AddYears(2) };
        SetThemeColor(datePicker, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        datePicker.DateSelected += (_, args) => _selectedDate = args.NewDate.GetValueOrDefault().Date;

        var supplierGrid = new EEE.Components.UI.TailwindGrid
        {
            Gap = TailwindScale.Space(3),
            RowGap = TailwindScale.Space(3),
            HorizontalOptions = LayoutOptions.Center
        };
        EEE.Components.UI.TailwindStyle.SetClasses(supplierGrid, "w-full max-w-3xl mx-auto grid-cols-1 md:grid-cols-2 gap-3");
        supplierGrid.Children.Add(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Supplier", 13, true), companyAutocomplete }
        });
        supplierGrid.Children.Add(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Representative", 13, true), representative }
        });

        var dateAndPayment = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = EEE.Components.UI.TailwindItems.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        dateAndPayment.Children.Add(new VerticalStackLayout
        {
            MinimumWidthRequest = 150,
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Purchase date", 13, true), datePicker }
        });
        dateAndPayment.Children.Add(new VerticalStackLayout
        {
            MinimumWidthRequest = 150,
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Amount paid", 13, true), amountPaid }
        });
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            Children = { CreateLabel("Purchase details", 17, true), supplierGrid, dateAndPayment }
        }));

        _individualStockSearch = new AutocompleteEntry("Type a database product name");
        _individualStockSearch.MinimumQueryLength = 1;
        _individualStockSearch.SetSuggestions(_stockProductNames);
        _individualStockSearch.SuggestionSelected += (_, productName) => SelectIndividualStockProduct(productName);
        _individualStockSearch.Input.TextChanged += (_, args) =>
        {
            if (_isUpdatingIndividualStockSearch || _individualStockEntry is null)
                return;
            if (!string.Equals(args.NewTextValue?.Trim(), _individualStockEntry.ProductName, StringComparison.OrdinalIgnoreCase))
            {
                _individualStockEntry = null;
                _editingIndividualStockLine = null;
                RenderIndividualStockSelectedCard();
            }
        };
        _individualStockSearch.WidthRequest = 300;
        _individualStockSearch.MinimumWidthRequest = 300;
        var searchRow = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Justify = EEE.Components.UI.TailwindJustify.Center,
            Items = EEE.Components.UI.TailwindItems.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        searchRow.Children.Add(_individualStockSearch);
        var scanButton = CreateIndividualStockButton("Scan barcode", OpenStockBarcodeDialogAsync, outline: true);
        scanButton.MinimumWidthRequest = 110;
        scanButton.HorizontalOptions = LayoutOptions.Start;
        searchRow.Children.Add(scanButton);
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                CreateLabel("Select product", 16, true),
                searchRow,
                CreateLabel("Only products in the shared database catalog can be added.", 12)
            }
        }));

        _individualStockSelectedHost = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(_individualStockSelectedHost);
        RenderIndividualStockSelectedCard();

        _individualStockLinesHost = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        _individualStockTotalLabel = CreateLabel("Total: ₦0", 16, true);
        _individualStockBalanceLabel = CreateLabel("Balance: ₦0");
        _individualStockSaveButton = CreateIndividualStockButton("Save purchase", SaveIndividualStockAsync);
        var paymentSummary = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = EEE.Components.UI.TailwindItems.Center,
            Children = { _individualStockTotalLabel, _individualStockBalanceLabel }
        };
        _individualStockTotalLabel.MinimumWidthRequest = 120;
        _individualStockBalanceLabel.MinimumWidthRequest = 150;
        _individualStockOrderCard = CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            Children =
            {
                CreateLabel("Products in this purchase", 18, true),
                _individualStockLinesHost,
                paymentSummary,
                _individualStockSaveButton
            }
        });
        Workspace.Children.Add(_individualStockOrderCard);
        RenderIndividualStockLines();
        UpdateIndividualStockTotals();
        _ = LoadIndividualStockReferenceDataInBackgroundAsync(renderVersion);
        return Task.CompletedTask;
    }

    private async Task LoadIndividualStockReferenceDataInBackgroundAsync(int renderVersion)
    {
        try
        {
            await LoadIndividualStockReferenceDataAsync(renderVersion);
            if (renderVersion != _renderVersion)
                return;
            _individualStockCompanyAutocomplete?.SetSuggestions(_stockCompanies.Select(company => company.CompanyName));
            _individualStockSearch?.SetSuggestions(_stockProductNames);
            if (_individualStockEntry is not null)
                RenderIndividualStockSelectedCard();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion == _renderVersion)
                AddMessage($"Stock products, pricing, or supplier suggestions could not be loaded: {exception.Message}", true);
        }
    }

    private async Task LoadIndividualStockReferenceDataAsync(int renderVersion)
    {
        var productsTask = InventoryApi.GetAsync<List<StockBarcodeProduct>>(
            PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true");
        var availabilityTask = InventoryApi.GetAsync<List<InventoryProductAvailability>>(
            PageLayout.ApiBaseUrl, "api/inventory/products/availability");
        var pricingTask = InventoryApi.GetAsync<List<InventoryStockPrice>>(
            PageLayout.ApiBaseUrl, "api/inventory/stock");
        var companiesTask = InventoryApi.GetAsync<List<InventoryCompany>>(
            PageLayout.ApiBaseUrl, "api/inventory/companies");
        var shelvesTask = InventoryApi.GetAsync<List<InventoryShelf>>(
            PageLayout.ApiBaseUrl, "api/inventory/shelves");
        await Task.WhenAll(productsTask, availabilityTask, pricingTask, companiesTask, shelvesTask);
        if (renderVersion != _renderVersion)
            return;

        var products = await productsTask;
        _individualStockProductIds.Clear();
        foreach (var product in products.Where(product =>
                     !string.IsNullOrWhiteSpace(product.Id) && !string.IsNullOrWhiteSpace(product.Name)))
            _individualStockProductIds[product.Name!.Trim()] = product.Id!;
        _stockProductNames = products
            .Select(product => product.Name?.Trim() ?? string.Empty)
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _individualStockAvailability.Clear();
        _individualStockAvailability.AddRange(await availabilityTask);
        _stockPricing.Clear();
        foreach (var pricing in await pricingTask)
            if (!string.IsNullOrWhiteSpace(pricing.ProductName))
                _stockPricing[pricing.ProductName.Trim()] = pricing;
        _stockCompanies = await companiesTask;
        _individualStockShelves.Clear();
        _individualStockShelves.AddRange(await shelvesTask);
        BuildIndividualStockBarcodeMap(products);
    }

    private void BuildIndividualStockBarcodeMap(IEnumerable<StockBarcodeProduct> products)
    {
        _individualStockBarcodes.Clear();
        foreach (var product in products)
        {
            var name = product.Name?.Trim() ?? string.Empty;
            var barcode = product.Barcode?.Trim();
            if (name.Length == 0 || string.IsNullOrWhiteSpace(barcode))
                continue;
            if (!_individualStockBarcodes.TryGetValue(barcode, out var names))
                _individualStockBarcodes[barcode] = names = [];
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                names.Add(name);
        }
    }

    private void SelectIndividualStockProduct(string productName)
    {
        var catalogName = _stockProductNames.FirstOrDefault(name =>
            string.Equals(name, productName, StringComparison.OrdinalIgnoreCase));
        if (catalogName is null)
            return;

        _editingIndividualStockLine = _individualStockDrafts.FirstOrDefault(line =>
            string.Equals(line.ProductName, catalogName, StringComparison.OrdinalIgnoreCase));
        _individualStockEntry = _editingIndividualStockLine?.Copy() ?? CreateIndividualStockDraft(catalogName);
        if (_individualStockSearch is not null)
        {
            _isUpdatingIndividualStockSearch = true;
            _individualStockSearch.Input.Text = string.Empty;
            _individualStockSearch.DismissOptions();
            _isUpdatingIndividualStockSearch = false;
        }
        RenderIndividualStockSelectedCard();
    }

    private IndividualStockDraft CreateIndividualStockDraft(string productName)
    {
        _stockPricing.TryGetValue(productName, out var pricing);
        var availability = FindIndividualStockAvailability(productName);
        return new IndividualStockDraft
        {
            ProductName = productName,
            PacksPerCarton = NumberText(pricing?.PacksPerCarton ?? availability?.PacksPerCarton),
            PiecesPerPack = NumberText(pricing?.PcsCount ?? availability?.PiecesPerPack),
            UnitCostPrice = NumberText(pricing?.PcsCostPrice),
            IsUnitCostManual = pricing?.PcsCostPrice is > 0,
            RetailPiecesPrice = NumberText(pricing?.PcsSalesPrice),
            RetailPackPrice = NumberText(pricing?.PackSalesPrice),
            RetailCartonPrice = NumberText(pricing?.CartonSalesPrice),
            WholesalePiecesPrice = NumberText(pricing?.WholesalePcsSalesPrice),
            WholesalePackPrice = NumberText(pricing?.WholesalePackSalesPrice),
            WholesaleCartonPrice = NumberText(pricing?.WholesaleCartonSalesPrice)
        };
    }

    private void RenderIndividualStockSelectedCard()
    {
        if (_individualStockSelectedHost is null)
            return;
        _individualStockSelectedHost.Children.Clear();
        var draft = _individualStockEntry;
        if (draft is null)
        {
            _individualStockCostEntry = null;
            _individualStockUnitCostEntry = null;
            _individualStockPiecesPriceEntry = null;
            _individualStockPackPriceEntry = null;
            _individualStockCartonPriceEntry = null;
            return;
        }

        var availability = FindIndividualStockAvailability(draft.ProductName);
        var onHand = availability?.AvailablePieces ?? availability?.AvailablePcs ?? 0;
        var priceModeToggle = CreateIndividualStockButton(draft.Wholesale ? "Wholesale" : "Retail", async () =>
        {
            draft.Wholesale = !draft.Wholesale;
            RenderIndividualStockSelectedCard();
            await Task.CompletedTask;
        });
        priceModeToggle.HorizontalOptions = LayoutOptions.Fill;
        SemanticProperties.SetDescription(
            priceModeToggle,
            $"Sales price mode: {(draft.Wholesale ? "wholesale" : "retail")}. Tap to switch.");

        var cartonToggle = CreateIndividualPackagingToggle(draft, isCarton: true);
        var packToggle = CreateIndividualPackagingToggle(draft, isCarton: false);
        var packagingOptions = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(4),
            Children = { cartonToggle, packToggle }
        };

        var costEntry = CreateIndividualStockEntry(
            "Total purchase cost (₦)", draft.CostPrice, Keyboard.Numeric, value =>
            {
                if (_isSyncingIndividualStockEntries)
                    return;
                draft.CostPrice = value;
                UpdateIndividualStockDerivedValues(draft, purchaseCostChanged: true);
            });
        var unitCostEntry = CreateIndividualStockEntry(
            "Unit cost (₦)", draft.UnitCostPrice, Keyboard.Numeric, value =>
            {
                if (_isSyncingIndividualStockEntries)
                    return;
                draft.UnitCostPrice = value;
                UpdateIndividualStockDerivedValues(draft, unitCostChanged: true);
            });
        _individualStockCostEntry = costEntry;
        _individualStockUnitCostEntry = unitCostEntry;

        var stockFields = CreateResponsiveStockInputGrid();
        stockFields.Children.Add(CreateIndividualStockEntry(
            "Loose pieces", draft.PiecesQty, Keyboard.Numeric, value =>
            {
                draft.PiecesQty = value;
                UpdateIndividualStockPreview(draft);
            }));
        stockFields.Children.Add(costEntry);
        stockFields.Children.Add(unitCostEntry);

        var salesPrices = CreateResponsiveStockInputGrid();
        salesPrices.Children.Add(priceModeToggle);
        var piecesPriceEntry = CreateIndividualStockEntry(
            draft.Wholesale ? "Wholesale piece price (₦)" : "Retail piece price (₦)",
            draft.Wholesale ? draft.WholesalePiecesPrice : draft.RetailPiecesPrice,
            Keyboard.Numeric, value =>
        {
            if (_isSyncingIndividualStockEntries)
                return;
            if (draft.Wholesale)
            {
                draft.WholesalePiecesPrice = value;
                draft.ManualWholesalePiecesPrice = true;
            }
            else
            {
                draft.RetailPiecesPrice = value;
                draft.ManualRetailPiecesPrice = true;
            }
        });
        _individualStockPiecesPriceEntry = piecesPriceEntry;
        salesPrices.Children.Add(piecesPriceEntry);
        var packPriceEntry = CreateIndividualStockEntry(
            draft.Wholesale ? "Wholesale pack price (₦)" : "Retail pack price (₦)",
            draft.Wholesale ? draft.WholesalePackPrice : draft.RetailPackPrice,
            Keyboard.Numeric, value =>
        {
            if (_isSyncingIndividualStockEntries)
                return;
            if (draft.Wholesale)
            {
                draft.WholesalePackPrice = value;
                draft.ManualWholesalePackPrice = true;
            }
            else
            {
                draft.RetailPackPrice = value;
                draft.ManualRetailPackPrice = true;
            }
        });
        _individualStockPackPriceEntry = packPriceEntry;
        salesPrices.Children.Add(packPriceEntry);
        var cartonPriceEntry = CreateIndividualStockEntry(
            draft.Wholesale ? "Wholesale carton price (₦)" : "Retail carton price (₦)",
            draft.Wholesale ? draft.WholesaleCartonPrice : draft.RetailCartonPrice,
            Keyboard.Numeric, value =>
        {
            if (_isSyncingIndividualStockEntries)
                return;
            if (draft.Wholesale)
            {
                draft.WholesaleCartonPrice = value;
                draft.ManualWholesaleCartonPrice = true;
            }
            else
            {
                draft.RetailCartonPrice = value;
                draft.ManualRetailCartonPrice = true;
            }
        });
        _individualStockCartonPriceEntry = cartonPriceEntry;
        salesPrices.Children.Add(cartonPriceEntry);

        var expiryEnabled = new CheckBox { IsChecked = draft.HasExpiry };
        var expiryDate = new DatePicker
        {
            Date = ParseDate(draft.Expiry) ?? DateTime.Today,
            IsEnabled = draft.HasExpiry
        };
        SetThemeColor(expiryDate, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        expiryEnabled.CheckedChanged += (_, args) =>
        {
            draft.HasExpiry = args.Value;
            expiryDate.IsEnabled = args.Value;
        };
        expiryDate.DateSelected += (_, args) =>
            draft.Expiry = args.NewDate.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var expiryToggle = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            VerticalOptions = LayoutOptions.Center,
            Children = { expiryEnabled, CreateLabel("Track expiry") }
        };
        var expiryFields = CreateResponsiveStockInputGrid();
        expiryFields.Children.Add(expiryToggle);
        expiryFields.Children.Add(expiryDate);

        var shelfNames = new List<string> { "Keep current shelf assignment" };
        shelfNames.AddRange(_individualStockShelves.Select(shelf => shelf.Name));
        var shelfPicker = new Picker
        {
            Title = "Shelf",
            ItemsSource = shelfNames,
            SelectedIndex = string.IsNullOrWhiteSpace(draft.ShelfId)
                ? 0
                : Math.Max(0, _individualStockShelves.FindIndex(shelf => shelf.Id == draft.ShelfId) + 1)
        };
        var shelfFields = CreateResponsiveStockInputGrid();
        shelfFields.Children.Add(shelfPicker);
        shelfPicker.SelectedIndexChanged += (_, _) =>
        {
            var index = shelfPicker.SelectedIndex - 1;
            draft.ShelfId = index >= 0 && index < _individualStockShelves.Count
                ? _individualStockShelves[index].Id
                : string.Empty;
        };

        _individualStockIncomingLabel = CreateLabel(
            $"Incoming quantity: {GetIndividualStockTotalPieces(draft):N0} pcs", 14, true);
        var addButton = CreateIndividualStockButton(
            _editingIndividualStockLine is null ? "Add product to purchase" : "Update product",
            AddIndividualStockLineAsync);
        var productHeader = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = TailwindScale.Space(2)
        };
        productHeader.Children.Add(CreateLabel(draft.ProductName, 20, true));
        var productImageButton = CreateProductImageButton(draft.ProductName);
        Grid.SetColumn(productImageButton, 1);
        productHeader.Children.Add(productImageButton);
        var nearestExpiry = availability?.ShortestExpiry ?? availability?.Expiry;
        var cardContent = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                productHeader,
                CreateLabel($"Current stock: {onHand:N0} pcs · Nearest expiry: {InventoryApi.DateText(nearestExpiry)}", 12),
                packagingOptions,
                CreateStockInputSection("Stock", stockFields),
                _individualStockIncomingLabel,
                CreateStockInputSection("Set sale", salesPrices),
                CreateStockInputSection("Expiry", expiryFields),
                CreateStockInputSection("Shelf", shelfFields),
                addButton
            }
        };
        _individualStockSelectedHost.Children.Add(CreateCard(cardContent));
        UpdateIndividualStockDerivedValues(draft);
    }

    private View CreateIndividualPackagingToggle(IndividualStockDraft draft, bool isCarton)
    {
        var toggle = new CheckBox
        {
            IsChecked = isCarton ? draft.CartonEnabled : draft.PackEnabled,
            VerticalOptions = LayoutOptions.Center
        };
        var label = CreateLabel(isCarton ? "Carton" : "Pack", 14, true);
        var edit = CreateIndividualStockButton("Edit", () =>
        {
            OpenIndividualPackagingDialog(draft, isCarton);
            return Task.CompletedTask;
        }, outline: true);
        edit.IsVisible = toggle.IsChecked;
        var toggleRow = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            VerticalOptions = LayoutOptions.Center,
            Children = { toggle, label, edit }
        };

        toggle.CheckedChanged += (_, args) =>
        {
            if (isCarton)
                draft.CartonEnabled = args.Value;
            else
                draft.PackEnabled = args.Value;
            draft.QuantityMode = draft.CartonEnabled || draft.PackEnabled
                ? "Packages (carton / pack / pcs)"
                : "Pieces";
            edit.IsVisible = args.Value;
            UpdateIndividualStockPreview(draft);
            if (args.Value)
                OpenIndividualPackagingDialog(draft, isCarton);
        };
        SemanticProperties.SetDescription(toggle, isCarton ? "Add cartons" : "Add packs");
        return toggleRow;
    }

    private void OpenIndividualPackagingDialog(IndividualStockDraft draft, bool isCarton)
    {
        ShowStockPackagingDialog(
            isCarton ? "Set carton quantities" : "Set pack quantities",
            isCarton,
            isCarton ? draft.CartonQty : draft.PackQty,
            draft.PacksPerCarton,
            draft.PiecesPerPack,
            (quantity, packsPerCarton, piecesPerPack) =>
            {
                if (isCarton)
                {
                    draft.CartonQty = quantity;
                    draft.PacksPerCarton = packsPerCarton;
                }
                else
                    draft.PackQty = quantity;
                draft.PiecesPerPack = piecesPerPack;
                draft.QuantityMode = draft.CartonEnabled || draft.PackEnabled
                    ? "Packages (carton / pack / pcs)"
                    : "Pieces";
                UpdateIndividualStockPreview(draft);
            });
    }

    private static EEE.Components.UI.TailwindGrid CreateResponsiveStockInputGrid() => new()
    {
        Columns = 2,
        MediumColumns = 3,
        LargeColumns = 4,
        Gap = TailwindScale.Space(2),
        RowGap = TailwindScale.Space(2),
        HorizontalOptions = LayoutOptions.Fill
    };

    private static VerticalStackLayout CreateStockInputSection(string title, View content)
    {
        var section = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        section.Children.Add(CreateLabel(title, 15, true));
        section.Children.Add(content);
        return section;
    }

    private Microsoft.Maui.Controls.Button CreateProductImageButton(string productName)
    {
        var button = new Microsoft.Maui.Controls.Button
        {
            Text = "📷",
            Style = (Style)Application.Current!.Resources["ThemeButtonOutline"],
            Padding = Thickness.Zero,
            FontSize = 18,
            CornerRadius = 6,
            MinimumWidthRequest = 44,
            WidthRequest = 44,
            HeightRequest = 44,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center
        };
        button.Clicked += async (_, _) =>
        {
            _individualStockProductIds.TryGetValue(productName, out var productId);
            if (AppShell.Current?.SharedLayout is not { } sharedLayout)
            {
                AddMessage("Product image options are unavailable right now.", true);
                return;
            }
            await sharedLayout.OpenProductImageManagerAsync(productId ?? string.Empty, productName);
        };
        SemanticProperties.SetDescription(button, $"Add an image to {productName}");
        return button;
    }

    private Entry CreateIndividualStockEntry(
        string placeholder,
        string value,
        Keyboard keyboard,
        Action<string> update)
    {
        var entry = new Entry
        {
            Placeholder = placeholder,
            Keyboard = keyboard,
            Text = value,
            MinimumWidthRequest = 120,
            BackgroundColor = Colors.Transparent
        };
        entry.HorizontalOptions = LayoutOptions.Fill;
        SetThemeColor(entry, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        entry.TextChanged += (_, args) => update(args.NewTextValue ?? string.Empty);
        return entry;
    }

    private async Task AddIndividualStockLineAsync()
    {
        var draft = _individualStockEntry;
        if (draft is null)
            return;
        if (!_stockProductNames.Contains(draft.ProductName, StringComparer.OrdinalIgnoreCase))
        {
            AddMessage("Select a product from the database suggestions.", true);
            return;
        }

        var cartons = draft.CartonEnabled ? ParseNumber(draft.CartonQty) : 0;
        var packs = draft.PackEnabled ? ParseNumber(draft.PackQty) : 0;
        var pieces = ParseNumber(draft.PiecesQty);
        var packsPerCarton = ParseNumber(draft.PacksPerCarton);
        var piecesPerPack = ParseNumber(draft.PiecesPerPack);
        if (new[] { cartons, packs, pieces }.Any(value => value < 0 || value != Math.Truncate(value)))
        {
            AddMessage("Stock quantities must be non-negative whole numbers.", true);
            return;
        }
        if ((cartons > 0 && (packsPerCarton <= 0 || piecesPerPack <= 0))
            || (packs > 0 && piecesPerPack <= 0))
        {
            AddMessage("Enter valid packs-per-carton and pieces-per-pack conversion values.", true);
            return;
        }
        if (new[] { packsPerCarton, piecesPerPack }.Any(value =>
                value < 0 || value != Math.Truncate(value)))
        {
            AddMessage("Packaging conversion values must be non-negative whole numbers.", true);
            return;
        }

        var totalPieces = GetIndividualStockTotalPieces(draft);
        if (totalPieces <= 0)
        {
            AddMessage("Enter a quantity greater than zero.", true);
            return;
        }
        var cost = ParseNumber(draft.CostPrice);
        if (cost <= 0)
        {
            AddMessage("Enter the total purchase cost for this product.", true);
            return;
        }
        var selectedPiecePrice = ParseNumber(draft.Wholesale ? draft.WholesalePiecesPrice : draft.RetailPiecesPrice);
        var selectedPackPrice = ParseNumber(draft.Wholesale ? draft.WholesalePackPrice : draft.RetailPackPrice);
        var selectedCartonPrice = ParseNumber(draft.Wholesale ? draft.WholesaleCartonPrice : draft.RetailCartonPrice);
        if ((pieces > 0 && selectedPiecePrice <= 0)
            || (packs > 0 && selectedPackPrice <= 0)
            || (cartons > 0 && selectedCartonPrice <= 0))
        {
            AddMessage($"Enter the applicable {(draft.Wholesale ? "wholesale" : "retail")} sales price for the quantity being added.", true);
            return;
        }
        if (draft.HasExpiry && string.IsNullOrWhiteSpace(draft.Expiry))
        {
            AddMessage("Choose an expiry date or turn off expiry tracking.", true);
            return;
        }

        if (_editingIndividualStockLine is not null)
        {
            var index = _individualStockDrafts.IndexOf(_editingIndividualStockLine);
            if (index >= 0)
                _individualStockDrafts[index] = draft.Copy();
            else
                _individualStockDrafts.Add(draft.Copy());
        }
        else
        {
            var existing = _individualStockDrafts.FindIndex(line =>
                string.Equals(line.ProductName, draft.ProductName, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
                _individualStockDrafts[existing] = draft.Copy();
            else
                _individualStockDrafts.Add(draft.Copy());
        }

        _individualStockEntry = null;
        _editingIndividualStockLine = null;
        if (_individualStockSearch is not null)
            _individualStockSearch.Input.Text = string.Empty;
        RenderIndividualStockSelectedCard();
        RenderIndividualStockLines();
        UpdateIndividualStockTotals();
        await Task.CompletedTask;
    }

    private void RenderIndividualStockLines()
    {
        if (_individualStockLinesHost is null)
            return;
        _individualStockLinesHost.Children.Clear();
        if (_individualStockOrderCard is not null)
            _individualStockOrderCard.IsVisible = _individualStockDrafts.Count > 0;
        if (_individualStockSaveButton is not null)
            _individualStockSaveButton.IsEnabled = _individualStockDrafts.Count > 0 && !_isSavingIndividualStock;

        for (var index = 0; index < _individualStockDrafts.Count; index++)
        {
            var line = _individualStockDrafts[index];
            var quantity = GetIndividualStockTotalPieces(line);
            var productName = CreateLabel($"{index + 1}. {line.ProductName}", 16, true);
            productName.GestureRecognizers.Add(new TapGestureRecognizer
            {
                Command = new Command(() =>
                {
                    _editingIndividualStockLine = line;
                    _individualStockEntry = line.Copy();
                    RenderIndividualStockSelectedCard();
                })
            });
            var actions = new FlexLayout
            {
                Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
                Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                Children =
                {
                    CreateIndividualStockButton("Edit", async () =>
                    {
                        _editingIndividualStockLine = line;
                        _individualStockEntry = line.Copy();
                        RenderIndividualStockSelectedCard();
                        await Task.CompletedTask;
                    }, outline: true),
                    CreateIndividualStockButton("Remove", async () =>
                    {
                        _individualStockDrafts.Remove(line);
                        if (ReferenceEquals(_editingIndividualStockLine, line))
                        {
                            _editingIndividualStockLine = null;
                            _individualStockEntry = null;
                            RenderIndividualStockSelectedCard();
                        }
                        RenderIndividualStockLines();
                        UpdateIndividualStockTotals();
                        await Task.CompletedTask;
                    }, outline: true)
                }
            };
            _individualStockLinesHost.Children.Add(CreateCard(new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    productName,
                    CreateLabel($"{quantity:N0} pcs · Cost {InventoryApi.MoneyText(ParseNumber(line.CostPrice))}"),
                    CreateLabel($"Expiry: {(line.HasExpiry ? line.Expiry : "Not specified")} · Shelf: {GetShelfName(line.ShelfId)}"),
                    actions
                }
            }));
        }
    }

    private void UpdateIndividualStockTotals()
    {
        if (_individualStockTotalLabel is null || _individualStockBalanceLabel is null)
            return;
        var total = _individualStockDrafts.Sum(line => ParseNumber(line.CostPrice));
        var paid = ParseNumber(_individualStockAmountPaid?.Text);
        _individualStockTotalLabel.Text = $"Total: {InventoryApi.MoneyText(total)}";
        _individualStockBalanceLabel.Text = paid >= total
            ? "Paid in full"
            : $"Balance: {InventoryApi.MoneyText(total - paid)}";
    }

    private async Task SaveIndividualStockAsync()
    {
        if (_isSavingIndividualStock || _individualStockDrafts.Count == 0)
            return;

        var rows = _individualStockDrafts.Select((line, index) =>
        {
            var cartons = line.CartonEnabled ? ParseNumber(line.CartonQty) : 0;
            var packs = line.PackEnabled ? ParseNumber(line.PackQty) : 0;
            var pieces = ParseNumber(line.PiecesQty);
            var packsPerCarton = ParseNumber(line.PacksPerCarton);
            var piecesPerPack = ParseNumber(line.PiecesPerPack);
            var totalPieces = cartons * packsPerCarton * piecesPerPack + packs * piecesPerPack + pieces;
            var cost = ParseNumber(line.CostPrice);
            var costPerPiece = totalPieces > 0 ? cost / totalPieces : 0;
            var savedPricing = _stockPricing.TryGetValue(line.ProductName, out var previous) ? previous : null;
            double? Price(string value, double? previousPrice, double factor) =>
                ParseNullableNumber(value) ?? previousPrice
                    ?? (costPerPiece > 0 ? costPerPiece * factor * 1.5 : null);
            return new
            {
                sn = index + 1,
                productName = line.ProductName,
                carton = line.CartonEnabled && cartons > 0,
                cartonQty = cartons,
                packsPerCarton,
                pack = line.PackEnabled && packs > 0,
                packQty = packs,
                pcsCount = piecesPerPack,
                pcsQty = pieces,
                totalPcs = totalPieces,
                costPrice = cost,
                pcsCostPrice = costPerPiece,
                packCostPrice = costPerPiece * piecesPerPack,
                cartonCostPrice = costPerPiece * packsPerCarton * piecesPerPack,
                retailPcsSalesPrice = Price(line.RetailPiecesPrice, savedPricing?.PcsSalesPrice, 1),
                wholesalePcsSalesPrice = Price(line.WholesalePiecesPrice, savedPricing?.WholesalePcsSalesPrice, 1),
                retailPackSalesPrice = Price(line.RetailPackPrice, savedPricing?.PackSalesPrice, Math.Max(1, piecesPerPack)),
                wholesalePackSalesPrice = Price(line.WholesalePackPrice, savedPricing?.WholesalePackSalesPrice, Math.Max(1, piecesPerPack)),
                retailCartonSalesPrice = Price(line.RetailCartonPrice, savedPricing?.CartonSalesPrice, Math.Max(1, packsPerCarton) * Math.Max(1, piecesPerPack)),
                wholesaleCartonSalesPrice = Price(line.WholesaleCartonPrice, savedPricing?.WholesaleCartonSalesPrice, Math.Max(1, packsPerCarton) * Math.Max(1, piecesPerPack)),
                wholesale = line.Wholesale,
                expiry = line.HasExpiry ? line.Expiry : string.Empty
            };
        }).ToArray();

        if (rows.Any(row => !_stockProductNames.Contains(row.productName, StringComparer.OrdinalIgnoreCase)))
        {
            AddMessage("Every purchase item must be selected from the database catalog.", true);
            return;
        }

        _isSavingIndividualStock = true;
        var purchaseSaved = false;
        if (_individualStockSaveButton is not null)
            _individualStockSaveButton.IsEnabled = false;
        try
        {
            await InventoryApi.SendAsync(
                PageLayout.ApiBaseUrl,
                HttpMethod.Post,
                "api/inventory/stock",
                new
                {
                    date = new { date = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                    companyName = _individualStockCompany?.Text?.Trim() ?? string.Empty,
                    repName = _individualStockRepresentative?.Text?.Trim() ?? string.Empty,
                    amountPaid = ParseNumber(_individualStockAmountPaid?.Text),
                    rows
                });

            purchaseSaved = true;
            var shelfFailure = await AssignIndividualStockShelvesAsync();
            var destination = $"/stock/{_selectedDate:yyyy-MM-dd}";
            if (shelfFailure is not null)
            {
                await DisplayAlertAsync(
                    "Purchase saved",
                    $"The stock purchase was saved, but shelf assignment failed: {shelfFailure}",
                    "OK");
            }
            try
            {
                await PageLayout.NavigateToAsync(destination);
            }
            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
            {
                await DisplayAlertAsync(
                    "Purchase saved",
                    $"The purchase was saved, but the history page could not be opened: {exception.Message}",
                    "OK");
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(purchaseSaved
                ? $"The purchase was saved, but a follow-up action failed: {exception.Message}"
                : $"Unable to save stock purchase: {exception.Message}", true);
        }
        finally
        {
            _isSavingIndividualStock = false;
            if (_individualStockSaveButton is not null)
                _individualStockSaveButton.IsEnabled = _individualStockDrafts.Count > 0 && !purchaseSaved;
        }
    }

    private async Task<string?> AssignIndividualStockShelvesAsync()
    {
        foreach (var line in _individualStockDrafts.Where(line => !string.IsNullOrWhiteSpace(line.ShelfId)))
        {
            try
            {
                await InventoryApi.SendAsync(
                    PageLayout.ApiBaseUrl,
                    HttpMethod.Post,
                    "api/inventory/products/shelf",
                    new { productName = line.ProductName, shelfId = line.ShelfId });
            }
            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
            {
                return $"{line.ProductName}: {exception.Message}";
            }
        }
        return null;
    }

    private async Task OpenStockBarcodeDialogAsync()
    {
        if (_individualStockBarcodes.Count == 0)
        {
            await DisplayAlertAsync("Barcode unavailable", "No barcode catalog is available. You can still select a product by typing its name.", "OK");
            return;
        }
        StockBarcodeInput.Text = string.Empty;
        StockBarcodeStatus.Text = string.Empty;
        StockBarcodeStatus.IsVisible = false;
        StockBarcodeDialog.IsOpen = true;
        StockBarcodeInput.Focus();
    }

    private void OnStockBarcodeCompleted(object? sender, EventArgs args) => FindIndividualStockBarcode();
    private void OnStockBarcodeFindClicked(object? sender, EventArgs args) => FindIndividualStockBarcode();
    private void OnStockBarcodeCancelClicked(object? sender, EventArgs args) => StockBarcodeDialog.IsOpen = false;

    private void FindIndividualStockBarcode()
    {
        var barcode = StockBarcodeInput.Text?.Trim() ?? string.Empty;
        if (barcode.Length == 0)
        {
            ShowStockBarcodeError("Scan or enter a product barcode first.");
            return;
        }
        if (!_individualStockBarcodes.TryGetValue(barcode, out var matches) || matches.Count == 0)
        {
            ShowStockBarcodeError("No database product matches this barcode.");
            return;
        }
        if (matches.Count > 1)
        {
            ShowStockBarcodeError("This barcode matches multiple products. Search by product name instead.");
            return;
        }
        StockBarcodeDialog.IsOpen = false;
        SelectIndividualStockProduct(matches[0]);
    }

    private void ShowStockBarcodeError(string message)
    {
        StockBarcodeStatus.Text = message;
        StockBarcodeStatus.IsVisible = true;
    }

    private InventoryProductAvailability? FindIndividualStockAvailability(string productName) =>
        _individualStockAvailability.FirstOrDefault(item =>
            string.Equals(item.ProductName, productName, StringComparison.OrdinalIgnoreCase));

    private string GetShelfName(string shelfId) =>
        _individualStockShelves.FirstOrDefault(shelf => shelf.Id == shelfId)?.Name ?? "Not assigned";

    private static double GetIndividualStockTotalPieces(IndividualStockDraft line)
    {
        var cartons = line.CartonEnabled ? ParseNumber(line.CartonQty) : 0;
        var packs = line.PackEnabled ? ParseNumber(line.PackQty) : 0;
        var pieces = ParseNumber(line.PiecesQty);
        return cartons * ParseNumber(line.PacksPerCarton) * ParseNumber(line.PiecesPerPack)
            + packs * ParseNumber(line.PiecesPerPack)
            + pieces;
    }

    private void UpdateIndividualStockPreview(IndividualStockDraft draft)
    {
        UpdateIndividualStockDerivedValues(draft);
    }

    private void UpdateIndividualStockDerivedValues(
        IndividualStockDraft draft,
        bool purchaseCostChanged = false,
        bool unitCostChanged = false)
    {
        var totalPieces = GetIndividualStockTotalPieces(draft);
        var enteredCost = ParseNumber(draft.CostPrice);
        var enteredUnitCost = ParseNumber(draft.UnitCostPrice);

        if (purchaseCostChanged)
        {
            draft.IsUnitCostManual = false;
            draft.UnitCostPrice = totalPieces > 0 && enteredCost > 0
                ? NumberText(enteredCost / totalPieces)
                : string.Empty;
        }
        else if (unitCostChanged)
        {
            draft.IsUnitCostManual = true;
            draft.CostPrice = totalPieces > 0 && enteredUnitCost > 0
                ? NumberText(enteredUnitCost * totalPieces)
                : string.Empty;
        }
        else if (draft.IsUnitCostManual)
        {
            draft.CostPrice = totalPieces > 0 && enteredUnitCost > 0
                ? NumberText(enteredUnitCost * totalPieces)
                : string.Empty;
        }
        else
        {
            draft.UnitCostPrice = totalPieces > 0 && enteredCost > 0
                ? NumberText(enteredCost / totalPieces)
                : string.Empty;
        }

        var unitCost = ParseNumber(draft.UnitCostPrice);
        var piecesPerPack = ParseNumber(draft.PiecesPerPack);
        var packsPerCarton = ParseNumber(draft.PacksPerCarton);
        if (unitCost > 0)
        {
            if (!draft.ManualRetailPiecesPrice)
                draft.RetailPiecesPrice = NumberText(unitCost * 1.5);
            if (!draft.ManualWholesalePiecesPrice)
                draft.WholesalePiecesPrice = NumberText(unitCost * 1.5);
            if (!draft.ManualRetailPackPrice)
                draft.RetailPackPrice = NumberText(unitCost * piecesPerPack * 1.5);
            if (!draft.ManualWholesalePackPrice)
                draft.WholesalePackPrice = NumberText(unitCost * piecesPerPack * 1.5);
            if (!draft.ManualRetailCartonPrice)
                draft.RetailCartonPrice = NumberText(unitCost * piecesPerPack * packsPerCarton * 1.5);
            if (!draft.ManualWholesaleCartonPrice)
                draft.WholesaleCartonPrice = NumberText(unitCost * piecesPerPack * packsPerCarton * 1.5);
        }

        SyncIndividualStockEntries(draft);
        if (_individualStockIncomingLabel is not null)
            _individualStockIncomingLabel.Text =
                $"Incoming quantity: {totalPieces:N0} pcs";
        UpdateIndividualStockTotals();
    }

    private void SyncIndividualStockEntries(IndividualStockDraft draft)
    {
        _isSyncingIndividualStockEntries = true;
        try
        {
            SetEntryText(_individualStockCostEntry, draft.CostPrice);
            SetEntryText(_individualStockUnitCostEntry, draft.UnitCostPrice);
            SetEntryText(
                _individualStockPiecesPriceEntry,
                draft.Wholesale ? draft.WholesalePiecesPrice : draft.RetailPiecesPrice);
            SetEntryText(
                _individualStockPackPriceEntry,
                draft.Wholesale ? draft.WholesalePackPrice : draft.RetailPackPrice);
            SetEntryText(
                _individualStockCartonPriceEntry,
                draft.Wholesale ? draft.WholesaleCartonPrice : draft.RetailCartonPrice);
        }
        finally
        {
            _isSyncingIndividualStockEntries = false;
        }
    }

    private static void SetEntryText(Entry? entry, string value)
    {
        if (entry is not null && !string.Equals(entry.Text, value, StringComparison.Ordinal))
            entry.Text = value;
    }

    private static AppButton CreateIndividualStockButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new AppButton
        {
            Text = text,
            Variant = outline ? AppButtonVariant.Outline : AppButtonVariant.Primary,
            Size = AppButtonSize.Small,
            CornerRadius = 4,
            ButtonPadding = new Thickness(12, 6),
            HorizontalOptions = LayoutOptions.Start,
            Command = new Command(async () => await onClick())
        };
        return button;
    }

    private static string NumberText(double? value) =>
        value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;

    private static string FormatFactor(string value) =>
        ParseNumber(value).ToString("N0", CultureInfo.InvariantCulture);

    private sealed class IndividualStockDraft
    {
        public string ProductName { get; set; } = string.Empty;
        public string QuantityMode { get; set; } = "Pieces";
        public bool CartonEnabled { get; set; }
        public bool PackEnabled { get; set; }
        public string CartonQty { get; set; } = string.Empty;
        public string PackQty { get; set; } = string.Empty;
        public string PiecesQty { get; set; } = string.Empty;
        public string PacksPerCarton { get; set; } = string.Empty;
        public string PiecesPerPack { get; set; } = string.Empty;
        public string CostPrice { get; set; } = string.Empty;
        public string UnitCostPrice { get; set; } = string.Empty;
        public bool IsUnitCostManual { get; set; }
        public string RetailPiecesPrice { get; set; } = string.Empty;
        public string RetailPackPrice { get; set; } = string.Empty;
        public string RetailCartonPrice { get; set; } = string.Empty;
        public string WholesalePiecesPrice { get; set; } = string.Empty;
        public string WholesalePackPrice { get; set; } = string.Empty;
        public string WholesaleCartonPrice { get; set; } = string.Empty;
        public bool ManualRetailPiecesPrice { get; set; }
        public bool ManualRetailPackPrice { get; set; }
        public bool ManualRetailCartonPrice { get; set; }
        public bool ManualWholesalePiecesPrice { get; set; }
        public bool ManualWholesalePackPrice { get; set; }
        public bool ManualWholesaleCartonPrice { get; set; }
        public bool Wholesale { get; set; }
        public bool HasExpiry { get; set; }
        public string Expiry { get; set; } = string.Empty;
        public string ShelfId { get; set; } = string.Empty;

        public IndividualStockDraft Copy() => (IndividualStockDraft)MemberwiseClone();
    }

    private sealed class StockBarcodeProduct
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Barcode { get; set; }
    }
}
