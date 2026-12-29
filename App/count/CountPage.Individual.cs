using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using AutocompleteEntry = EEE.Components.UI.AutocompleteEntry;
using AppButton = EEE.Components.UI.Button;
using AppDropdownMenu = EEE.Components.UI.DropdownMenu;
using AppButtonSize = EEE.Components.UI.ButtonSize;
using AppButtonVariant = EEE.Components.UI.ButtonVariant;
using TailwindScale = EEE.Components.UI.TailwindScale;
using AppFlexLayout = EEE.Components.UI.TailwindFlexLayout;
using AppFlexItems = EEE.Components.UI.TailwindItems;
using AppFlexJustify = EEE.Components.UI.TailwindJustify;

namespace EEE.ClientApp.Pages;

public partial class CountPage
{
    private const string NewCountTableOption = "Start a new table";
    private readonly List<IndividualCountDraft> _individualDraftLines = [];
    private readonly Dictionary<string, List<string>> _individualBarcodeProducts = new(StringComparer.Ordinal);
    private readonly List<StockCountHistorySummary> _savedCountTables = [];
    private string _activeCountMode = "individual";
    private string _individualTableNameValue = string.Empty;
    private string _individualQuantityMode = "Pieces";
    private string _individualPiecesValue = string.Empty;
    private string _individualCartonsValue = string.Empty;
    private string _individualPacksValue = string.Empty;
    private string _individualLoosePiecesValue = string.Empty;
    private bool _individualAutoExpected;
    private bool _individualCardHasUncommittedChanges;
    private bool _isUpdatingIndividualSearch;
    private bool _isLoadingCountTemplate;
    private bool _countStockSourceEnabled;
    private string _countStockSearchText = string.Empty;
    private string _countStockCompanyName = string.Empty;
    private string _countStockRepName = string.Empty;
    private string _countStockAmountPaid = string.Empty;
    private List<string> _countUnstockedProductNames = [];
    private List<InventoryProductSnapshot> _countCatalogProducts = [];
    private readonly List<CountStockDraft> _countStockLines = [];
    private CountStockDraft? _countStockDraft;
    private List<StockCountProduct> _individualProducts = [];
    private StockCountProduct? _selectedIndividualProduct;
    private IndividualCountDraft? _editingIndividualLine;
    private AutocompleteEntry? _individualProductSearch;
    private Entry? _individualTableNameEntry;
    private Picker? _savedTablePicker;
    private Picker? _insertBeforePicker;
    private Picker? _individualQuantityModePicker;
    private CheckBox? _individualAutoExpectedCheckBox;
    private Entry? _individualPiecesEntry;
    private Entry? _individualCartonsEntry;
    private Entry? _individualPacksEntry;
    private Entry? _individualLoosePiecesEntry;
    private Label? _individualComparisonLabel;
    private VerticalStackLayout? _individualSelectedCardHost;
    private VerticalStackLayout? _individualLinesHost;
    private AppDropdownMenu? _tableTemplateDropdown;
    private AppButton? _tableTemplateTrigger;
    private Border? _individualCountedTableCard;
    private AppButton? _individualSaveButton;
    private AutocompleteEntry? _countStockSearch;
    private AppButton? _countStockNewProductButton;
    private VerticalStackLayout? _countStockDraftHost;
    private VerticalStackLayout? _countStockLinesHost;
    private Border? _countStockTableCard;
    private Entry? _countStockCompanyEntry;
    private Entry? _countStockRepEntry;
    private Entry? _countStockAmountPaidEntry;
    private Label? _countStockTotalLabel;
    private bool _isSavingCountStock;

