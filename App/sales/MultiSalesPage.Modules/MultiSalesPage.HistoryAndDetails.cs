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

    private async Task RenderHistoryAsync(string mode)
    {
        var from = string.Empty;
        var to = string.Empty;
        if (mode == "daily")
        {
            if (!string.IsNullOrWhiteSpace(_queryFrom) && !string.IsNullOrWhiteSpace(_queryTo))
            {
                from = _queryFrom;
                to = _queryTo;
                var rangeInputs = CreateDateRangeInputs(from, to);
                Workspace.Children.Add(rangeInputs.View);
                Workspace.Children.Add(CreateButton("Apply date range", async () =>
                    await NavigateWithinSalesAsync($"/multisales/daily?from={rangeInputs.From.Date:yyyy-MM-dd}&to={rangeInputs.To.Date:yyyy-MM-dd}")));
            }
            else
            {
                from = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                to = from;
                var datePicker = new DatePicker { Date = _selectedDate };
                datePicker.DateSelected += async (_, args) =>
                {
                    _selectedDate = args.NewDate.GetValueOrDefault().Date;
                    await NavigateWithinSalesAsync($"/multisales/daily?date={_selectedDate:yyyy-MM-dd}");
                };
                Workspace.Children.Add(datePicker);
            }
        }
        else if (_path != "all")
        {
            var dateParts = _path.Split("_to_", StringSplitOptions.None);
            from = dateParts[0];
            to = dateParts.Length > 1 ? dateParts[1] : from;
        }

        if (mode == "range")
        {
            var rangeInputs = CreateDateRangeInputs(from, to);
            Workspace.Children.Add(rangeInputs.View);
            Workspace.Children.Add(CreateButton("Apply date range", async () =>
            {
                var start = rangeInputs.From.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var end = rangeInputs.To.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                await NavigateWithinSalesAsync($"/multisales/{start}_to_{end}");
            }));
        }

        var query = string.IsNullOrWhiteSpace(from) ? string.Empty : $"?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
        var loading = AddSkeletonCards(4);
        var sales = await InventoryApi.GetAsync<List<InventorySaleRecord>>(PageLayout.ApiBaseUrl, $"api/inventory/sales{query}");
        foreach (var skeleton in loading)
            Workspace.Children.Remove(skeleton);
        var total = sales.Sum(sale => sale.Total ?? sale.Rows.Sum(row => row.Amount ?? row.Total ?? 0));
        Workspace.Children.Add(CreateLabel($"{sales.Count} transactions · Total {InventoryApi.MoneyText(total)}", 16, true));
        if (sales.Count == 0)
        {
            AddMessage("No sales found for this date range.");
            return;
        }

        foreach (var sale in sales)
        {
            var detail = new VerticalStackLayout { Spacing = TailwindScale.Space(1) };
            detail.Children.Add(CreateLabel((sale.CustomerName.Length == 0 ? "Sale" : sale.CustomerName), 17, true));
            detail.Children.Add(CreateLabel($"{InventoryApi.DateText(sale.Date ?? sale.RangeFrom)} · {sale.Rows.Count} products · {InventoryApi.MoneyText(sale.Total)}"));
            detail.Children.Add(CreateLabel($"Payment: {(string.IsNullOrWhiteSpace(sale.PaymentMethod) ? "—" : sale.PaymentMethod)} · Staff: {(string.IsNullOrWhiteSpace(sale.StaffName) ? "—" : sale.StaffName)}"));
            Workspace.Children.Add(CreateCard(detail));
            Workspace.Children.Add(CreateButton("Print receipt", () =>
            {
                ShowReceiptPreview(sale);
                return Task.CompletedTask;
            }));
            Workspace.Children.Add(CreateButton("View sale", async () => await NavigateWithinSalesAsync($"/multisales/view/{Uri.EscapeDataString(sale.Id)}")));
        }
    }

    private async Task RenderSaleDetailAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            AddMessage("A sale ID is required.", true);
            return;
        }
        var loading = AddSkeletonCards(3);
        var sale = await InventoryApi.GetAsync<InventorySaleRecord>(PageLayout.ApiBaseUrl, $"api/inventory/sales/{Uri.EscapeDataString(id)}");
        foreach (var skeleton in loading)
            Workspace.Children.Remove(skeleton);
        var date = sale.Date ?? sale.RangeFrom;
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1.5),
            Children =
            {
                CreateLabel($"Date: {InventoryApi.DateText(date)}"),
                CreateLabel($"Customer: {(string.IsNullOrWhiteSpace(sale.CustomerName) ? sale.Sales.FirstOrDefault()?.CustomerName : sale.CustomerName)}"),
                CreateLabel($"Staff: {sale.StaffName}"),
                CreateLabel($"Payment: {sale.PaymentMethod}"),
                CreateLabel($"Cash: {InventoryApi.MoneyText(sale.CashPaid)} · POS: {InventoryApi.MoneyText(sale.PosPayment)}"),
                CreateLabel($"Change: {InventoryApi.MoneyText(sale.Change)} · Total: {InventoryApi.MoneyText(sale.Total)}", 16, true)
            }
        }));
        foreach (var row in sale.Sales)
            Workspace.Children.Add(CreateCard(new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    CreateLabel(row.ProductName, 16, true),
                    CreateLabel($"{row.TotalPcs ?? row.Qty ?? 0:N0} pcs × {InventoryApi.MoneyText(row.SalesPrice ?? row.Price)} = {InventoryApi.MoneyText(row.Total)}")
                }
            }));
        if (string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase))
            Workspace.Children.Add(CreateButton("Edit sale", async () => await NavigateWithinSalesAsync($"/multisales?edit={Uri.EscapeDataString(sale.Id)}")));
    }

    private async Task RenderUnstockedAsync()
    {
        var loading = AddSkeletonCards(4);
        var report = await InventoryApi.GetAsync<InventoryUnstockedReport>(PageLayout.ApiBaseUrl, "api/inventory/products/unstocked-sales");
        foreach (var skeleton in loading)
            Workspace.Children.Remove(skeleton);
        Workspace.Children.Add(CreateLabel($"{report.Rows.Count} unstocked sale rows · {report.LossRows.Count} loss rows", 16, true));
        foreach (var row in report.Rows)
        {
            Workspace.Children.Add(CreateCard(new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    CreateLabel(row.ProductName, 16, true),
                    CreateLabel($"{InventoryApi.DateText(row.Date)} · Qty {row.Quantity.GetValueOrDefault():N0} · {InventoryApi.MoneyText(row.Amount)}")
                }
            }));
        }
        if (report.Rows.Count == 0)
            AddMessage("No unstocked sales were found.");
    }
}
