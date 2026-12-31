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
                        new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize8", 32), WidthRequest = 100 }
                    }
                },
                new Border
                {
                    Padding = TailwindScale.Space(3),
                    StrokeThickness = 1,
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
                }.Themed("Stroke", "ThemeBorder"),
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
                new Label { Text = "Products to count", FontSize = EEE.Components.UI.TailwindScale.Text("lg"), FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center }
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
            _individualCartonsEntry.WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120);
            _individualPacksEntry.WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120);
            _individualLoosePiecesEntry.WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120);
            _individualCartonsEntry.MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120);
            _individualPacksEntry.MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120);
            _individualLoosePiecesEntry.MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120);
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
                new Label { Text = packageInfo ?? string.Empty, FontSize = EEE.Components.UI.TailwindScale.Text("xs"), IsVisible = packageInfo is not null },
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
                new Label { Text = "Expected stock", FontSize = EEE.Components.UI.TailwindScale.Text("xs"), FontAttributes = FontAttributes.Bold },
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
                new Label { Text = "Shelf", FontSize = EEE.Components.UI.TailwindScale.Text("xs"), FontAttributes = FontAttributes.Bold },
                new Label { Text = product.ShelfName ?? "Not assigned", FontSize = 13 }
            }
        };
        expectedStockDetails.Children.Add(shelfDetails);
        var countUnit = new VerticalStackLayout
        {
            MinimumWidthRequest = 150,
            Spacing = TailwindScale.Space(1),
            Children = { new Label { Text = "Count unit", FontSize = EEE.Components.UI.TailwindScale.Text("xs"), FontAttributes = FontAttributes.Bold }, _individualQuantityModePicker }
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
            FontSize = EEE.Components.UI.TailwindScale.Text("xl"),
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
            FontSize = EEE.Components.UI.TailwindScale.Text("lg"),
            CornerRadius = 6,
            MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44),
            WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44),
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize11", 44),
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
            _individualComparisonLabel.Themed("TextColor", "ThemeMutedForeground");
            return;
        }

        var difference = counted.Value - (int)Math.Round(_selectedIndividualProduct.AvailablePieces);
        _individualComparisonLabel.Text = difference switch
        {
            > 0 => $"Excess: {difference:N0} pcs",
            < 0 => $"Shortage: {Math.Abs(difference):N0} pcs",
            _ => "Exact match"
        };
        _individualComparisonLabel.Themed("TextColor", difference < 0 ? "ThemeDestructive" : "ThemeForeground");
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
}
