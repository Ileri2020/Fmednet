using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using EEE.Components.Utility;
using AutocompleteEntry = EEE.Components.UI.AutocompleteEntry;
using TailwindScale = EEE.Components.UI.TailwindScale;
using AppButton = EEE.Components.UI.Button;
using AppButtonSize = EEE.Components.UI.ButtonSize;
using AppButtonVariant = EEE.Components.UI.ButtonVariant;
using AppFlexLayout = EEE.Components.UI.TailwindFlexLayout;
using AppFlexItems = EEE.Components.UI.TailwindItems;
using AppFlexJustify = EEE.Components.UI.TailwindJustify;

namespace EEE.ClientApp.Pages;

public partial class SalesPage
{

    private async Task OpenBarcodeDialog()
    {
        if (!_catalogLoaded)
        {
            AddStatus("Wait for the online product catalog to load before scanning.", true);
            return;
        }
        BarcodeInput.Text = string.Empty;
        BarcodeStatus.Text = string.Empty;
        BarcodeStatus.IsVisible = false;
        BarcodeDialog.IsOpen = true;
        await Task.Delay(100);
        BarcodeInput.Focus();
    }

    private void OnBarcodeCompleted(object? sender, EventArgs args) => FindBarcodeProduct();

    private void OnBarcodeFindClicked(object? sender, EventArgs args) => FindBarcodeProduct();

    private void OnBarcodeCancelClicked(object? sender, EventArgs args) => BarcodeDialog.IsOpen = false;

    private void FindBarcodeProduct()
    {
        var barcode = BarcodeInput.Text?.Trim() ?? string.Empty;
        if (barcode.Length == 0)
        {
            ShowBarcodeError("Scan or enter a product barcode first.");
            return;
        }
        if (!_barcodeProducts.TryGetValue(barcode, out var matches) || matches.Count == 0)
        {
            ShowBarcodeError("No product in the online database matches this barcode.");
            return;
        }
        if (matches.Count > 1)
        {
            ShowBarcodeError("This barcode belongs to multiple products. Search by product name instead.");
            return;
        }

        SelectProduct(matches[0]);
        BarcodeDialog.IsOpen = false;
    }

    private void ShowBarcodeError(string message)
    {
        BarcodeStatus.Text = message;
        BarcodeStatus.IsVisible = true;
    }

    private async void OnHistoryAllClicked(object? sender, EventArgs args)
    {
        HistoryDialog.IsOpen = false;
        await NavigateSalesTabAsync("/multisales/all");
    }

