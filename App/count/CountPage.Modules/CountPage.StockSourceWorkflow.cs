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
            FontSize = EEE.Components.UI.TailwindScale.Text("lg"),
            CornerRadius = 6,
            MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44),
            WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44),
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44)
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
}
