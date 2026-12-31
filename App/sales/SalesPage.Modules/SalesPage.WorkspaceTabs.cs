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

    private void BuildQuickSalesWorkspace()
    {
        BuildSalesTabTriggers();
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                CreateLabel($"{AppEnvironment.Name} · Point of sale", 12, true),
                CreateLabel("Quick sales", 24, true),
                CreateLabel("Only products in the online database can be sold.", 13)
            }
        }));

        _productAutocomplete = new AutocompleteEntry("Type a product name from the database");
        _productAutocomplete.MinimumQueryLength = 1;
        _productAutocomplete.SuggestionLabelSelector = GetProductSuggestionLabel;
        _productAutocomplete.SuggestionSelected += (_, name) => SelectProduct(name);
        _productAutocomplete.Input.TextChanged += (_, args) =>
        {
            if (!_isUpdatingProductSearch
                && _selectedProduct is not null
                && !string.Equals(args.NewTextValue?.Trim(), _selectedProduct, StringComparison.OrdinalIgnoreCase))
            {
                _selectedProduct = null;
                UpdateSelectedProductCard();
            }
        };
        _productAutocomplete.WidthRequest = 300;
        _productAutocomplete.MinimumWidthRequest = 300;
        var searchRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Justify = AppFlexJustify.Center,
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        searchRow.Children.Add(_productAutocomplete);
        var scanButton = new AppButton
        {
            Text = "Scan barcode",
            Variant = AppButtonVariant.Outline,
            Size = AppButtonSize.Small,
            CornerRadius = 0,
            ButtonPadding = new Thickness(12, 6),
            HorizontalOptions = LayoutOptions.Start,
            Command = new Command(async () => await OpenBarcodeDialog())
        };
        scanButton.MinimumWidthRequest = 110;
        searchRow.Children.Add(scanButton);
        _productSearchCard = CreateCard(new VerticalStackLayout
        {
            Spacing = 10,
            Children = { searchRow }
        });
        Workspace.Children.Add(_productSearchCard);

        _selectedProductName = CreateLabel(string.Empty, 20, true);
        _selectedUnitPrice = CreateLabel(string.Empty, 20, true);
        _selectedTotalPrice = CreateLabel(string.Empty, 24, true);
        _remainingStockText = CreateLabel(string.Empty, 13);
        _quantityEntry = CreateEntry("1", Keyboard.Numeric);
        _quantityEntry.HorizontalTextAlignment = TextAlignment.Center;
        _quantityEntry.HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize10", 40);
        _quantityEntry.Margin = 0;
        _quantityEntry.TextChanged += (_, _) => UpdateSelectedProductCard();
        _quantityEntry.Completed += (_, _) => NormalizeQuantity();
        _remainingStockButton = new Button
        {
            Text = _showRemainingStock ? "◉" : "○",
            Style = (Style)Application.Current!.Resources["ThemeButtonGhost"],
            WidthRequest = 38,
            HeightRequest = 38,
            Padding = 0,
            Margin = 0,
            CornerRadius = 19,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Center
        };
        SemanticProperties.SetDescription(
            _remainingStockButton,
            _showRemainingStock ? "Hide remaining stock" : "Show remaining stock");
        _remainingStockButton.Clicked += (_, _) =>
        {
            _showRemainingStock = !_showRemainingStock;
            Preferences.Default.Set(ShowRemainingStorageKey, _showRemainingStock);
            UpdateSelectedProductCard();
        };
        _addToSalesButton = CreateActionButton("Add to sales list", AddSelectedProductToOrder);
        var decreaseQuantity = CreateActionButton("−", () => AdjustQuantity(-1), outline: true);
        decreaseQuantity.WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize9", 36);
        decreaseQuantity.MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize8", 32);
        decreaseQuantity.Padding = 0;
        decreaseQuantity.Margin = 0;
        var quantityControls = new Grid
        {
            ColumnDefinitions =
            [
                new ColumnDefinition(36),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(36)
            ],
            ColumnSpacing = 4,
            HorizontalOptions = LayoutOptions.Fill
        };
        quantityControls.Children.Add(decreaseQuantity);
        Grid.SetColumn(_quantityEntry, 1);
        quantityControls.Children.Add(_quantityEntry);
        var increaseQuantity = CreateActionButton("+", () => AdjustQuantity(1), outline: true);
        increaseQuantity.WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize9", 36);
        increaseQuantity.MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize8", 32);
        increaseQuantity.Padding = 0;
        increaseQuantity.Margin = 0;
        Grid.SetColumn(increaseQuantity, 2);
        quantityControls.Children.Add(increaseQuantity);

        var priceField = new VerticalStackLayout
        {
            MinimumWidthRequest = 110,
            Spacing = 2,
            Children = { CreateLabel("Unit sale price", 12), _selectedUnitPrice }
        };
        var quantityField = new VerticalStackLayout
        {
            MinimumWidthRequest = 170,
            Spacing = 2,
            Children = { CreateLabel("Quantity", 12, true), quantityControls }
        };
        var totalField = new VerticalStackLayout
        {
            MinimumWidthRequest = 110,
            Spacing = 2,
            HorizontalOptions = LayoutOptions.End,
            Children = { CreateLabel("Total price", 12, true), _selectedTotalPrice }
        };
        FlexLayout.SetGrow(priceField, 1);
        FlexLayout.SetGrow(quantityField, 1);
        FlexLayout.SetGrow(totalField, 1);
        var priceAndQuantityRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(3),
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { priceField, quantityField, totalField }
        };
        var remainingStockRow = new AppFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = AppFlexItems.Center,
            HorizontalOptions = LayoutOptions.Fill,
            Children = { _remainingStockText, _remainingStockButton }
        };
        _remainingStockText.MinimumWidthRequest = 150;
        FlexLayout.SetGrow(_remainingStockText, 1);
        var selectedHeader = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = 8
        };
        var productImageButton = CreateProductImageButton();
        selectedHeader.Children.Add(_selectedProductName);
        Grid.SetColumn(productImageButton, 1);
        selectedHeader.Children.Add(productImageButton);
        var selectedLayout = new VerticalStackLayout
        {
            Spacing = 10,
            Children = { selectedHeader, priceAndQuantityRow, remainingStockRow, _addToSalesButton }
        };
        _selectedProductCard = CreateCard(selectedLayout);
        _selectedProductCard.IsVisible = false;
        UpdateSelectedProductCard();
    }

    private void BuildSalesTabTriggers()
    {
        SalesTabTriggers.Children.Clear();
        _quickSalesTabButton = CreateSalesTabButton("Quick sales", isMultisales: false);
        _multiSalesTabButton = CreateSalesTabButton("Multisales", isMultisales: true);
        SalesTabTriggers.Children.Add(_quickSalesTabButton);
        SalesTabTriggers.Children.Add(_multiSalesTabButton);
        AddSalesActionButton("Today's sales", $"/multisales/daily?date={DateTime.Today:yyyy-MM-dd}");
        AddSalesActionButton("View sales", "/multisales/all");
        AddSalesActionButton("Unstocked", "/multisales/unstocked");
        SalesTabTriggerScroll.IsVisible = true;
        SalesTabTriggers.IsVisible = true;

        _multiSalesTab ??= new MultiSalesPage();
        _multiSalesTab.ConfigureEmbeddedNavigation(NavigateSalesTabAsync);
        if (!ReferenceEquals(MultiSalesHost.Content, _multiSalesTab))
            MultiSalesHost.Content = _multiSalesTab;

        SetActiveSalesTab(_isMultisalesTabActive);
    }

    private void AddSalesActionButton(string text, string path)
    {
        var button = CreateActionButton(text, async () => await NavigateSalesTabAsync(path));
        button.MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize28", 112);
        button.HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize10", 40);
        SalesTabTriggers.Children.Add(button);
    }

    private Button CreateSalesTabButton(string text, bool isMultisales)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[
                _isMultisalesTabActive == isMultisales ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize28", 112),
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize10", 40),
            CornerRadius = 8
        };
        button.Clicked += (_, _) => SetActiveSalesTab(isMultisales);
        return button;
    }

    private void SetActiveSalesTab(bool showMultisales)
    {
        _isMultisalesTabActive = showMultisales;
        SalesScroll.IsVisible = !showMultisales;
        MultiSalesHost.IsVisible = showMultisales;
        _multiSalesTab?.SetEmbeddedActive(showMultisales && _isSalesRouteActive);
        if (_quickSalesTabButton is not null)
            _quickSalesTabButton.Style = (Style)Application.Current!.Resources[
                showMultisales ? "ThemeButtonPrimary" : "ThemeButtonOutline"];
        if (_multiSalesTabButton is not null)
            _multiSalesTabButton.Style = (Style)Application.Current!.Resources[
                showMultisales ? "ThemeButtonOutline" : "ThemeButtonPrimary"];
    }

    private async Task NavigateSalesTabAsync(string path)
    {
        var querySeparator = path.IndexOf('?');
        var route = (querySeparator >= 0 ? path[..querySeparator] : path).Trim('/');
        if (string.Equals(route, "sales", StringComparison.OrdinalIgnoreCase))
        {
            SetActiveSalesTab(false);
            return;
        }

        if (string.Equals(route, "multisales", StringComparison.OrdinalIgnoreCase)
            || route.StartsWith("multisales/", StringComparison.OrdinalIgnoreCase))
        {
            var query = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var subPath = route.Length > "multisales".Length
                ? route["multisales/".Length..]
                : string.Empty;
            if (subPath.Length > 0)
                query["path"] = WebUtility.UrlDecode(subPath);

            if (querySeparator >= 0)
            {
                foreach (var part in path[(querySeparator + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var pair = part.Split('=', 2);
                    query[WebUtility.UrlDecode(pair[0])] =
                        pair.Length > 1 ? WebUtility.UrlDecode(pair[1]) : string.Empty;
                }
            }

            _multiSalesTab?.ApplyQueryAttributes(query);
            SetActiveSalesTab(true);
            return;
        }

        await PageLayout.NavigateToAsync(path);
    }
}
