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

    private Microsoft.Maui.Controls.Button CreateStockModeButton(string text, string mode)
    {
        var button = new Microsoft.Maui.Controls.Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[
                _activeStockMode == mode ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            HeightRequest = 38,
            MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize28", 112),
            CornerRadius = 6,
            HorizontalOptions = LayoutOptions.Start,
            AutomationId = mode,
            Margin = 0
        };
        button.Clicked += (_, _) =>
        {
            if (_activeStockMode == mode
                && string.IsNullOrWhiteSpace(_path)
                && string.IsNullOrWhiteSpace(_editId))
                return;

            var user = CommerceSessionState.CurrentUser;
            if (user is null
                || (!string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(user.Role, "staff", StringComparison.OrdinalIgnoreCase)))
            {
                _ = RenderAsync();
                return;
            }

            var previousMode = _activeStockMode;
            _activeStockMode = mode;
            _path = string.Empty;
            _editId = null;
            _rangeTo = null;
            UpdateStockModeButtonStyles();
            var renderVersion = ++_renderVersion;
            AccessLoading.IsVisible = false;
            Workspace.IsVisible = true;
            if (_stockModeContentReady)
                _stockModeViews[previousMode] = Workspace.Children.ToList();
            Workspace.Children.Clear();
            AddHeading(GetPageTitle(), $"Connected to the {AppEnvironment.Name} inventory service.");
            AddNavigation();
            if (_stockModeViews.TryGetValue(mode, out var cachedViews))
            {
                foreach (var view in cachedViews)
                    Workspace.Children.Add(view);
                _stockModeContentReady = true;
            }
            else
            {
                _stockModeContentReady = false;
                _ = RenderSelectedStockModeAsync(renderVersion);
            }
        };
        return button;
    }

    private void UpdateStockModeButtonStyles()
    {
        if (WorkspaceNavigation.Content is not ScrollView { Content: HorizontalStackLayout links })
            return;
        foreach (var button in links.Children.OfType<Microsoft.Maui.Controls.Button>())
        {
            var mode = button.AutomationId;
            if (mode is not ("individual" or "multi"))
                continue;
            button.Style = (Style)Application.Current!.Resources[
                _activeStockMode == mode ? "ThemeButtonOutline" : "ThemeButtonPrimary"];
        }
    }

    private Task RenderIndividualStockFormAsync(int renderVersion)
    {
        var companyAutocomplete = new AutocompleteEntry("Supplier company");
        _individualStockCompanyAutocomplete = companyAutocomplete;
        _individualStockCompany = companyAutocomplete.Input;
        companyAutocomplete.SetSuggestions(_stockCompanies.Select(company => company.CompanyName));
        var representative = new Entry { Placeholder = "Supplier representative" };
        _individualStockRepresentative = representative;
        var amountPaid = NumberEntry("Amount paid");
        _individualStockAmountPaid = amountPaid;
        foreach (var entry in new[] { _individualStockCompany, representative, amountPaid })
        {
            entry.BackgroundColor = Colors.Transparent;
            SetThemeColor(entry, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        }
        companyAutocomplete.SuggestionSelected += (_, selectedCompany) =>
        {
            var match = _stockCompanies.FirstOrDefault(item =>
                string.Equals(item.CompanyName, selectedCompany, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(match?.RepName))
                representative.Text = match.RepName;
        };
        companyAutocomplete.Input.TextChanged += (_, _) =>
        {
            var match = _stockCompanies.FirstOrDefault(item =>
                string.Equals(item.CompanyName, companyAutocomplete.Input.Text?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrWhiteSpace(representative.Text) && !string.IsNullOrWhiteSpace(match?.RepName))
                representative.Text = match.RepName;
        };
        amountPaid.TextChanged += (_, _) => UpdateIndividualStockTotals();

        var datePicker = new DatePicker { Date = _selectedDate, MaximumDate = DateTime.Today.AddYears(2) };
        SetThemeColor(datePicker, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        datePicker.DateSelected += (_, args) => _selectedDate = args.NewDate.GetValueOrDefault().Date;

        var supplierGrid = new EEE.Components.UI.TailwindGrid
        {
            Gap = TailwindScale.Space(3),
            RowGap = TailwindScale.Space(3),
            HorizontalOptions = LayoutOptions.Center
        };
        EEE.Components.UI.TailwindStyle.SetClasses(supplierGrid, "w-full max-w-3xl mx-auto grid-cols-1 md:grid-cols-2 gap-3");
        supplierGrid.Children.Add(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Supplier", 13, true), companyAutocomplete }
        });
        supplierGrid.Children.Add(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Representative", 13, true), representative }
        });

        var dateAndPayment = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = EEE.Components.UI.TailwindItems.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        dateAndPayment.Children.Add(new VerticalStackLayout
        {
            MinimumWidthRequest = 150,
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Purchase date", 13, true), datePicker }
        });
        dateAndPayment.Children.Add(new VerticalStackLayout
        {
            MinimumWidthRequest = 150,
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Amount paid", 13, true), amountPaid }
        });
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            Children = { CreateLabel("Purchase details", 17, true), supplierGrid, dateAndPayment }
        }));

        _individualStockSearch = new AutocompleteEntry("Type a database product name");
        _individualStockSearch.MinimumQueryLength = 1;
        _individualStockSearch.SetSuggestions(_stockProductNames);
        _individualStockSearch.SuggestionSelected += (_, productName) => SelectIndividualStockProduct(productName);
        _individualStockSearch.Input.TextChanged += (_, args) =>
        {
            if (_isUpdatingIndividualStockSearch || _individualStockEntry is null)
                return;
            if (!string.Equals(args.NewTextValue?.Trim(), _individualStockEntry.ProductName, StringComparison.OrdinalIgnoreCase))
            {
                _individualStockEntry = null;
                _editingIndividualStockLine = null;
                RenderIndividualStockSelectedCard();
            }
        };
        _individualStockSearch.WidthRequest = 300;
        _individualStockSearch.MinimumWidthRequest = 300;
        var searchRow = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Justify = EEE.Components.UI.TailwindJustify.Center,
            Items = EEE.Components.UI.TailwindItems.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        searchRow.Children.Add(_individualStockSearch);
        var scanButton = CreateIndividualStockButton("Scan barcode", OpenStockBarcodeDialogAsync, outline: true);
        scanButton.MinimumWidthRequest = 110;
        scanButton.HorizontalOptions = LayoutOptions.Start;
        searchRow.Children.Add(scanButton);
        Workspace.Children.Add(CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                CreateLabel("Select product", 16, true),
                searchRow,
                CreateLabel("Only products in the shared database catalog can be added.", 12)
            }
        }));

        _individualStockSelectedHost = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(_individualStockSelectedHost);
        RenderIndividualStockSelectedCard();

        _individualStockLinesHost = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        _individualStockTotalLabel = CreateLabel("Total: ₦0", 16, true);
        _individualStockBalanceLabel = CreateLabel("Balance: ₦0");
        _individualStockSaveButton = CreateIndividualStockButton("Save purchase", SaveIndividualStockAsync);
        var paymentSummary = new EEE.Components.UI.TailwindFlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Gap = TailwindScale.Space(2),
            Items = EEE.Components.UI.TailwindItems.Center,
            Children = { _individualStockTotalLabel, _individualStockBalanceLabel }
        };
        _individualStockTotalLabel.MinimumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize30", 120);
        _individualStockBalanceLabel.MinimumWidthRequest = 150;
        _individualStockOrderCard = CreateCard(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            Children =
            {
                CreateLabel("Products in this purchase", 18, true),
                _individualStockLinesHost,
                paymentSummary,
                _individualStockSaveButton
            }
        });
        Workspace.Children.Add(_individualStockOrderCard);
        RenderIndividualStockLines();
        UpdateIndividualStockTotals();
        _ = LoadIndividualStockReferenceDataInBackgroundAsync(renderVersion);
        return Task.CompletedTask;
    }
}
