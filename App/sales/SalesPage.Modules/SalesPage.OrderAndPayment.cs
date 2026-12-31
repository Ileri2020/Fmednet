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

    private void EnsureReceiptCard()
    {
        if (_receiptCard is not null)
            return;

        _saleDate = new DatePicker { Date = DateTime.Today };
        _saleDate.DateSelected += (_, args) => { };
        _customerAutocomplete = new AutocompleteEntry("Walk-in Customer");
        _customerAutocomplete.MinimumQueryLength = 1;
        _customerAutocomplete.SetSuggestions(_customerNames);
        _customerAutocomplete.SetSuggestions(_customerNames);
        _customerAutocomplete.SuggestionSelected += (_, _) => _customerAutocomplete.DismissOptions();
        _paymentMethod = new Picker
        {
            Title = "Payment method",
            ItemsSource = new[] { "Cash", "POS", "Cash & POS" },
            SelectedIndex = 0
        };
        _paymentMethod.SelectedIndexChanged += (_, _) => UpdatePaymentFields();
        _cashPaid = CreateEntry("0.00", Keyboard.Numeric);
        _posPaid = CreateEntry("0.00", Keyboard.Numeric);
        _change = CreateEntry("0.00", Keyboard.Numeric);
        _change.IsReadOnly = true;
        _cashPaid.TextChanged += (_, _) => UpdateChange();
        _posPaid.TextChanged += (_, _) => UpdateChange();

        var details = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Start,
            HorizontalOptions = LayoutOptions.Fill
        };
        details.Children.Add(CreateFormField("Customer name (optional)", _customerAutocomplete));
        details.Children.Add(CreateFormField("Payment method", _paymentMethod));
        details.Children.Add(CreateFormField("Cash paid", _cashPaid));
        details.Children.Add(CreateFormField("POS payment", _posPaid));
        details.Children.Add(CreateFormField("Change", _change));

        var receiptGrid = new Grid
        {
            WidthRequest = ReceiptTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)]
        };
        receiptGrid.Children.Add(CreateReceiptTableRow(
            ["S/N", "Product", "Qty", "Unit price", "Total", ""], true));
        _receiptRows = new VerticalStackLayout { Spacing = 0 };
        var receiptRowsScroll = new ScrollView
        {
            Content = _receiptRows,
            MaximumHeightRequest = 340,
            VerticalScrollBarVisibility = ScrollBarVisibility.Always
        };
        Grid.SetRow(receiptRowsScroll, 1);
        receiptGrid.Children.Add(receiptRowsScroll);
        var receiptTable = new EEE.Components.UI.Table
        {
            BodyContent = receiptGrid,
            WidthRequest = ReceiptTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        var tableScroll = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = receiptTable,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        };

        _grandTotalLabel = CreateLabel(string.Empty, 18, true);
        _orderStatus = CreateLabel(string.Empty, 13);
        _saveOrderButton = CreateActionButton("Save", SaveOrderAsync);
        _newOrderButton = CreateActionButton("New order", StartNewOrder, outline: true);
        _newOrderButton.IsVisible = false;
        var footerActions = new FlexLayout
        {
            Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center
        };
        footerActions.Children.Add(CreateActionButton("Print", () =>
        {
            PrintReceipt();
            return Task.CompletedTask;
        }, outline: true));
        footerActions.Children.Add(_newOrderButton);
        footerActions.Children.Add(_saveOrderButton);

        _receiptCard = CreateCard(new VerticalStackLayout
        {
            Spacing = 14,
            Children =
            {
                CreateLabel("Customer order receipt", 20, true),
                CreateLabel("Review the items, enter payment details, then save once.", 13),
                CreateLabel("Sale date", 12, true),
                _saleDate,
                details,
                tableScroll,
                _grandTotalLabel,
                _orderStatus,
                footerActions
            }
        });
        Workspace.Children.Add(_receiptCard);
        UpdatePaymentFields();
    }

    private void RefreshReceiptTable()
    {
        if (_receiptRows is null)
            return;
        _receiptRows.Children.Clear();
        for (var index = 0; index < _orderItems.Count; index++)
        {
            var line = _orderItems[index];
            var row = CreateReceiptTableRow(
                [
                    (index + 1).ToString(CultureInfo.InvariantCulture),
                    line.ProductName,
                    line.Quantity.ToString(CultureInfo.InvariantCulture),
                    FormatMoney(line.UnitPrice),
                    FormatMoney(line.Total),
                    ""
                ]);
            if (!_isSaved)
            {
                foreach (var cell in row.Children.Take(5).OfType<View>())
                {
                    var editLine = new TapGestureRecognizer();
                    editLine.Tapped += (_, _) => SelectSalesLineForEdit(line);
                    cell.GestureRecognizers.Add(editLine);
                }
                var remove = CreateActionButton("×", () =>
                {
                    _orderItems.Remove(line);
                    if (ReferenceEquals(_editingOrderLine, line))
                    {
                        _editingOrderLine = null;
                        _selectedProduct = null;
                        _quantityEntry!.Text = "1";
                        UpdateSelectedProductCard();
                    }
                    if (_orderItems.Count == 0)
                        RemoveReceiptCard();
                    else
                        RefreshReceiptTable();
                    UpdateSelectedProductCard();
                    return Task.CompletedTask;
                }, outline: true);
                remove.FontSize = EEE.Components.UI.TailwindScale.Text("sm");
                var removeCell = new Border
                {
                    Padding = new Thickness(4),
                    StrokeThickness = 0.5,
                    Content = remove
                };
                row.Children.Remove(row.Children.Last());
                Grid.SetColumn(removeCell, 5);
                row.Children.Add(removeCell);
            }
            _receiptRows.Children.Add(row);
        }

        _receiptRows.Children.Add(CreateReceiptTableRow(
            ["", "", "", "Grand total", FormatMoney(OrderTotal), ""], true));
        _grandTotalLabel!.Text = $"Grand total: {FormatMoney(OrderTotal)}";
        UpdateChange();
        UpdateOrderControls();
    }

    private void SelectSalesLineForEdit(SalesOrderLine line)
    {
        if (_isSaved || _isSaving)
            return;
        _editingOrderLine = line;
        _selectedProduct = line.ProductName;
        _productAutocomplete?.DismissOptions();
        SetProductSearchText(string.Empty);
        if (_quantityEntry is not null)
            _quantityEntry.Text = line.Quantity.ToString(CultureInfo.InvariantCulture);
        UpdateSelectedProductCard();
    }

    private void UpdatePaymentFields()
    {
        if (_cashPaid is null || _posPaid is null)
            return;
        var method = GetPaymentMethod();
        if (_cashPaid.Parent is VerticalStackLayout cashField)
            cashField.IsVisible = method != "pos";
        if (_posPaid.Parent is VerticalStackLayout posField)
            posField.IsVisible = method != "cash";
        UpdateChange();
    }

    private void UpdateChange()
    {
        if (_change is null)
            return;
        if (_cashPaid is null || _posPaid is null || _orderItems.Count == 0)
        {
            _change.Text = string.Empty;
            return;
        }
        var paid = (GetPaymentMethod() == "pos" ? 0 : ParseNumber(_cashPaid.Text))
            + (GetPaymentMethod() == "cash" ? 0 : ParseNumber(_posPaid.Text));
        _change.Text = paid == 0 ? string.Empty : (paid - OrderTotal).ToString("N2", CultureInfo.InvariantCulture);
    }

    private async Task SaveOrderAsync()
    {
        if (_isSubmitting || _isSaving || _isSaved)
            return;
        if (_orderItems.Count == 0)
        {
            SetOrderStatus("Add at least one product before saving.", true);
            return;
        }
        if (!_catalogLoaded)
        {
            SetOrderStatus("The online product catalog is still loading. Please wait.", true);
            return;
        }

        var knownNames = new HashSet<string>(_productNames, StringComparer.OrdinalIgnoreCase);
        var unknown = _orderItems.Where(item => !knownNames.Contains(item.ProductName)).ToArray();
        if (unknown.Length > 0)
        {
            SetOrderStatus($"Cannot sell products missing from the database: {string.Join(", ", unknown.Select(item => item.ProductName))}", true);
            return;
        }

        var method = GetPaymentMethod();
        var cash = method == "pos" ? 0 : ParseNumber(_cashPaid?.Text);
        var pos = method == "cash" ? 0 : ParseNumber(_posPaid?.Text);
        var paid = cash + pos;
        if (paid + 0.005 < OrderTotal)
        {
            SetOrderStatus($"Full payment is required. Balance due: {FormatMoney(OrderTotal - paid)}.", true);
            return;
        }

        _isSubmitting = _isSaving = true;
        UpdateOrderControls();
        var isOffline = InventoryApi.IsOfflineInventoryMode;
        SetOrderStatus(isOffline ? "Saving sale on this device…" : "Saving sale to the online database…");
        var payload = new
        {
            date = new { date = (_saleDate?.Date ?? DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
            customerName = string.IsNullOrWhiteSpace(_customerAutocomplete?.Input.Text)
                ? (string?)null
                : _customerAutocomplete.Input.Text.Trim(),
            paymentMethod = method,
            cashPaid = cash,
            posPayment = pos,
            change = Math.Max(0, paid - OrderTotal),
            rows = _orderItems.Select((item, index) => new
            {
                sn = index + 1,
                productName = item.ProductName,
                pcsQty = item.Quantity,
                totalPcs = item.Quantity,
                wholesale = false,
                salesPrice = item.UnitPrice,
                price = item.UnitPrice,
                costPrice = item.CostPrice,
                total = item.Total
            }).ToArray()
        };

        try
        {
            string savedId;
            if (isOffline)
            {
                var offlinePayload = new
                {
                    date = payload.date,
                    sections = new[]
                    {
                        new
                        {
                            rows = payload.rows,
                            customerName = payload.customerName,
                            paymentMethod = payload.paymentMethod,
                            cashPaid = payload.cashPaid,
                            posPayment = payload.posPayment,
                            change = payload.change
                        }
                    }
                };
                savedId = await InventoryApi.QueueOfflineSaleAsync(offlinePayload);
            }
            else
            {
                savedId = (await InventoryApi.SendAsync<SalesSaveResult>(
                    PageLayout.ApiBaseUrl, HttpMethod.Post, "api/inventory/sales", payload)).Id;
            }
            _savedReceiptNumber = string.IsNullOrWhiteSpace(savedId)
                ? $"FM-{DateTimeOffset.Now:yyyyMMddHHmmssfff}"
                : $"FM-{savedId[^Math.Min(8, savedId.Length)..].ToUpperInvariant()}";
            _isSaved = true;
            foreach (var item in _orderItems)
            {
                if (_availability.TryGetValue(item.ProductName, out var available))
                    available.AvailablePieces -= item.Quantity;
            }
            RefreshReceiptTable();
            SetOrderStatus(isOffline
                ? $"Sale saved on this device and will sync when online. Receipt {_savedReceiptNumber}."
                : $"Sale saved successfully. Receipt {_savedReceiptNumber}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetOrderStatus(GetSalesOperationFailureMessage(exception, "save the sale"), true);
        }
        finally
        {
            _isSubmitting = _isSaving = false;
            UpdateOrderControls();
            UpdateSelectedProductCard();
        }
    }

    private void UpdateOrderControls()
    {
        var editable = !_isSaving && !_isSaved;
        if (_saveOrderButton is not null)
        {
            _saveOrderButton.IsEnabled = editable;
            _saveOrderButton.Text = _isSaving ? "Saving…" : _isSaved ? "Saved" : "Save";
        }
        if (_newOrderButton is not null)
            _newOrderButton.IsVisible = _isSaved;
        if (_paymentMethod is not null)
            _paymentMethod.IsEnabled = editable;
        if (_cashPaid is not null)
            _cashPaid.IsEnabled = editable;
        if (_posPaid is not null)
            _posPaid.IsEnabled = editable;
        if (_customerAutocomplete is not null)
            _customerAutocomplete.Input.IsEnabled = editable;
        if (_saleDate is not null)
            _saleDate.IsEnabled = editable;
        if (_addToSalesButton is not null)
            _addToSalesButton.IsEnabled = editable && _catalogLoaded;
    }

    private void SetOrderStatus(string text, bool isError = false)
    {
        if (_orderStatus is null)
        {
            AddStatus(text, isError);
            return;
        }
        _orderStatus.Text = text;
        _orderStatus.SetAppThemeColor(
            Label.TextColorProperty,
            isError
                ? (Color)Application.Current!.Resources["ThemeDestructiveLight"]
                : (Color)Application.Current!.Resources["ThemeMutedForegroundLight"],
            isError
                ? (Color)Application.Current!.Resources["ThemeDestructiveDark"]
                : (Color)Application.Current!.Resources["ThemeMutedForegroundDark"]);
    }

    private async Task StartNewOrder()
    {
        _orderItems.Clear();
        _editingOrderLine = null;
        _savedReceiptNumber = null;
        _isSaved = _isSaving = _isSubmitting = false;
        _selectedProduct = null;
        if (_productAutocomplete is not null)
            _productAutocomplete.Input.Text = string.Empty;
        if (_quantityEntry is not null)
            _quantityEntry.Text = "1";
        if (_customerAutocomplete is not null)
            _customerAutocomplete.Input.Text = string.Empty;
        if (_cashPaid is not null)
            _cashPaid.Text = string.Empty;
        if (_posPaid is not null)
            _posPaid.Text = string.Empty;
        if (_saleDate is not null)
            _saleDate.Date = DateTime.Today;
        RemoveReceiptCard();
        UpdateSelectedProductCard();
        await Task.CompletedTask;
    }

    private void RemoveReceiptCard()
    {
        if (_receiptCard is not null)
            Workspace.Children.Remove(_receiptCard);
        _receiptCard = null;
        _receiptRows = null;
        _grandTotalLabel = null;
        _orderStatus = null;
        _saveOrderButton = null;
        _newOrderButton = null;
        _saleDate = null;
        _paymentMethod = null;
        _cashPaid = null;
        _posPaid = null;
        _change = null;
        _customerAutocomplete = null;
    }
}
