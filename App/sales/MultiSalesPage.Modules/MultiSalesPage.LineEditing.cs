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
        var divider = new BoxView { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSizePx", 1) };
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

    private Button CreateSyncNavigationButton()
    {
        var button = CreateButton("Open database sync", async () => await PageLayout.NavigateToAsync("/sync"));
        button.Style = (Style)Application.Current!.Resources["ThemeButtonOutline"];
        button.CornerRadius = 4;
        return button;
    }
}
