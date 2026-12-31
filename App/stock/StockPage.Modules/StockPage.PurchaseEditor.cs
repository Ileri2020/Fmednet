using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage
{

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
            MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize7", 28),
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
}
