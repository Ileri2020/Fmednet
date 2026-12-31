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

    private void RenderIndividualStockSelectedCard()
    {
        if (_individualStockSelectedHost is null)
            return;
        _individualStockSelectedHost.Children.Clear();
        var draft = _individualStockEntry;
        if (draft is null)
        {
            _individualStockCostEntry = null;
            _individualStockUnitCostEntry = null;
            _individualStockPiecesPriceEntry = null;
            _individualStockPackPriceEntry = null;
            _individualStockCartonPriceEntry = null;
            return;
        }

        var availability = FindIndividualStockAvailability(draft.ProductName);
        var onHand = availability?.AvailablePieces ?? availability?.AvailablePcs ?? 0;
        var priceModeToggle = CreateIndividualStockButton(draft.Wholesale ? "Wholesale" : "Retail", async () =>
        {
            draft.Wholesale = !draft.Wholesale;
            RenderIndividualStockSelectedCard();
            await Task.CompletedTask;
        });
        priceModeToggle.HorizontalOptions = LayoutOptions.Fill;
        SemanticProperties.SetDescription(
            priceModeToggle,
            $"Sales price mode: {(draft.Wholesale ? "wholesale" : "retail")}. Tap to switch.");

        var cartonToggle = CreateIndividualPackagingToggle(draft, isCarton: true);
        var packToggle = CreateIndividualPackagingToggle(draft, isCarton: false);
        var packagingOptions = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(4),
            Children = { cartonToggle, packToggle }
        };

        var costEntry = CreateIndividualStockEntry(
            "Total purchase cost (₦)", draft.CostPrice, Keyboard.Numeric, value =>
            {
                if (_isSyncingIndividualStockEntries)
                    return;
                draft.CostPrice = value;
                UpdateIndividualStockDerivedValues(draft, purchaseCostChanged: true);
            });
        var unitCostEntry = CreateIndividualStockEntry(
            "Unit cost (₦)", draft.UnitCostPrice, Keyboard.Numeric, value =>
            {
                if (_isSyncingIndividualStockEntries)
                    return;
                draft.UnitCostPrice = value;
                UpdateIndividualStockDerivedValues(draft, unitCostChanged: true);
            });
        _individualStockCostEntry = costEntry;
        _individualStockUnitCostEntry = unitCostEntry;

        var stockFields = CreateResponsiveStockInputGrid();
        stockFields.Children.Add(CreateIndividualStockEntry(
            "Loose pieces", draft.PiecesQty, Keyboard.Numeric, value =>
            {
                draft.PiecesQty = value;
                UpdateIndividualStockPreview(draft);
            }));
        stockFields.Children.Add(costEntry);
        stockFields.Children.Add(unitCostEntry);

        var salesPrices = CreateResponsiveStockInputGrid();
        salesPrices.Children.Add(priceModeToggle);
        var piecesPriceEntry = CreateIndividualStockEntry(
            draft.Wholesale ? "Wholesale piece price (₦)" : "Retail piece price (₦)",
            draft.Wholesale ? draft.WholesalePiecesPrice : draft.RetailPiecesPrice,
            Keyboard.Numeric, value =>
        {
            if (_isSyncingIndividualStockEntries)
                return;
            if (draft.Wholesale)
            {
                draft.WholesalePiecesPrice = value;
                draft.ManualWholesalePiecesPrice = true;
            }
            else
            {
                draft.RetailPiecesPrice = value;
                draft.ManualRetailPiecesPrice = true;
            }
        });
        _individualStockPiecesPriceEntry = piecesPriceEntry;
        salesPrices.Children.Add(piecesPriceEntry);
        var packPriceEntry = CreateIndividualStockEntry(
            draft.Wholesale ? "Wholesale pack price (₦)" : "Retail pack price (₦)",
            draft.Wholesale ? draft.WholesalePackPrice : draft.RetailPackPrice,
            Keyboard.Numeric, value =>
        {
            if (_isSyncingIndividualStockEntries)
                return;
            if (draft.Wholesale)
            {
                draft.WholesalePackPrice = value;
                draft.ManualWholesalePackPrice = true;
            }
            else
            {
                draft.RetailPackPrice = value;
                draft.ManualRetailPackPrice = true;
            }
        });
        _individualStockPackPriceEntry = packPriceEntry;
        salesPrices.Children.Add(packPriceEntry);
        var cartonPriceEntry = CreateIndividualStockEntry(
            draft.Wholesale ? "Wholesale carton price (₦)" : "Retail carton price (₦)",
            draft.Wholesale ? draft.WholesaleCartonPrice : draft.RetailCartonPrice,
            Keyboard.Numeric, value =>
        {
            if (_isSyncingIndividualStockEntries)
                return;
            if (draft.Wholesale)
            {
                draft.WholesaleCartonPrice = value;
                draft.ManualWholesaleCartonPrice = true;
            }
            else
            {
                draft.RetailCartonPrice = value;
                draft.ManualRetailCartonPrice = true;
            }
        });
        _individualStockCartonPriceEntry = cartonPriceEntry;
        salesPrices.Children.Add(cartonPriceEntry);

        var expiryEnabled = new CheckBox { IsChecked = draft.HasExpiry };
        var expiryDate = new DatePicker
        {
            Date = ParseDate(draft.Expiry) ?? DateTime.Today,
            IsEnabled = draft.HasExpiry
        };
        SetThemeColor(expiryDate, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        expiryEnabled.CheckedChanged += (_, args) =>
        {
            draft.HasExpiry = args.Value;
            expiryDate.IsEnabled = args.Value;
        };
        expiryDate.DateSelected += (_, args) =>
            draft.Expiry = args.NewDate.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var expiryToggle = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            VerticalOptions = LayoutOptions.Center,
            Children = { expiryEnabled, CreateLabel("Track expiry") }
        };
        var expiryFields = CreateResponsiveStockInputGrid();
        expiryFields.Children.Add(expiryToggle);
        expiryFields.Children.Add(expiryDate);

        var shelfNames = new List<string> { "Keep current shelf assignment" };
        shelfNames.AddRange(_individualStockShelves.Select(shelf => shelf.Name));
        var shelfPicker = new Picker
        {
            Title = "Shelf",
            ItemsSource = shelfNames,
            SelectedIndex = string.IsNullOrWhiteSpace(draft.ShelfId)
                ? 0
                : Math.Max(0, _individualStockShelves.FindIndex(shelf => shelf.Id == draft.ShelfId) + 1)
        };
        var shelfFields = CreateResponsiveStockInputGrid();
        shelfFields.Children.Add(shelfPicker);
        shelfPicker.SelectedIndexChanged += (_, _) =>
        {
            var index = shelfPicker.SelectedIndex - 1;
            draft.ShelfId = index >= 0 && index < _individualStockShelves.Count
                ? _individualStockShelves[index].Id
                : string.Empty;
        };

        _individualStockIncomingLabel = CreateLabel(
            $"Incoming quantity: {GetIndividualStockTotalPieces(draft):N0} pcs", 14, true);
        var addButton = CreateIndividualStockButton(
            _editingIndividualStockLine is null ? "Add product to purchase" : "Update product",
            AddIndividualStockLineAsync);
        var productHeader = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = TailwindScale.Space(2)
        };
        productHeader.Children.Add(CreateLabel(draft.ProductName, 20, true));
        var productImageButton = CreateProductImageButton(draft.ProductName);
        Grid.SetColumn(productImageButton, 1);
        productHeader.Children.Add(productImageButton);
        var nearestExpiry = availability?.ShortestExpiry ?? availability?.Expiry;
        var cardContent = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                productHeader,
                CreateLabel($"Current stock: {onHand:N0} pcs · Nearest expiry: {InventoryApi.DateText(nearestExpiry)}", 12),
                packagingOptions,
                CreateStockInputSection("Stock", stockFields),
                _individualStockIncomingLabel,
                CreateStockInputSection("Set sale", salesPrices),
                CreateStockInputSection("Expiry", expiryFields),
                CreateStockInputSection("Shelf", shelfFields),
                addButton
            }
        };
        _individualStockSelectedHost.Children.Add(CreateCard(cardContent));
        UpdateIndividualStockDerivedValues(draft);
    }

    private View CreateIndividualPackagingToggle(IndividualStockDraft draft, bool isCarton)
    {
        var toggle = new CheckBox
        {
            IsChecked = isCarton ? draft.CartonEnabled : draft.PackEnabled,
            VerticalOptions = LayoutOptions.Center
        };
        var label = CreateLabel(isCarton ? "Carton" : "Pack", 14, true);
        var edit = CreateIndividualStockButton("Edit", () =>
        {
            OpenIndividualPackagingDialog(draft, isCarton);
            return Task.CompletedTask;
        }, outline: true);
        edit.IsVisible = toggle.IsChecked;
        var toggleRow = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            VerticalOptions = LayoutOptions.Center,
            Children = { toggle, label, edit }
        };

        toggle.CheckedChanged += (_, args) =>
        {
            if (isCarton)
                draft.CartonEnabled = args.Value;
            else
                draft.PackEnabled = args.Value;
            draft.QuantityMode = draft.CartonEnabled || draft.PackEnabled
                ? "Packages (carton / pack / pcs)"
                : "Pieces";
            edit.IsVisible = args.Value;
            UpdateIndividualStockPreview(draft);
            if (args.Value)
                OpenIndividualPackagingDialog(draft, isCarton);
        };
        SemanticProperties.SetDescription(toggle, isCarton ? "Add cartons" : "Add packs");
        return toggleRow;
    }

    private void OpenIndividualPackagingDialog(IndividualStockDraft draft, bool isCarton)
    {
        ShowStockPackagingDialog(
            isCarton ? "Set carton quantities" : "Set pack quantities",
            isCarton,
            isCarton ? draft.CartonQty : draft.PackQty,
            draft.PacksPerCarton,
            draft.PiecesPerPack,
            (quantity, packsPerCarton, piecesPerPack) =>
            {
                if (isCarton)
                {
                    draft.CartonQty = quantity;
                    draft.PacksPerCarton = packsPerCarton;
                }
                else
                    draft.PackQty = quantity;
                draft.PiecesPerPack = piecesPerPack;
                draft.QuantityMode = draft.CartonEnabled || draft.PackEnabled
                    ? "Packages (carton / pack / pcs)"
                    : "Pieces";
                UpdateIndividualStockPreview(draft);
            });
    }

    private static EEE.Components.UI.TailwindGrid CreateResponsiveStockInputGrid() => new()
    {
        Columns = 2,
        MediumColumns = 3,
        LargeColumns = 4,
        Gap = TailwindScale.Space(2),
        RowGap = TailwindScale.Space(2),
        HorizontalOptions = LayoutOptions.Fill
    };

    private static VerticalStackLayout CreateStockInputSection(string title, View content)
    {
        var section = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        section.Children.Add(CreateLabel(title, 15, true));
        section.Children.Add(content);
        return section;
    }

    private Microsoft.Maui.Controls.Button CreateProductImageButton(string productName)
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
            _individualStockProductIds.TryGetValue(productName, out var productId);
            if (AppShell.Current?.SharedLayout is not { } sharedLayout)
            {
                AddMessage("Product image options are unavailable right now.", true);
                return;
            }
            await sharedLayout.OpenProductImageManagerAsync(productId ?? string.Empty, productName);
        };
        SemanticProperties.SetDescription(button, $"Add an image to {productName}");
        return button;
    }

    private Entry CreateIndividualStockEntry(
        string placeholder,
        string value,
        Keyboard keyboard,
        Action<string> update)
    {
        var entry = new Entry
        {
            Placeholder = placeholder,
            Keyboard = keyboard,
            Text = value,
            MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120),
            BackgroundColor = Colors.Transparent
        };
        entry.HorizontalOptions = LayoutOptions.Fill;
        SetThemeColor(entry, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        entry.TextChanged += (_, args) => update(args.NewTextValue ?? string.Empty);
        return entry;
    }
}