    private async void OnHistoryApplyClicked(object? sender, EventArgs args)
    {
        HistoryDialog.IsOpen = false;
        var from = HistoryFromDate.Date.GetValueOrDefault().Date;
        var to = HistoryToDate.Date.GetValueOrDefault().Date;
        if (from != to)
        {
            if (from > to)
            {
                (from, to) = (to, from);
            }
            await NavigateSalesTabAsync($"/multisales/{from:yyyy-MM-dd}_to_{to:yyyy-MM-dd}");
        }
        else
        {
            await NavigateSalesTabAsync($"/multisales/{HistoryDate.Date.GetValueOrDefault():yyyy-MM-dd}");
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

    private void OnReceiptDoneClicked(object? sender, EventArgs args) => ReceiptDialog.IsOpen = false;

    private void PrintReceipt()
    {
        if (_orderItems.Count == 0)
        {
            SetOrderStatus("Add products to the sales list before printing.", true);
            return;
        }
        var cash = GetPaymentMethod() == "pos" ? 0 : ParseNumber(_cashPaid?.Text);
        var pos = GetPaymentMethod() == "cash" ? 0 : ParseNumber(_posPaid?.Text);
        ReceiptPrintStatus.IsVisible = false;
        ReceiptPrintButton.IsEnabled = false;
        ReceiptPreview.Source = new HtmlWebViewSource
        {
            Html = BuildReceiptHtml(
                _savedReceiptNumber ?? $"FM-{DateTimeOffset.Now:yyyyMMddHHmmssfff}",
                _customerAutocomplete?.Input.Text ?? string.Empty,
                (_saleDate?.Date ?? DateTime.Today).ToString("MMM d, yyyy", CultureInfo.InvariantCulture),
                _orderItems,
                cash,
                pos,
                Math.Max(0, cash + pos - OrderTotal),
                OrderTotal)
        };
        ReceiptDialog.IsOpen = true;
    }

    private static string BuildReceiptHtml(
        string receiptNumber,
        string customerName,
        string date,
        IReadOnlyList<SalesOrderLine> rows,
        double cashPaid,
        double posPayment,
        double change,
        double total)
    {
        static string Encode(string value) => System.Net.WebUtility.HtmlEncode(value);
        static string Money(double value) => $"₦{value.ToString("N2", CultureInfo.GetCultureInfo("en-NG"))}";
        var rowMarkup = new StringBuilder();
        foreach (var row in rows)
        {
            rowMarkup.Append("<tr><td>").Append(Encode(row.ProductName))
                .Append("<small>").Append(row.Quantity.ToString(CultureInfo.InvariantCulture)).Append(" pcs</small></td><td>")
                .Append(Money(row.UnitPrice)).Append("</td><td>").Append(Money(row.Total)).Append("</td></tr>");
        }
        var customerMarkup = string.IsNullOrWhiteSpace(customerName)
            ? string.Empty
            : $"<div class=\"customer\">Customer: {Encode(customerName.Trim())}</div>";
        var balance = Math.Max(0, total - cashPaid - posPayment + change);
        return $$$"""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>{{{Encode(AppEnvironment.Name)}}} receipt</title>
            <style>
            *{box-sizing:border-box}body{margin:0;background:{{{TailwindScale.ThemeHex("ThemeMutedLight")}}};color:{{{TailwindScale.ThemeHex("ThemeForegroundLight")}}};font:13px/1.45 Arial,sans-serif}
            article{width:80mm;max-width:100%;margin:10px auto;padding:4mm;background:{{{TailwindScale.ThemeHex("ThemeSurfaceLight")}}};border:1px solid {{{TailwindScale.ThemeHex("ThemeBorderLight")}}}}
            header{padding-bottom:7px;border-bottom:1px dashed {{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}}}
            .brand{display:flex;align-items:center;justify-content:center;gap:3mm}
            .brand img{display:block;width:9mm;height:9mm;object-fit:contain}
            .brand-name{font-size:13px;font-weight:700;color:{{{TailwindScale.ThemeHex("ThemeAccentLight")}}}}
            .meta{display:flex;justify-content:space-between;margin:8px 0;font-size:10px}
            .customer{margin:7px 0;padding:4px 6px;background:{{{TailwindScale.ThemeHex("ThemeFeatureTileLight")}}};border-radius:5px;font-size:9px;font-weight:600;overflow-wrap:anywhere}
            table{width:100%;margin-top:8px;border-collapse:collapse;font-size:10px}
            th,td{padding:5px 2px;border-bottom:1px solid {{{TailwindScale.ThemeHex("ThemeBorderLight")}}};text-align:left}th:last-child,td:last-child{text-align:right}
            small{display:block;color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}}}.total{display:flex;justify-content:space-between;margin-top:8px;font-size:14px;font-weight:bold}
            footer{margin-top:10px;padding-top:7px;border-top:1px dashed {{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};text-align:center;color:{{{TailwindScale.ThemeHex("ThemeMutedForegroundLight")}}};font-size:8px}
            footer p{margin:2px 0}
            @page{size:80mm auto;margin:0}@media print{body{background:{{{TailwindScale.ThemeHex("ThemeBackgroundLight")}}}}.receipt{margin:0;border:0}}
            </style></head><body><article class="receipt">
            <header><div class="brand"><img src="{{{Encode(AppEnvironment.LogoUrl)}}}" alt="">
            <strong class="brand-name">{{{Encode(AppEnvironment.Name)}}}</strong></div></header>
            <div class="meta"><span>Receipt {{{Encode(receiptNumber)}}}</span><span>{{{Encode(date)}}}</span></div>
            {{{customerMarkup}}}
            <table><thead><tr><th>Product</th><th>Price</th><th>Total</th></tr></thead><tbody>{{{rowMarkup}}}</tbody></table>
            <div class="total"><span>Total</span><span>{{{Money(total)}}}</span></div>
            <p>Cash: {{{Money(cashPaid)}}} · POS: {{{Money(posPayment)}}}</p>
            <p>Change: {{{Money(change)}}} · Balance due: {{{Money(balance)}}}</p>
            <footer><p>{{{Encode(AppEnvironment.PharmacyAddress)}}}</p>
            <p>{{{Encode(AppEnvironment.SupportPhoneDisplay)}}} · {{{Encode(AppEnvironment.SecondarySupportPhoneDisplay)}}}</p>
            <p>{{{Encode(AppEnvironment.DisplayDomain)}}}</p>
            <p>Thank you for patronizing {{{Encode(AppEnvironment.Name)}}}.</p></footer>
            </article></body></html>
            """;
    }

    private (double SalePrice, double? CostPrice) GetProductPrices(string productName)
    {
        _stockPricing.TryGetValue(productName.Trim(), out var pricing);
        var salePrice = pricing?.PcsSalesPrice ?? pricing?.PackSalesPrice ?? pricing?.CartonSalesPrice
            ?? (_catalogPrices.TryGetValue(productName, out var productPrice) ? productPrice : 0);
        return (salePrice, pricing?.CostPrice);
    }

    private int GetSelectedQuantity() =>
        int.TryParse(_quantityEntry?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? Math.Max(1, value)
            : 1;

    private void NormalizeQuantity()
    {
        if (_quantityEntry is not null)
            _quantityEntry.Text = GetSelectedQuantity().ToString(CultureInfo.InvariantCulture);
    }

    private Task AdjustQuantity(int delta)
    {
        if (_quantityEntry is not null)
            _quantityEntry.Text = Math.Max(1, GetSelectedQuantity() + delta).ToString(CultureInfo.InvariantCulture);
        return Task.CompletedTask;
    }

    private string GetPaymentMethod() => _paymentMethod?.SelectedIndex switch
    {
        1 => "pos",
        2 => "cash&pos",
        _ => "cash"
    };

    private void SetHeading(string title, string subtitle)
    {
        WorkspaceTitle.Text = title;
        WorkspaceSubtitle.Text = subtitle;
        WorkspaceTitle.IsVisible = !string.IsNullOrWhiteSpace(title);
        WorkspaceSubtitle.IsVisible = !string.IsNullOrWhiteSpace(subtitle);
    }

    private void AddStatus(string text, bool isError = false)
    {
        var label = CreateLabel(text, 13, false, isError);
        Workspace.Children.Add(label);
    }

    private static Border CreateCard(View content)
    {
        var border = new Border
        {
            Padding = 18,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Content = content
        };
        border.SetAppThemeColor(
            Border.BackgroundColorProperty,
            (Color)Application.Current!.Resources["ThemeSurfaceLight"],
            (Color)Application.Current.Resources["ThemeSurfaceDark"]);
        var borderStroke = new SolidColorBrush();
        borderStroke.SetAppThemeColor(
            SolidColorBrush.ColorProperty,
            (Color)Application.Current!.Resources["ThemeBorderLight"],
            (Color)Application.Current.Resources["ThemeBorderDark"]);
        border.Stroke = borderStroke;
        var shadowBrush = new SolidColorBrush();
        shadowBrush.SetAppThemeColor(
            SolidColorBrush.ColorProperty,
            (Color)Application.Current!.Resources["ThemeShadowLight"],
            (Color)Application.Current.Resources["ThemeShadowDark"]);
        border.Shadow = new Shadow
        {
            Brush = shadowBrush,
            Radius = 10,
            Offset = new Point(0, 4),
            Opacity = 1
        };
        EEE.Components.UI.TailwindStyle.SetClasses(
            border,
            "rounded-2xl border border-accent/20 bg-gradient-to-br from-background/5 via-accent/10 to-accent-secondary/20 shadow-md shadow-accent/20");
        return border;
    }

    private static Label CreateLabel(string text, double size = 14, bool bold = false, bool isError = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            LineBreakMode = LineBreakMode.WordWrap
        };
        label.SetAppThemeColor(
            Label.TextColorProperty,
            (Color)Application.Current!.Resources[isError ? "ThemeDestructiveLight" : "ThemeForegroundLight"],
            (Color)Application.Current.Resources[isError ? "ThemeDestructiveDark" : "ThemeForegroundDark"]);
        return label;
    }

    private static Entry CreateEntry(string placeholder, Keyboard keyboard)
    {
        var entry = new Entry
        {
            Placeholder = placeholder,
            Keyboard = keyboard,
            HeightRequest = 42
        };
        entry.SetAppThemeColor(
            Entry.TextColorProperty,
            (Color)Application.Current!.Resources["ThemeForegroundLight"],
            (Color)Application.Current.Resources["ThemeForegroundDark"]);
        entry.SetAppThemeColor(
            Entry.PlaceholderColorProperty,
            (Color)Application.Current.Resources["ThemeMutedForegroundLight"],
            (Color)Application.Current.Resources["ThemeMutedForegroundDark"]);
        entry.SetAppThemeColor(
            Entry.BackgroundColorProperty,
            (Color)Application.Current.Resources["ThemeBackgroundLight"],
            (Color)Application.Current.Resources["ThemeBackgroundDark"]);
        return entry;
    }

    private static Button CreateActionButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[outline ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            Padding = new Thickness(12, 8),
            Margin = new Thickness(0, 0, 8, 0),
            MinimumHeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize10", 40)
        };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }

    private static VerticalStackLayout CreateFormField(string label, View field)
    {
        return new VerticalStackLayout
        {
            Spacing = 4,
            WidthRequest = 210,
            Margin = new Thickness(0, 0, 10, 8),
            Children = { CreateLabel(label, 12, true), field }
        };
    }

    private static Grid CreateReceiptTableRow(IReadOnlyList<string> values, bool isHeader = false)
    {
        var grid = new Grid
        {
            WidthRequest = ReceiptTableWidth,
            ColumnDefinitions =
            [
                new ColumnDefinition(44),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(60),
                new ColumnDefinition(125),
                new ColumnDefinition(125),
                new ColumnDefinition(54)
            ]
        };
        for (var index = 0; index < values.Count; index++)
        {
            var label = CreateLabel(values[index], isHeader ? 12 : 13, isHeader || values[index] == "Grand total");
            label.VerticalTextAlignment = TextAlignment.Center;
            label.HorizontalTextAlignment = index is 0 or 2 or 5 ? TextAlignment.Center : index > 2 ? TextAlignment.End : TextAlignment.Start;
            var cell = new Border
            {
                Padding = new Thickness(6, 8),
                StrokeThickness = 0.5,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 0 },
                Content = label
            };
            cell.SetAppThemeColor(
                Border.BackgroundColorProperty,
                (Color)Application.Current!.Resources[isHeader ? "ThemeSecondaryLight" : "ThemeSurfaceLight"],
                (Color)Application.Current.Resources[isHeader ? "ThemeSecondaryDark" : "ThemeSurfaceDark"]);
            var cellStroke = new SolidColorBrush();
            cellStroke.SetAppThemeColor(
                SolidColorBrush.ColorProperty,
                (Color)Application.Current!.Resources["ThemeBorderLight"],
                (Color)Application.Current.Resources["ThemeBorderDark"]);
            cell.Stroke = cellStroke;
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static string FormatMoney(double value) =>
        $"₦{value.ToString("N2", CultureInfo.GetCultureInfo("en-NG"))}";

    private static double ParseNumber(string? value) =>
        double.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number) && number >= 0
                ? number
                : 0;
}
