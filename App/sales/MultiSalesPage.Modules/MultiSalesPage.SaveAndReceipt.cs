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
}
