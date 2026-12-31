using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage
{

    private async Task RenderHistoryAsync()
    {
        var from = string.Empty;
        var to = string.Empty;
        if (!string.Equals(_path, "all", StringComparison.OrdinalIgnoreCase))
        {
            var range = _path.Split("_to_", StringSplitOptions.None);
            from = range[0];
            to = range.Length > 1 ? range[1] : from;
        }

        var dates = CreateDateRangeInputs(from, to);
        Workspace.Children.Add(dates.View);
        Workspace.Children.Add(CreateButton("Apply date range", async () =>
        {
            var start = dates.From.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var end = dates.To.Date.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            await PageLayout.NavigateToAsync($"/stock/{start}_to_{end}");
        }));

        var query = string.IsNullOrWhiteSpace(from) ? string.Empty : $"&from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
        var loading = AddLoadingCards(4);
        var stocks = await InventoryApi.GetAsync<List<InventoryStockRecord>>(PageLayout.ApiBaseUrl, $"api/inventory/stock?history=true{query}");
        RemoveLoadingCards(loading);
        Workspace.Children.Add(CreateLabel($"{stocks.Count} purchases · Total {InventoryApi.MoneyText(stocks.Sum(item => item.Total ?? 0))}", 16, true));
        if (stocks.Count == 0)
        {
            AddMessage("No stock purchases found for this date range.");
            return;
        }

        var isAdmin = string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase);
        var rows = new VerticalStackLayout { Spacing = 0, WidthRequest = StockHistoryTableWidth };
        var header = CreateStockHistoryTableRow();
        var headings = new[] { "Date", "Company name", "Rep name", "Total", "Amount paid", "Balance", "Approval", "Actions" };
        for (var index = 0; index < headings.Length; index++)
        {
            var label = CreateLabel(headings[index], 12, true);
            label.HorizontalTextAlignment = TextAlignment.Center;
            AddStockTableCell(header, label, index, true);
        }
        rows.Children.Add(header);
        foreach (var stock in stocks)
        {
            var row = CreateStockHistoryTableRow();
            AddStockTableCell(row, CreateLabel(InventoryApi.DateText(stock.Date ?? stock.RangeFrom)), 0);
            AddStockTableCell(row, CreateLabel(EmptyAsDash(stock.CompanyName)), 1);
            AddStockTableCell(row, CreateLabel(EmptyAsDash(stock.RepName)), 2);
            AddStockTableCell(row, CreateLabel(InventoryApi.MoneyText(stock.Total)), 3);
            AddStockTableCell(row, CreateLabel(InventoryApi.MoneyText(stock.AmountPaid)), 4);
            AddStockTableCell(row, CreateLabel((stock.AmountPaid ?? 0) >= (stock.Total ?? 0)
                ? "✓"
                : InventoryApi.MoneyText(stock.Balance)), 5);
            AddStockTableCell(row, CreateLabel(
                string.Equals(stock.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase) ? "Pending" : "Approved",
                12,
                true), 6);
            var actions = new HorizontalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children = { }
            };
            actions.Children.Add(CreateButton("View", async () =>
                await PageLayout.NavigateToAsync($"/stock/purchase/{Uri.EscapeDataString(stock.Id)}")));
            if (isAdmin)
            {
                if (string.Equals(stock.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase))
                    actions.Children.Add(CreateButton("Approve", async () => await ApprovePurchaseAsync(stock.Id)));
                actions.Children.Add(CreateButton("Delete", async () => await DeletePurchaseAsync(stock.Id)));
            }
            AddStockTableCell(row, actions, 7);
            rows.Children.Add(row);
        }
        var table = new EEE.Components.UI.Table
        {
            BodyContent = rows,
            WidthRequest = StockHistoryTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        });
    }

    private async Task DeletePurchaseAsync(string id)
    {
        var confirmed = await DisplayAlertAsync("Delete purchase", "Delete this saved stock purchase?", "Delete", "Cancel");
        if (!confirmed)
            return;
        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Delete,
                $"api/inventory/stock/{Uri.EscapeDataString(id)}", null);
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to delete purchase", exception.Message, "OK");
        }
    }

    private async Task ApprovePurchaseAsync(string id)
    {
        var confirmed = await DisplayAlertAsync(
            "Approve stock purchase",
            "Make this staff-submitted stock available for counting and sales?",
            "Approve",
            "Cancel");
        if (!confirmed)
            return;
        try
        {
            await InventoryApi.SendAsync<Dictionary<string, bool>>(
                PageLayout.ApiBaseUrl,
                HttpMethod.Post,
                $"api/inventory/stock/{Uri.EscapeDataString(id)}/approve",
                new { });
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to approve stock purchase", exception.Message, "OK");
        }
    }

    private static Grid CreateStockHistoryTableRow() =>
        new()
        {
            WidthRequest = StockHistoryTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto)],
            ColumnDefinitions = [new ColumnDefinition(130), new ColumnDefinition(175), new ColumnDefinition(175),
                new ColumnDefinition(130), new ColumnDefinition(130), new ColumnDefinition(130), new ColumnDefinition(120),
                new ColumnDefinition(290)],
            ColumnSpacing = 0
        };

    private async Task RenderPurchaseAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            AddMessage("A stock purchase ID is required.", true);
            return;
        }
        var purchase = await InventoryApi.GetAsync<InventoryStockRecord>(PageLayout.ApiBaseUrl, $"api/inventory/stock/{Uri.EscapeDataString(id)}");
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1.5),
            Children =
            {
                CreateLabel($"Purchase date: {InventoryApi.DateText(purchase.Date)}"),
                CreateLabel($"Supplier: {EmptyAsDash(purchase.CompanyName.Length == 0 ? purchase.Stocks.FirstOrDefault()?.CompanyName : purchase.CompanyName)} · Rep: {EmptyAsDash(purchase.RepName.Length == 0 ? purchase.Stocks.FirstOrDefault()?.RepName : purchase.RepName)}"),
                CreateLabel($"Approval: {(string.Equals(purchase.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase) ? "Pending" : "Approved")}"),
                CreateLabel($"Total: {InventoryApi.MoneyText(purchase.Total)} · Paid: {InventoryApi.MoneyText(purchase.AmountPaid)}"),
                CreateLabel($"Balance: {InventoryApi.MoneyText((purchase.Total ?? 0) - (purchase.AmountPaid ?? 0))}", 16, true)
            }
        }));
        foreach (var row in purchase.Stocks)
        {
            Workspace.Children.Add(CreateCard(new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    CreateLabel(row.ProductName, 16, true),
                    CreateLabel($"{row.TotalPcs.GetValueOrDefault():N0} pcs · Cost {InventoryApi.MoneyText(row.CostPrice)}"),
                    CreateLabel($"Retail: pc {InventoryApi.MoneyText(row.PcsSalesPrice)} · pack {InventoryApi.MoneyText(row.PackSalesPrice)} · carton {InventoryApi.MoneyText(row.CartonSalesPrice)}"),
                    CreateLabel($"Expiry: {InventoryApi.DateText(row.Expiry)}")
                }
            }));
        }
        if (string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(purchase.ApprovalStatus, "pending", StringComparison.OrdinalIgnoreCase))
                Workspace.Children.Add(CreateButton("Approve stock purchase", async () => await ApprovePurchaseAsync(purchase.Id)));
            Workspace.Children.Add(CreateButton("Edit purchase", async () => await PageLayout.NavigateToAsync($"/stock?edit={Uri.EscapeDataString(purchase.Id)}")));
        }
    }
}
