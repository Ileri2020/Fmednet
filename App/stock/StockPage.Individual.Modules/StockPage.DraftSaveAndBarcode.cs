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
}