    private void AddCountModeTabs()
    {
        var tabs = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        tabs.Children.Add(CreateCountModeButton("Individual stock count", "individual"));
        tabs.Children.Add(CreateCountModeButton("Multi stock count", "multi"));
        tabs.Children.Add(CreateCountLinkButton("Count history", "/count/all"));
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = tabs,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        });
    }

    private AppButton CreateCountModeButton(string text, string mode)
    {
        var button = new AppButton
        {
            Text = text,
            Variant = _activeCountMode == mode ? AppButtonVariant.Outline : AppButtonVariant.Primary,
            Size = AppButtonSize.Small,
            CornerRadius = 4,
            ButtonPadding = new Thickness(12, 6),
            HorizontalOptions = LayoutOptions.Start,
            AutomationId = mode
        };
        _countModeButtons.Add(button);
        button.Command = new Command(() =>
        {
            if (_activeCountMode == mode)
                return;

            if (_countModeContentReady)
                _countModeViews[_activeCountMode] = Workspace.Children.ToList();
            _activeCountMode = mode;
            _multiCountRenderVersion++;
            _individualCountLoadingTable = null;
            Workspace.Children.Clear();
            UpdateCountModeButtonStyles();
            if (_countModeViews.TryGetValue(mode, out var cachedViews))
            {
                foreach (var view in cachedViews)
                    Workspace.Children.Add(view);
                _countModeContentReady = true;
            }
            else
            {
                _countModeContentReady = false;
                _ = RenderCountTabInBackgroundAsync();
            }
        });
        return button;
    }

    private void UpdateCountModeButtonStyles()
    {
        foreach (var button in _countModeButtons)
            button.Variant = button.AutomationId == _activeCountMode
                ? AppButtonVariant.Outline
                : AppButtonVariant.Primary;
    }

    private AppButton CreateCountLinkButton(string text, string route)
    {
        var button = new AppButton
        {
            Text = text,
            Variant = AppButtonVariant.Primary,
            Size = AppButtonSize.Small,
            CornerRadius = 0,
            ButtonPadding = new Thickness(8, 4),
            HorizontalOptions = LayoutOptions.Start,
            Command = new Command(async () => await PageLayout.NavigateToAsync(route))
        };
        return button;
    }

    private async Task RenderIndividualCountFormAsync(int renderVersion)
    {
        var loadingTable = CreateCountTableSkeleton();
        var loadingShell = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            Children =
            {
                new HorizontalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        CreateLabel("Preparing product count…", 14),
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 32, WidthRequest = 100 }
                    }
                },
                new Border
                {
                    Padding = TailwindScale.Space(3),
                    StrokeThickness = 1,
                    Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
                    Content = new VerticalStackLayout
                    {
                        Spacing = TailwindScale.Space(2),
                        Children =
                        {
                            CreateLabel("Select product", 16, true),
                            new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 42 }
                        }
                    }
                },
                loadingTable
            }
        };
        _individualCountLoadingTable = loadingShell;
        Workspace.Children.Add(loadingShell);

        var productsTask = InventoryApi.GetAsync<StockCountProductsResponse>(
            PageLayout.ApiBaseUrl, $"api/inventory/count?date={_date:yyyy-MM-dd}");
        var savedCountsTask = InventoryApi.GetAsync<List<StockCountHistorySummary>>(
            PageLayout.ApiBaseUrl, "api/inventory/count/range?history=true");
        await Task.WhenAll(productsTask, savedCountsTask);
        if (renderVersion != _multiCountRenderVersion || _activeCountMode != "individual")
            return;

        var response = await productsTask;
        _individualProducts = response.Products;
        RebindIndividualDraftProducts();
        var savedCounts = await savedCountsTask;
        Workspace.Children.Remove(loadingShell);
        if (ReferenceEquals(_individualCountLoadingTable, loadingTable))
            _individualCountLoadingTable = null;

        var datePicker = new DatePicker { Date = _date, MaximumDate = DateTime.Today.AddYears(2) };
        datePicker.MinimumWidthRequest = 150;
        datePicker.DateSelected += async (_, args) =>
        {
            var selectedDate = args.NewDate.GetValueOrDefault().Date;
            if (selectedDate == _date.Date)
                return;
            _date = selectedDate;
            await RenderAsync();
        };
        var dateRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { datePicker }
        };
        _tableTemplateTrigger = CreateIndividualButton("Count table templates", ToggleTableTemplateDropdownAsync, outline: true);
        _tableTemplateTrigger.Command = null;
        _tableTemplateTrigger.Clicked += async (_, _) => await ToggleTableTemplateDropdownAsync();
        _tableTemplateTrigger.MinimumWidthRequest = 150;
        _tableTemplateTrigger.HorizontalOptions = LayoutOptions.Start;
        dateRow.Children.Add(_tableTemplateTrigger);
        _tableTemplateDropdown = new AppDropdownMenu { IsOpen = false };
        var dateAndTable = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children = { dateRow, _tableTemplateDropdown }
        };
        Workspace.Children.Add(dateAndTable);

        _savedCountTables.Clear();
        _savedCountTables.AddRange(savedCounts
            .Where(item => !string.IsNullOrWhiteSpace(item.Note) && (item.Count?.Lines ?? 0) > 0)
            .OrderByDescending(item => item.Date)
            .ThenByDescending(item => item.CreatedAt));

        _individualTableNameEntry = new Entry
        {
            Placeholder = "Name this count table",
            Text = _individualTableNameValue
        };
        _individualTableNameEntry.TextChanged += (_, args) =>
        {
            _individualTableNameValue = args.NewTextValue?.Trim() ?? string.Empty;
            RefreshIndividualSaveButton();
        };

        var savedTableNames = new List<string> { NewCountTableOption };
        savedTableNames.AddRange(_savedCountTables.Select(FormatSavedTableOption));
        _savedTablePicker = new Picker
        {
            Title = "Use a saved table as a new copy",
            ItemsSource = savedTableNames,
            SelectedIndex = 0
        };
        _savedTablePicker.SelectedIndexChanged += async (_, _) =>
        {
            if (_isLoadingCountTemplate)
                return;
            if (_savedTablePicker.SelectedIndex == 0)
            {
                await StartNewIndividualTableAsync();
                return;
            }
            if (_savedTablePicker.SelectedIndex < 0)
                return;
            var index = _savedTablePicker.SelectedIndex - 1;
            if (index >= 0 && index < _savedCountTables.Count)
            {
                if (_individualDraftLines.Count > 0)
                {
                    var replace = await DisplayAlertAsync(
                        "Replace current draft?",
                        "Loading a saved table will replace the current unsaved table with a new copy.",
                        "Continue",
                        "Cancel");
                    if (!replace)
                    {
                        _isLoadingCountTemplate = true;
                        _savedTablePicker.SelectedIndex = 0;
                        _isLoadingCountTemplate = false;
                        return;
                    }
                }
                await LoadCountTableTemplateAsync(_savedCountTables[index]);
            }
        };

        var tableSetup = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                new Label { Text = "Count table", FontAttributes = FontAttributes.Bold },
                new Label { Text = "Name this count or start from a saved table. Saved tables open as new copies; the original is never changed." },
                _individualTableNameEntry,
                _savedTablePicker
            }
        };
        _tableTemplateDropdown.Content = CreateIndividualCard(tableSetup);

        var sourceToggle = new CheckBox { IsChecked = _countStockSourceEnabled, VerticalOptions = LayoutOptions.Center };
        sourceToggle.CheckedChanged += (_, args) =>
        {
            if (_countStockSourceEnabled == args.Value)
                return;
            _countStockSourceEnabled = args.Value;
            _countStockDraft = null;
            _countStockSearchText = string.Empty;
            _multiCountRenderVersion++;
            Workspace.Children.Clear();
            _ = RenderCountTabInBackgroundAsync();
        };
        Workspace.Children.Add(CreateIndividualCard(new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                sourceToggle,
                new Label
                {
                    Text = "Receive unstocked imports or create a new product",
                    VerticalTextAlignment = TextAlignment.Center
                }
            }
        }));
        if (_countStockSourceEnabled)
        {
            await RenderCountStockSourceAsync(renderVersion);
            return;
        }

        if (_individualProducts.Count == 0)
        {
            Workspace.Children.Add(CreateIndividualCard(new VerticalStackLayout
            {
                Children = { new Label { Text = "No products with inventory are available for this count date." } }
            }));
            return;
        }

        _ = LoadIndividualBarcodeMapAsync(renderVersion);

        _individualProductSearch = new AutocompleteEntry("Type a product name to count");
        _individualProductSearch.MinimumQueryLength = 1;
        _individualProductSearch.SuggestionSelected += (_, name) => SelectIndividualProduct(name);
        _individualProductSearch.Input.TextChanged += (_, args) =>
        {
            if (_isUpdatingIndividualSearch || _selectedIndividualProduct is null)
                return;
            if (!string.Equals(args.NewTextValue?.Trim(), _selectedIndividualProduct.ProductName, StringComparison.OrdinalIgnoreCase))
            {
                _selectedIndividualProduct = null;
                _editingIndividualLine = null;
                _individualCardHasUncommittedChanges = false;
                RenderIndividualSelectedCard();
                RefreshIndividualSaveButton();
            }
        };
        _individualProductSearch.SetSuggestions(_individualProducts.Select(item => item.ProductName));

        _individualProductSearch.WidthRequest = 300;
        _individualProductSearch.MinimumWidthRequest = 300;
        var searchRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Justify = AppFlexJustify.Center,
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        searchRow.Children.Add(_individualProductSearch);
        var scanButton = CreateIndividualButton("Scan barcode", OpenCountBarcodeDialogAsync, outline: true);
        scanButton.MinimumWidthRequest = 110;
        scanButton.HorizontalOptions = LayoutOptions.Start;
        searchRow.Children.Add(scanButton);
        Workspace.Children.Add(CreateIndividualCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                new Label { Text = "Select product", FontAttributes = FontAttributes.Bold },
                searchRow
            }
        }));

        _individualSelectedCardHost = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(_individualSelectedCardHost);
        RenderIndividualSelectedCard();

        var listHeader = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = TailwindScale.Space(2),
            Children =
            {
                new Label { Text = "Products to count", FontSize = 18, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }
            }
        };
        var sortButton = CreateIndividualButton("Sort by name", async () =>
        {
            _individualDraftLines.Sort((left, right) =>
                StringComparer.OrdinalIgnoreCase.Compare(left.Product.ProductName, right.Product.ProductName));
            RenderIndividualLines();
            await Task.CompletedTask;
        }, outline: true);
        Grid.SetColumn(sortButton, 1);
        listHeader.Children.Add(sortButton);
        _individualLinesHost = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        _individualSaveButton = CreateIndividualButton("Save count table", SaveIndividualCountAsync);
        var countTableCard = CreateIndividualCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children = { listHeader, _individualLinesHost, _individualSaveButton }
        });
        _individualCountedTableCard = countTableCard;
        Workspace.Children.Add(_individualCountedTableCard);
        RenderIndividualLines();
        RefreshIndividualSaveButton();
    }

    private async Task RenderCountStockSourceAsync(int renderVersion)
    {
        try
        {
            var unstockedTask = InventoryApi.GetAsync<List<string>>(
                PageLayout.ApiBaseUrl, "api/inventory/products/unstocked-for-count");
            var catalogTask = InventoryApi.GetAsync<List<InventoryProductSnapshot>>(
                PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true");
            await Task.WhenAll(unstockedTask, catalogTask);
            if (renderVersion != _multiCountRenderVersion || !_countStockSourceEnabled)
                return;
            _countUnstockedProductNames = (await unstockedTask)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            _countCatalogProducts = await catalogTask;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion == _multiCountRenderVersion)
                AddLabel($"Unstocked products could not be loaded: {exception.Message}", error: true);
            return;
        }

        var search = new AutocompleteEntry("Search pending-price products (2+ letters)");
        _countStockSearch = search;
        search.MinimumQueryLength = 2;
        search.SetSuggestions(_countUnstockedProductNames);
        search.SuggestionSelected += (_, name) => SelectCountStockProduct(name, isNew: false);
        search.Input.TextChanged += (_, args) =>
        {
            _countStockSearchText = args.NewTextValue?.Trim() ?? string.Empty;
            RefreshCountStockCreateProductButton();
        };
        var createProductButton = CreateIndividualButton("Use as new product", async () =>
        {
            var name = string.Join(" ", _countStockSearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (name.Length < 2)
                return;
            SelectCountStockProduct(name, isNew: true);
            await Task.CompletedTask;
        }, outline: true);
        _countStockNewProductButton = createProductButton;
        createProductButton.IsVisible = false;
        var supplierCompany = new Entry { Placeholder = "Supplier company", Text = _countStockCompanyName };
        var supplierRep = new Entry { Placeholder = "Supplier representative", Text = _countStockRepName };
        var amountPaid = new Entry
        {
            Placeholder = "Amount paid",
            Keyboard = Keyboard.Numeric,
            Text = _countStockAmountPaid
        };
        _countStockCompanyEntry = supplierCompany;
        _countStockRepEntry = supplierRep;
        _countStockAmountPaidEntry = amountPaid;
        supplierCompany.TextChanged += (_, args) => _countStockCompanyName = args.NewTextValue?.Trim() ?? string.Empty;
        supplierRep.TextChanged += (_, args) => _countStockRepName = args.NewTextValue?.Trim() ?? string.Empty;
        amountPaid.TextChanged += (_, args) => _countStockAmountPaid = args.NewTextValue?.Trim() ?? string.Empty;

        var sourceForm = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                CreateLabel("Search unstocked import or create new", 14, true),
                search,
                createProductButton,
                supplierCompany,
                supplierRep
            }
        };
        Workspace.Children.Add(CreateIndividualCard(sourceForm));
        _countStockDraftHost = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(_countStockDraftHost);
        RenderCountStockDraftCard();

        _countStockLinesHost = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        _countStockTotalLabel = CreateLabel(string.Empty, 15, true);
        var submitButton = CreateIndividualButton("Submit stock table", SaveCountStockAsync);
        var stockTable = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                CreateLabel("Products to stock", 17, true),
                _countStockLinesHost,
                _countStockTotalLabel,
                CreateLabel("Amount paid", 13, true),
                amountPaid,
                submitButton
            }
        };
        _countStockTableCard = CreateIndividualCard(stockTable);
        Workspace.Children.Add(_countStockTableCard);
        RenderCountStockLines();
    }

    private void SelectCountStockProduct(string productName, bool isNew)
    {
        var normalized = productName.Trim().Replace("  ", " ");
        if (normalized.Length < 2)
            return;
        _countStockDraft = CreateCountStockDraft(normalized, isNew);
        _countStockSearchText = string.Empty;
        if (_countStockSearch is not null)
        {
            _countStockSearch.Input.Text = string.Empty;
            _countStockSearch.DismissOptions();
        }
        RenderCountStockDraftCard();
        RefreshCountStockCreateProductButton();
    }

    private void RefreshCountStockCreateProductButton()
    {
        if (_countStockNewProductButton is null)
            return;
        var query = _countStockSearchText.Trim();
        var exists = _countCatalogProducts.Any(product =>
            string.Equals(NormalizeCountStockName(product.Name), NormalizeCountStockName(query), StringComparison.OrdinalIgnoreCase));
        _countStockNewProductButton.Text = query.Length >= 2 ? $"Create new product: {query}" : "Use as new product";
        _countStockNewProductButton.IsVisible = query.Length >= 2 && !exists;
    }

    private void RenderCountStockDraftCard()
    {
        if (_countStockDraftHost is null)
            return;
        _countStockDraftHost.Children.Clear();
        if (_countStockDraft is not { } draft)
            return;

        var cartonQty = CountStockEntry("Cartons", draft.CartonQty);
        var packsPerCarton = CountStockEntry("Packs per carton", draft.PacksPerCarton);
        var packQty = CountStockEntry("Packs", draft.PackQty);
        var pcsCount = CountStockEntry("Pieces per pack", draft.PcsCount);
        var pcsQty = CountStockEntry("Loose pieces", draft.PcsQty);
        var cost = CountStockEntry("Purchase cost", draft.CostPrice);
        var cartonPrice = CountStockEntry("Carton sales price", draft.CartonSalesPrice);
        var packPrice = CountStockEntry("Pack sales price", draft.PackSalesPrice);
        var pcsPrice = CountStockEntry("Piece sales price", draft.PcsSalesPrice);
        var expiry = new Entry { Placeholder = "Expiry date (YYYY-MM-DD)", Text = draft.Expiry };
        var cartonEnabled = new CheckBox { IsChecked = draft.Carton };
        var packEnabled = new CheckBox { IsChecked = draft.Pack };
        var wholesale = new CheckBox { IsChecked = draft.Wholesale };
        cartonEnabled.CheckedChanged += (_, args) => { draft.Carton = args.Value; cartonQty.IsVisible = args.Value; packsPerCarton.IsVisible = args.Value; };
        packEnabled.CheckedChanged += (_, args) => { draft.Pack = args.Value; packQty.IsVisible = args.Value; };
        wholesale.CheckedChanged += (_, args) => draft.Wholesale = args.Value;
        BindCountStockEntry(cartonQty, value => draft.CartonQty = value);
        BindCountStockEntry(packsPerCarton, value => draft.PacksPerCarton = value);
        BindCountStockEntry(packQty, value => draft.PackQty = value);
        BindCountStockEntry(pcsCount, value => draft.PcsCount = value);
        BindCountStockEntry(pcsQty, value => draft.PcsQty = value);
        BindCountStockEntry(cost, value => draft.CostPrice = value);
        BindCountStockEntry(cartonPrice, value => draft.CartonSalesPrice = value);
        BindCountStockEntry(packPrice, value => draft.PackSalesPrice = value);
        BindCountStockEntry(pcsPrice, value => draft.PcsSalesPrice = value);
        expiry.TextChanged += (_, args) => draft.Expiry = args.NewTextValue?.Trim() ?? string.Empty;

        var product = _countCatalogProducts.FirstOrDefault(item =>
            string.Equals(NormalizeCountStockName(item.Name), NormalizeCountStockName(draft.ProductName), StringComparison.OrdinalIgnoreCase));
        var productHeader = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            Children =
            {
                CreateLabel(draft.ProductName, 18, true)
            }
        };
        var imageButton = CreateCountStockImageButton(product?.Id ?? string.Empty, draft.ProductName);
        Grid.SetColumn(imageButton, 1);
        productHeader.Children.Add(imageButton);

        var quantityFields = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                new HorizontalStackLayout { Spacing = TailwindScale.Space(1), Children = { cartonEnabled, CreateLabel("Carton units") } },
                cartonQty,
                packsPerCarton,
                new HorizontalStackLayout { Spacing = TailwindScale.Space(1), Children = { packEnabled, CreateLabel("Pack units") } },
                packQty,
                pcsCount,
                pcsQty,
                cost,
                new HorizontalStackLayout { Spacing = TailwindScale.Space(1), Children = { wholesale, CreateLabel("Wholesale prices") } },
                cartonPrice,
                packPrice,
                pcsPrice,
                expiry,
                CreateIndividualButton("Clear selected product", async () =>
                {
                    _countStockDraft = null;
                    RenderCountStockDraftCard();
                    await Task.CompletedTask;
                }, outline: true),
                CreateIndividualButton("Add to stock table", AddCountStockLineAsync)
            }
        };
        cartonQty.IsVisible = draft.Carton;
        packsPerCarton.IsVisible = draft.Carton;
        packQty.IsVisible = draft.Pack;
        _countStockDraftHost.Children.Add(CreateIndividualCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                productHeader,
                CreateLabel(draft.IsNewProduct ? "New catalog product" : "Unstocked imported product", 12),
                quantityFields
            }
        }));
    }

    private static Entry CountStockEntry(string placeholder, string value) => new()
    {
        Placeholder = placeholder,
        Keyboard = Keyboard.Numeric,
        Text = value
    };

    private static void BindCountStockEntry(Entry entry, Action<string> update) =>
        entry.TextChanged += (_, args) => update(args.NewTextValue?.Trim() ?? string.Empty);

    private Microsoft.Maui.Controls.Button CreateCountStockImageButton(string productId, string productName)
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
            HeightRequest = 44
        };
        button.Clicked += async (_, _) =>
        {
            if (AppShell.Current?.SharedLayout is not { } sharedLayout)
            {
                AddLabel("Product image options are unavailable right now.", error: true);
                return;
            }
            await sharedLayout.OpenProductImageManagerAsync(productId, productName);
        };
        SemanticProperties.SetDescription(button, $"Add an image to {productName}");
        return button;
    }

    private async Task AddCountStockLineAsync()
    {
        if (_countStockDraft is not { } draft)
            return;
        var quantity = CountStockPieces(draft);
        var cost = ParseCountStockNumber(draft.CostPrice);
        var hasSalesPrice = draft.Carton && ParseCountStockNumber(draft.CartonSalesPrice) > 0
            || draft.Pack && ParseCountStockNumber(draft.PackSalesPrice) > 0
            || ParseCountStockNumber(draft.PcsSalesPrice) > 0;
        if (string.IsNullOrWhiteSpace(draft.ProductName))
        {
            await DisplayAlertAsync("Stock intake", "Choose a product before adding it to the stock table.", "OK");
            return;
        }
        if (!double.IsFinite(quantity) || quantity <= 0 || Math.Truncate(quantity) != quantity
            || (draft.Carton && (!IsPositiveWhole(draft.CartonQty) || !IsPositiveWhole(draft.PacksPerCarton) || !IsPositiveWhole(draft.PcsCount)))
            || (draft.Pack && (!IsPositiveWhole(draft.PackQty) || !IsPositiveWhole(draft.PcsCount)))
            || !IsNonNegativeWhole(draft.PcsQty)
            || ((!draft.Carton && !draft.Pack) && !IsPositiveWhole(draft.PcsQty)))
        {
            await DisplayAlertAsync("Invalid quantity", "Enter a whole-number quantity greater than zero.", "OK");
            return;
        }
        if (string.IsNullOrWhiteSpace(draft.CostPrice)
            || !double.TryParse(draft.CostPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out cost)
            || !double.IsFinite(cost) || cost < 0)
        {
            await DisplayAlertAsync("Invalid purchase cost", "Enter a non-negative purchase cost.", "OK");
            return;
        }
        if (!IsOptionalNonNegativeNumber(draft.CartonSalesPrice)
            || !IsOptionalNonNegativeNumber(draft.PackSalesPrice)
            || !IsOptionalNonNegativeNumber(draft.PcsSalesPrice))
        {
            await DisplayAlertAsync("Invalid sales price", "Sales prices must be non-negative numbers.", "OK");
            return;
        }
        if (!hasSalesPrice)
        {
            await DisplayAlertAsync("Sales price required", "Enter at least one sales price for the selected units.", "OK");
            return;
        }
        if (_countStockLines.Any(line => string.Equals(line.ProductName, draft.ProductName, StringComparison.OrdinalIgnoreCase)))
        {
            await DisplayAlertAsync("Duplicate product", "This product is already in the stock table.", "OK");
            return;
        }
        _countStockLines.Add(draft);
        _countStockDraft = null;
        RenderCountStockDraftCard();
        RenderCountStockLines();
    }

    private void RenderCountStockLines()
    {
        if (_countStockLinesHost is null)
            return;
        _countStockLinesHost.Children.Clear();
        foreach (var line in _countStockLines.ToList())
        {
            var remove = CreateIndividualButton("Remove", async () =>
            {
                _countStockLines.Remove(line);
                RenderCountStockLines();
                await Task.CompletedTask;
            }, outline: true);
            _countStockLinesHost.Children.Add(CreateIndividualCard(new HorizontalStackLayout
            {
                Spacing = TailwindScale.Space(2),
                Children =
                {
                    new VerticalStackLayout
                    {
                        HorizontalOptions = LayoutOptions.FillAndExpand,
                        Children =
                        {
                            CreateLabel(line.ProductName, 14, true),
                            CreateLabel($"{CountStockPieces(line):N0} pcs · Cost {InventoryApi.MoneyText(ParseCountStockNumber(line.CostPrice))} · Expiry {(string.IsNullOrWhiteSpace(line.Expiry) ? "—" : line.Expiry)}", 12)
                        }
                    },
                    remove
                }
            }));
        }
        if (_countStockTotalLabel is not null)
            _countStockTotalLabel.Text = $"Total purchase cost: {InventoryApi.MoneyText(_countStockLines.Sum(line => ParseCountStockNumber(line.CostPrice)))}";
        if (_countStockTableCard is not null)
            _countStockTableCard.IsVisible = _countStockLines.Count > 0;
    }

    private async Task SaveCountStockAsync()
    {
        if (_isSavingCountStock)
            return;
        if (_countStockDraft is not null)
        {
            await DisplayAlertAsync("Stock intake", "Add the selected product to the stock table before submitting.", "OK");
            return;
        }
        if (_countStockLines.Count == 0)
        {
            await DisplayAlertAsync("Stock intake", "Add at least one product to the stock table.", "OK");
            return;
        }
        var amountPaidText = _countStockAmountPaidEntry?.Text;
        if (!string.IsNullOrWhiteSpace(amountPaidText)
            && (!double.TryParse(amountPaidText, NumberStyles.Number, CultureInfo.InvariantCulture, out var paidAmount)
                || !double.IsFinite(paidAmount) || paidAmount < 0))
        {
            await DisplayAlertAsync("Invalid amount paid", "Amount paid must be a non-negative number.", "OK");
            return;
        }
        var amountPaid = ParseCountStockNumber(amountPaidText);

        _isSavingCountStock = true;
        try
        {
            var result = await InventoryApi.SendAsync<InventoryStockRecord>(
                PageLayout.ApiBaseUrl,
                HttpMethod.Post,
                "api/inventory/stock",
                new
                {
                    source = "count",
                    date = new { date = _date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                    companyName = _countStockCompanyEntry?.Text?.Trim() ?? string.Empty,
                    repName = _countStockRepEntry?.Text?.Trim() ?? string.Empty,
                    amountPaid,
                    rows = _countStockLines.Select(line => new
                    {
                        productName = line.ProductName,
                        carton = line.Carton,
                        cartonQty = ParseCountStockNumber(line.CartonQty),
                        packsPerCarton = ParseCountStockNumber(line.PacksPerCarton),
                        pack = line.Pack,
                        packQty = ParseCountStockNumber(line.PackQty),
                        pcsCount = ParseCountStockNumber(line.PcsCount),
                        pcsQty = ParseCountStockNumber(line.PcsQty),
                        totalPcs = CountStockPieces(line),
                        costPrice = ParseCountStockNumber(line.CostPrice),
                        wholesale = line.Wholesale,
                        cartonSalesPrice = ParseCountStockNumber(line.CartonSalesPrice),
                        packSalesPrice = ParseCountStockNumber(line.PackSalesPrice),
                        pcsSalesPrice = ParseCountStockNumber(line.PcsSalesPrice),
                        expiry = line.Expiry
                    })
                });
            _countStockLines.Clear();
            _countStockCompanyName = string.Empty;
            _countStockRepName = string.Empty;
            _countStockAmountPaid = string.Empty;
            _countStockCompanyEntry!.Text = string.Empty;
            _countStockRepEntry!.Text = string.Empty;
            _countStockAmountPaidEntry!.Text = string.Empty;
            RenderCountStockLines();
            await DisplayAlertAsync(
                "Stock table submitted",
                string.Equals(result.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase)
                    ? "The stock table will be available after administrator approval."
                    : "The stock table has been saved and approved.",
                "OK");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to submit stock table", exception.Message, "OK");
        }
        finally
        {
            _isSavingCountStock = false;
        }
    }

    private static double CountStockPieces(CountStockDraft line) =>
        (line.Carton ? ParseCountStockNumber(line.CartonQty) * ParseCountStockNumber(line.PacksPerCarton) * ParseCountStockNumber(line.PcsCount) : 0)
        + (line.Pack ? ParseCountStockNumber(line.PackQty) * ParseCountStockNumber(line.PcsCount) : 0)
        + ParseCountStockNumber(line.PcsQty);

    private static double ParseCountStockNumber(string? value) =>
        double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : 0;

    private static string NormalizeCountStockName(string value) =>
        string.Join(" ", value.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static bool IsPositiveWhole(string value)
    {
        return double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number) && number > 0 && Math.Truncate(number) == number;
    }

    private static bool IsNonNegativeWhole(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            || double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number) && number >= 0 && Math.Truncate(number) == number;
    }

    private static bool IsOptionalNonNegativeNumber(string value) =>
        string.IsNullOrWhiteSpace(value)
        || double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
        && double.IsFinite(number) && number >= 0;

    private async Task LoadIndividualBarcodeMapAsync(int renderVersion)
    {
        try
        {
            var barcodeProducts = InventoryApi.IsOfflineInventoryMode
                ? await InventoryApi.GetOfflineCachedOrDefaultAsync<List<CountBarcodeProduct>>(
                    PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true") ?? []
                : await InventoryApi.GetAsync<List<CountBarcodeProduct>>(
                    PageLayout.ApiBaseUrl, "api/inventory/products?withPrices=true");
            if (renderVersion == _multiCountRenderVersion && _activeCountMode == "individual")
                BuildIndividualBarcodeMap(barcodeProducts);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion == _multiCountRenderVersion && _activeCountMode == "individual")
                AddLabel($"Barcode catalog unavailable: {exception.Message}", error: true);
        }
    }

    private void RebindIndividualDraftProducts()
    {
        var productsByName = _individualProducts
            .GroupBy(product => product.ProductName.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        _individualDraftLines.RemoveAll(line => !productsByName.ContainsKey(line.Product.ProductName));
        foreach (var line in _individualDraftLines)
            line.Product = productsByName[line.Product.ProductName];
        if (_selectedIndividualProduct is not null)
            _selectedIndividualProduct = productsByName.TryGetValue(_selectedIndividualProduct.ProductName, out var product)
                ? product
                : null;
    }

    private void BuildIndividualBarcodeMap(IEnumerable<CountBarcodeProduct> products)
    {
        _individualBarcodeProducts.Clear();
        foreach (var product in products)
        {
            var name = product.Name.Trim();
            var barcode = product.Barcode?.Trim();
            if (name.Length == 0 || string.IsNullOrWhiteSpace(barcode))
                continue;
            if (!_individualBarcodeProducts.TryGetValue(barcode, out var names))
                _individualBarcodeProducts[barcode] = names = [];
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                names.Add(name);
        }
    }

    private string FormatSavedTableOption(StockCountHistorySummary summary)
    {
        var name = summary.Note?.Trim() ?? "Saved table";
        return $"{name} · {summary.Date.ToLocalTime():MMM d, yyyy} · {summary.Count?.Lines ?? 0} products";
    }

    private async Task LoadCountTableTemplateAsync(StockCountHistorySummary summary)
    {
        try
        {
            _isLoadingCountTemplate = true;
            var template = await InventoryApi.GetAsync<StockCountSession>(
                PageLayout.ApiBaseUrl, $"api/inventory/count/range?id={Uri.EscapeDataString(summary.Id)}");
            _individualDraftLines.Clear();
            foreach (var line in template.Lines
                .OrderBy(item => item.CountOrder ?? int.MaxValue)
                .ThenBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase))
            {
                var product = _individualProducts.FirstOrDefault(item =>
                    string.Equals(item.ProductName, line.ProductName, StringComparison.OrdinalIgnoreCase));
                if (product is not null && !_individualDraftLines.Any(item =>
                    string.Equals(item.Product.ProductName, product.ProductName, StringComparison.OrdinalIgnoreCase)))
                    _individualDraftLines.Add(new IndividualCountDraft(product, null));
            }
            _individualTableNameValue = template.Note?.Trim() ?? string.Empty;
            if (_individualTableNameEntry is not null)
                _individualTableNameEntry.Text = _individualTableNameValue;
            _editingIndividualLine = null;
            _individualCardHasUncommittedChanges = false;
            ResetSelectedQuantity();
            _selectedIndividualProduct = _individualDraftLines.FirstOrDefault()?.Product;
            if (_selectedIndividualProduct is not null)
                _editingIndividualLine = _individualDraftLines[0];
            RenderIndividualLines();
            RenderIndividualSelectedCard();
            RefreshIndividualSaveButton();
            if (_tableTemplateDropdown is not null)
                _tableTemplateDropdown.IsOpen = false;
            if (_individualDraftLines.Count == 0)
                await DisplayAlertAsync("Saved table", "None of this table's products are available for the selected count date.", "OK");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to load saved table", exception.Message, "OK");
        }
        finally
        {
            _isLoadingCountTemplate = false;
        }
    }

    private void SelectIndividualProduct(string productName)
    {
        var product = _individualProducts.FirstOrDefault(item =>
            string.Equals(item.ProductName, productName, StringComparison.OrdinalIgnoreCase));
        if (product is null)
            return;

        _selectedIndividualProduct = product;
        _editingIndividualLine = _individualDraftLines.FirstOrDefault(item =>
            string.Equals(item.Product.ProductName, product.ProductName, StringComparison.OrdinalIgnoreCase));
        _individualCardHasUncommittedChanges = false;
        _individualQuantityMode = "Pieces";
        _individualAutoExpected = false;
        _individualPiecesValue = _editingIndividualLine?.CountedPcs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _individualCartonsValue = _individualPacksValue = _individualLoosePiecesValue = string.Empty;
        if (_individualProductSearch is not null)
        {
            _isUpdatingIndividualSearch = true;
            _individualProductSearch.Input.Text = string.Empty;
            _individualProductSearch.DismissOptions();
            _isUpdatingIndividualSearch = false;
        }
        RenderIndividualSelectedCard();
        RefreshIndividualSaveButton();
    }

    private void RenderIndividualSelectedCard()
    {
        if (_individualSelectedCardHost is null)
            return;
        _individualSelectedCardHost.Children.Clear();
        if (_selectedIndividualProduct is null)
            return;

        var product = _selectedIndividualProduct;
        var expectedText = product.AvailablePieces.ToString("N0", CultureInfo.InvariantCulture);
        _individualQuantityModePicker = new Picker
        {
            Title = "Count unit",
            ItemsSource = new[] { "Pieces", "Packages (carton / pack / pcs)" },
            SelectedItem = _individualQuantityMode
        };
        _individualQuantityModePicker.SelectedIndexChanged += (_, _) =>
        {
            _individualQuantityMode = _individualQuantityModePicker.SelectedItem?.ToString() ?? "Pieces";
            UpdateIndividualComparison();
            RenderIndividualSelectedCard();
        };

        _individualAutoExpectedCheckBox = new CheckBox { IsChecked = _individualAutoExpected };
        _individualAutoExpectedCheckBox.CheckedChanged += (_, args) =>
        {
            _individualAutoExpected = args.Value;
        _individualCardHasUncommittedChanges = true;
            UpdateIndividualComparison();
            RenderIndividualSelectedCard();
        RefreshIndividualSaveButton();
        };
        var autoRow = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                _individualAutoExpectedCheckBox,
                new Label { Text = $"Use expected ({expectedText} pcs)", VerticalOptions = LayoutOptions.Center }
            }
        };

        View countInput;
        string? packageInfo = null;
        var inputEnabled = CanSave && !_individualAutoExpected;
        if (_individualQuantityMode == "Pieces")
        {
            _individualPiecesEntry = CreateCountQuantityEntry("Counted pieces", _individualPiecesValue, inputEnabled);
            _individualPiecesEntry.WidthRequest = 170;
            _individualPiecesEntry.TextChanged += (_, args) =>
            {
                _individualPiecesValue = args.NewTextValue ?? string.Empty;
                _individualCardHasUncommittedChanges = true;
                UpdateIndividualComparison();
                RefreshIndividualSaveButton();
            };
            _individualPiecesEntry.MinimumWidthRequest = 170;
            countInput = _individualPiecesEntry;
        }
        else
        {
            packageInfo = product.PacksPerCarton > 0 || product.PiecesPerPack > 0
                ? $"{product.PacksPerCarton:N0} packs/carton · {product.PiecesPerPack:N0} pcs/pack"
                : "Packaging conversion is not available for this product.";
            _individualCartonsEntry = CreateCountQuantityEntry("Cartons", _individualCartonsValue, inputEnabled);
            _individualPacksEntry = CreateCountQuantityEntry("Packs", _individualPacksValue, inputEnabled);
            _individualLoosePiecesEntry = CreateCountQuantityEntry("Pieces", _individualLoosePiecesValue, inputEnabled);
            _individualCartonsEntry.WidthRequest = 120;
            _individualPacksEntry.WidthRequest = 120;
            _individualLoosePiecesEntry.WidthRequest = 120;
            _individualCartonsEntry.MinimumWidthRequest = 120;
            _individualPacksEntry.MinimumWidthRequest = 120;
            _individualLoosePiecesEntry.MinimumWidthRequest = 120;
            _individualCartonsEntry.TextChanged += (_, args) => { _individualCartonsValue = args.NewTextValue ?? string.Empty; _individualCardHasUncommittedChanges = true; UpdateIndividualComparison(); RefreshIndividualSaveButton(); };
            _individualPacksEntry.TextChanged += (_, args) => { _individualPacksValue = args.NewTextValue ?? string.Empty; _individualCardHasUncommittedChanges = true; UpdateIndividualComparison(); RefreshIndividualSaveButton(); };
            _individualLoosePiecesEntry.TextChanged += (_, args) => { _individualLoosePiecesValue = args.NewTextValue ?? string.Empty; _individualCardHasUncommittedChanges = true; UpdateIndividualComparison(); RefreshIndividualSaveButton(); };
            countInput = _individualCartonsEntry;
        }

        var countInputRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { autoRow, countInput }
        };
        autoRow.MinimumWidthRequest = 180;
        if (_individualQuantityMode != "Pieces")
        {
            countInputRow.Children.Add(_individualPacksEntry);
            countInputRow.Children.Add(_individualLoosePiecesEntry);
        }
        var countEntrySection = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children =
            {
                new Label { Text = packageInfo ?? string.Empty, FontSize = 12, IsVisible = packageInfo is not null },
                countInputRow
            }
        };

        var expectedStockDetails = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        var expectedDetails = new VerticalStackLayout
        {
            MinimumWidthRequest = 105,
            Spacing = TailwindScale.Space(1),
            Children =
            {
                new Label { Text = "Expected stock", FontSize = 12, FontAttributes = FontAttributes.Bold },
                new Label { Text = $"{expectedText} pcs", FontSize = 13 }
            }
        };
        expectedStockDetails.Children.Add(expectedDetails);
        var shelfDetails = new VerticalStackLayout
        {
            MinimumWidthRequest = 105,
            Spacing = TailwindScale.Space(1),
            Children =
            {
                new Label { Text = "Shelf", FontSize = 12, FontAttributes = FontAttributes.Bold },
                new Label { Text = product.ShelfName ?? "Not assigned", FontSize = 13 }
            }
        };
        expectedStockDetails.Children.Add(shelfDetails);
        var countUnit = new VerticalStackLayout
        {
            MinimumWidthRequest = 150,
            Spacing = TailwindScale.Space(1),
            Children = { new Label { Text = "Count unit", FontSize = 12, FontAttributes = FontAttributes.Bold }, _individualQuantityModePicker }
        };
        expectedStockDetails.Children.Add(countUnit);

        var insertOptions = new List<string> { "At end of table" };
        insertOptions.AddRange(_individualDraftLines.Select((line, index) => $"Before {index + 1}. {line.Product.ProductName}"));
        _insertBeforePicker = new Picker
        {
            Title = "Insert position",
            ItemsSource = insertOptions,
            SelectedIndex = _editingIndividualLine is null
                ? 0
                : Math.Clamp(_individualDraftLines.IndexOf(_editingIndividualLine) + 1, 0, insertOptions.Count - 1)
        };

        _individualComparisonLabel = new Label { FontAttributes = FontAttributes.Bold };
        UpdateIndividualComparison();
        var action = CreateIndividualButton(_editingIndividualLine is null ? "Add count to table" : "Update count", AddIndividualCountLineAsync);
        action.IsEnabled = CanSave;
        var insertAndAddRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { _insertBeforePicker }
        };
        _insertBeforePicker.MinimumWidthRequest = 180;
        action.MinimumWidthRequest = 145;
        action.HorizontalOptions = LayoutOptions.Start;
        insertAndAddRow.Children.Add(action);
        var productHeader = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = TailwindScale.Space(2)
        };
        productHeader.Children.Add(new Label
        {
            Text = product.ProductName,
            FontSize = 20,
            FontAttributes = FontAttributes.Bold,
            VerticalTextAlignment = TextAlignment.Center
        });
        var productImageButton = CreateProductImageButton(product);
        Grid.SetColumn(productImageButton, 1);
        productHeader.Children.Add(productImageButton);
        var cardContent = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                productHeader,
                expectedStockDetails,
                countEntrySection,
                insertAndAddRow,
                _individualComparisonLabel,
            }
        };
        _individualSelectedCardHost.Children.Add(CreateIndividualCard(cardContent));
    }

    private Microsoft.Maui.Controls.Button CreateProductImageButton(StockCountProduct product)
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
            if (AppShell.Current?.SharedLayout is not { } sharedLayout)
            {
                AddLabel("Product image options are unavailable right now.", error: true);
                return;
            }
            await sharedLayout.OpenProductImageManagerAsync(product.ProductId ?? string.Empty, product.ProductName);
        };
        SemanticProperties.SetDescription(button, $"Add an image to {product.ProductName}");
        return button;
    }

    private static Entry CreateCountQuantityEntry(string placeholder, string value, bool enabled) => new()
    {
        Placeholder = placeholder,
        Keyboard = Keyboard.Numeric,
        Text = value,
        IsEnabled = enabled
    };

    private void UpdateIndividualComparison()
    {
        if (_individualComparisonLabel is null || _selectedIndividualProduct is null)
            return;
        var counted = GetIndividualCountedValue(out var error);
        if (!counted.HasValue)
        {
            _individualComparisonLabel.Text = error ?? "Enter a counted quantity.";
            _individualComparisonLabel.TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray);
            return;
        }

        var difference = counted.Value - (int)Math.Round(_selectedIndividualProduct.AvailablePieces);
        _individualComparisonLabel.Text = difference switch
        {
            > 0 => $"Excess: {difference:N0} pcs",
            < 0 => $"Shortage: {Math.Abs(difference):N0} pcs",
            _ => "Exact match"
        };
        _individualComparisonLabel.TextColor = difference < 0
            ? TailwindScale.ThemeColor("ThemeDestructiveLight", "ThemeDestructiveDark", Colors.Red)
            : TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black);
    }

    private int? GetIndividualCountedValue(out string? error)
    {
        error = null;
        if (_selectedIndividualProduct is null)
            return null;
        if (_individualAutoExpected)
        {
            if (double.IsFinite(_selectedIndividualProduct.AvailablePieces)
                && _selectedIndividualProduct.AvailablePieces >= 0
                && _selectedIndividualProduct.AvailablePieces <= int.MaxValue
                && Math.Truncate(_selectedIndividualProduct.AvailablePieces) == _selectedIndividualProduct.AvailablePieces)
                return (int)_selectedIndividualProduct.AvailablePieces;
            error = "Expected stock is not a valid whole-piece quantity.";
            return null;
        }

        if (_individualQuantityMode == "Pieces")
        {
            if (string.IsNullOrWhiteSpace(_individualPiecesValue))
                return null;
            if (int.TryParse(_individualPiecesValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pieces) && pieces >= 0)
                return pieces;
            error = "Enter a non-negative whole-piece quantity.";
            return null;
        }

        if (!TryReadPackageQuantity(_individualCartonsValue, out var cartons)
            || !TryReadPackageQuantity(_individualPacksValue, out var packs)
            || !TryReadPackageQuantity(_individualLoosePiecesValue, out var loosePieces))
        {
            error = "Enter non-negative whole numbers for cartons, packs, and pieces.";
            return null;
        }
        if (string.IsNullOrWhiteSpace(_individualCartonsValue)
            && string.IsNullOrWhiteSpace(_individualPacksValue)
            && string.IsNullOrWhiteSpace(_individualLoosePiecesValue))
            return null;
        if (cartons > 0 && (_selectedIndividualProduct.PacksPerCarton <= 0 || _selectedIndividualProduct.PiecesPerPack <= 0)
            || packs > 0 && _selectedIndividualProduct.PiecesPerPack <= 0)
        {
            error = "Packaging conversion is required to count cartons or packs.";
            return null;
        }
        if (!TryConvertWholeNumber(_selectedIndividualProduct.PacksPerCarton, out var packsPerCarton)
            || !TryConvertWholeNumber(_selectedIndividualProduct.PiecesPerPack, out var piecesPerPack))
        {
            error = "The product's packaging conversion is invalid.";
            return null;
        }
        try
        {
            return checked(cartons * packsPerCarton * piecesPerPack + packs * piecesPerPack + loosePieces);
        }
        catch (OverflowException)
        {
            error = "The counted quantity is too large.";
            return null;
        }
    }

    private static bool TryReadPackageQuantity(string value, out int quantity)
    {
        quantity = 0;
        return string.IsNullOrWhiteSpace(value)
            || (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out quantity) && quantity >= 0);
    }

    private static bool TryConvertWholeNumber(double value, out int converted)
    {
        converted = 0;
        if (!double.IsFinite(value) || value < 0 || value > int.MaxValue || Math.Truncate(value) != value)
            return false;
        converted = (int)value;
        return true;
    }

    private async Task AddIndividualCountLineAsync()
    {
        if (_selectedIndividualProduct is null)
            return;
        var counted = GetIndividualCountedValue(out var error);
        if (!counted.HasValue)
        {
            await DisplayAlertAsync("Invalid count", error ?? "Enter a counted quantity first.", "OK");
            return;
        }

        var existing = _editingIndividualLine ?? _individualDraftLines.FirstOrDefault(item =>
            string.Equals(item.Product.ProductName, _selectedIndividualProduct.ProductName, StringComparison.OrdinalIgnoreCase));
        var oldIndex = existing is null ? -1 : _individualDraftLines.IndexOf(existing);
        var selectedPosition = _insertBeforePicker?.SelectedIndex ?? 0;
        var targetIndex = selectedPosition <= 0 ? _individualDraftLines.Count : selectedPosition - 1;
        if (existing is not null)
        {
            _individualDraftLines.Remove(existing);
            if (targetIndex > oldIndex)
                targetIndex--;
            existing.Product = _selectedIndividualProduct;
            existing.CountedPcs = counted;
        }
        else
        {
            existing = new IndividualCountDraft(_selectedIndividualProduct, counted);
        }

        targetIndex = Math.Clamp(targetIndex, 0, _individualDraftLines.Count);
        _individualDraftLines.Insert(targetIndex, existing);
        _selectedIndividualProduct = null;
        _editingIndividualLine = null;
        _individualCardHasUncommittedChanges = false;
        ResetSelectedQuantity();
        if (_individualProductSearch is not null)
            _individualProductSearch.Input.Text = string.Empty;
        RenderIndividualLines();
        RenderIndividualSelectedCard();
        RefreshIndividualSaveButton();
    }

    private void RenderIndividualLines()
    {
        if (_individualLinesHost is null)
            return;
        _individualLinesHost.Children.Clear();
        var hasCountedProducts = _individualDraftLines.Any(line => line.CountedPcs.HasValue);
        if (_individualCountedTableCard is not null)
            _individualCountedTableCard.IsVisible = hasCountedProducts;
        if (_individualDraftLines.Count == 0)
            return;

        for (var index = 0; index < _individualDraftLines.Count; index++)
        {
            var rowIndex = index;
            var line = _individualDraftLines[index];
            var expected = (int)Math.Round(line.Product.AvailablePieces);
            var status = line.CountedPcs.HasValue
                ? $"Counted: {line.CountedPcs.Value:N0} pcs · {FormatCountDifference(line.CountedPcs.Value - expected)}"
                : "Not counted yet";
            var productName = new Label { Text = $"{index + 1}. {line.Product.ProductName}", FontAttributes = FontAttributes.Bold, FontSize = 16 };
            productName.GestureRecognizers.Add(new TapGestureRecognizer
            {
                Command = new Command(() => SelectIndividualProduct(line.Product.ProductName))
            });
            var edit = CreateIndividualButton(line.CountedPcs.HasValue ? "Edit" : "Count", async () =>
            {
                SelectIndividualProduct(line.Product.ProductName);
                await Task.CompletedTask;
            }, outline: true);
            var up = CreateIndividualButton("↑", async () =>
            {
                MoveIndividualDraftLine(rowIndex, -1);
                await Task.CompletedTask;
            }, outline: true);
            var down = CreateIndividualButton("↓", async () =>
            {
                MoveIndividualDraftLine(rowIndex, 1);
                await Task.CompletedTask;
            }, outline: true);
            var remove = CreateIndividualButton("Remove", async () =>
            {
                _individualDraftLines.Remove(line);
                if (ReferenceEquals(_editingIndividualLine, line))
                {
                    _editingIndividualLine = null;
                    _selectedIndividualProduct = null;
                    ResetSelectedQuantity();
                    RenderIndividualSelectedCard();
                }
                RenderIndividualLines();
                RefreshIndividualSaveButton();
                await Task.CompletedTask;
            }, outline: true);
            up.IsEnabled = index > 0;
            down.IsEnabled = index < _individualDraftLines.Count - 1;
            var actions = new FlexLayout
            {
                Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
                Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center,
                Children = { edit, up, down, remove }
            };
            _individualLinesHost.Children.Add(CreateIndividualCard(new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    productName,
                    new Label { Text = $"Expected: {expected:N0} pcs · {status}" },
                    actions
                }
            }));
        }
        if (_selectedIndividualProduct is not null)
            RenderIndividualSelectedCard();
        RefreshIndividualSaveButton();
    }

    private Task ToggleTableTemplateDropdownAsync()
    {
        if (_tableTemplateDropdown is not null)
            _tableTemplateDropdown.IsOpen = !_tableTemplateDropdown.IsOpen;
        return Task.CompletedTask;
    }

    private static string FormatCountDifference(int difference) => difference switch
    {
        > 0 => $"Excess {difference:N0} pcs",
        < 0 => $"Shortage {Math.Abs(difference):N0} pcs",
        _ => "Exact match"
    };

    private void MoveIndividualDraftLine(int index, int direction)
    {
        var target = index + direction;
        if (target < 0 || target >= _individualDraftLines.Count)
            return;
        (_individualDraftLines[index], _individualDraftLines[target]) =
            (_individualDraftLines[target], _individualDraftLines[index]);
        RenderIndividualLines();
    }

    private void RefreshIndividualSaveButton()
    {
        if (_individualSaveButton is not null)
            _individualSaveButton.IsEnabled = CanSave
                && _individualDraftLines.Any(line => line.CountedPcs.HasValue)
                && !string.IsNullOrWhiteSpace(_individualTableNameValue)
                && !_individualCardHasUncommittedChanges;
    }

    private async Task SaveIndividualCountAsync()
    {
        var name = _individualTableNameEntry?.Text?.Trim() ?? _individualTableNameValue.Trim();
        if (name.Length == 0)
        {
            await DisplayAlertAsync("Count table name", "Enter a name before saving this count table.", "OK");
            return;
        }
        if (!_individualDraftLines.Any(line => line.CountedPcs.HasValue))
        {
            await DisplayAlertAsync("Stock count", "Count at least one product before saving this table.", "OK");
            return;
        }

        var lines = _individualDraftLines.Select((line, index) => new
        {
            productName = line.Product.ProductName,
            countedPcs = line.CountedPcs,
            countOrder = index + 1
        }).ToArray();
        try
        {
            await InventoryApi.SendAsync<StockCountSession>(
                PageLayout.ApiBaseUrl,
                HttpMethod.Post,
                "api/inventory/count",
                new
                {
                    individualTable = true,
                    tableName = name,
                    date = _date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    lines
                });
            _individualDraftLines.Clear();
            _individualTableNameValue = string.Empty;
            _selectedIndividualProduct = null;
            _editingIndividualLine = null;
            ResetSelectedQuantity();
            await DisplayAlertAsync("Stock count", "Count table saved successfully.", "OK");
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to save stock count", exception.Message, "OK");
        }
    }

    private async Task StartNewIndividualTableAsync()
    {
        if (_individualDraftLines.Count > 0 || !string.IsNullOrWhiteSpace(_individualTableNameValue))
        {
            var discard = await DisplayAlertAsync(
                "Start a new table?",
                "This will discard the current unsaved table.",
                "Discard",
                "Cancel");
            if (!discard)
            {
                _isLoadingCountTemplate = true;
                if (_savedTablePicker is not null)
                    _savedTablePicker.SelectedIndex = 0;
                _isLoadingCountTemplate = false;
                return;
            }
        }

        _individualDraftLines.Clear();
        _individualTableNameValue = string.Empty;
        _selectedIndividualProduct = null;
        _editingIndividualLine = null;
        _individualCardHasUncommittedChanges = false;
        ResetSelectedQuantity();
        if (_individualTableNameEntry is not null)
            _individualTableNameEntry.Text = string.Empty;
        if (_individualProductSearch is not null)
            _individualProductSearch.Input.Text = string.Empty;
        if (_tableTemplateDropdown is not null)
            _tableTemplateDropdown.IsOpen = false;
        RenderIndividualLines();
        RenderIndividualSelectedCard();
        RefreshIndividualSaveButton();
    }

    private async Task OpenCountBarcodeDialogAsync()
    {
        if (_individualBarcodeProducts.Count == 0)
        {
            await DisplayAlertAsync("Barcode unavailable", "No barcode catalog is available. You can still select a product by typing its name.", "OK");
            return;
        }
        CountBarcodeInput.Text = string.Empty;
        CountBarcodeStatus.Text = string.Empty;
        CountBarcodeStatus.IsVisible = false;
        CountBarcodeDialog.IsOpen = true;
        await Task.Delay(100);
        CountBarcodeInput.Focus();
    }

    private void OnCountBarcodeCompleted(object? sender, EventArgs args) => FindCountBarcodeProduct();
    private void OnCountBarcodeFindClicked(object? sender, EventArgs args) => FindCountBarcodeProduct();
    private void OnCountBarcodeCancelClicked(object? sender, EventArgs args) => CountBarcodeDialog.IsOpen = false;

    private void FindCountBarcodeProduct()
    {
        var barcode = CountBarcodeInput.Text?.Trim() ?? string.Empty;
        if (barcode.Length == 0)
        {
            ShowCountBarcodeError("Scan or enter a product barcode first.");
            return;
        }
        if (!_individualBarcodeProducts.TryGetValue(barcode, out var matches) || matches.Count == 0)
        {
            ShowCountBarcodeError("No database product matches this barcode.");
            return;
        }
        var countable = matches.Where(name => _individualProducts.Any(product =>
            string.Equals(product.ProductName, name, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (countable.Length != 1)
        {
            ShowCountBarcodeError(countable.Length == 0
                ? "This product is not available in the stock-count catalog."
                : "This barcode matches multiple products. Search by product name instead.");
            return;
        }
        SelectIndividualProduct(countable[0]);
        CountBarcodeDialog.IsOpen = false;
    }

    private void ShowCountBarcodeError(string message)
    {
        CountBarcodeStatus.Text = message;
        CountBarcodeStatus.IsVisible = true;
    }

    private void ResetSelectedQuantity()
    {
        _individualQuantityMode = "Pieces";
        _individualAutoExpected = false;
        _individualCardHasUncommittedChanges = false;
        _individualPiecesValue = string.Empty;
        _individualCartonsValue = string.Empty;
        _individualPacksValue = string.Empty;
        _individualLoosePiecesValue = string.Empty;
    }

    private static Border CreateIndividualCard(View content) => new()
    {
        Padding = TailwindScale.Space(3),
        Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
        StrokeThickness = 1,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        BackgroundColor = TailwindScale.ThemeColor("ThemeSurfaceLight", "ThemeSurfaceDark", Colors.White),
        Content = content
    };

    private static AppButton CreateIndividualButton(string text, Func<Task> onClick, bool outline = false)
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

    private sealed class IndividualCountDraft(StockCountProduct product, int? countedPcs)
    {
        public StockCountProduct Product { get; set; } = product;
        public int? CountedPcs { get; set; } = countedPcs;
    }

    private static CountStockDraft CreateCountStockDraft(string productName, bool isNew) => new()
    {
        ProductName = productName,
        IsNewProduct = isNew
    };

    private sealed class CountStockDraft
    {
        public string ProductName { get; set; } = string.Empty;
        public bool IsNewProduct { get; set; }
        public bool Carton { get; set; }
        public string CartonQty { get; set; } = string.Empty;
        public string PacksPerCarton { get; set; } = string.Empty;
        public bool Pack { get; set; }
        public string PackQty { get; set; } = string.Empty;
        public string PcsCount { get; set; } = string.Empty;
        public string PcsQty { get; set; } = string.Empty;
        public string CostPrice { get; set; } = string.Empty;
        public bool Wholesale { get; set; }
        public string CartonSalesPrice { get; set; } = string.Empty;
        public string PackSalesPrice { get; set; } = string.Empty;
        public string PcsSalesPrice { get; set; } = string.Empty;
        public string Expiry { get; set; } = string.Empty;
    }

    private sealed class CountBarcodeProduct
    {
        public string Name { get; set; } = string.Empty;
        public string? Barcode { get; set; }
    }
}
