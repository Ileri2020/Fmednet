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

public partial class SalesPage : RoutedView
{
    private const string ShowRemainingStorageKey = "futuremed-sales-show-remaining-stock";
    private const double ReceiptTableWidth = 760;
    private readonly Dictionary<string, InventorySalePricing> _stockPricing = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _catalogPrices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _productIdsByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SalesAvailabilityItem> _availability = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _barcodeProducts = new(StringComparer.Ordinal);
    private readonly List<SalesOrderLine> _orderItems = [];
    private List<string> _productNames = [];
    private List<string> _customerNames = [];
    private AutocompleteEntry? _productAutocomplete;
    private AutocompleteEntry? _customerAutocomplete;
    private Border? _selectedProductCard;
    private Border? _productSearchCard;
    private Label? _selectedProductName;
    private Label? _selectedUnitPrice;
    private Label? _selectedTotalPrice;
    private Label? _remainingStockText;
    private Button? _remainingStockButton;
    private Entry? _quantityEntry;
    private Button? _addToSalesButton;
    private Border? _receiptCard;
    private VerticalStackLayout? _receiptRows;
    private Label? _grandTotalLabel;
    private Label? _orderStatus;
    private DatePicker? _saleDate;
    private Picker? _paymentMethod;
    private Entry? _cashPaid;
    private Entry? _posPaid;
    private Entry? _change;
    private Button? _saveOrderButton;
    private Button? _newOrderButton;
    private Button? _quickSalesTabButton;
    private Button? _multiSalesTabButton;
    private MultiSalesPage? _multiSalesTab;
    private string? _selectedProduct;
    private SalesOrderLine? _editingOrderLine;
    private string? _savedReceiptNumber;
    private bool _isMultisalesTabActive;
    private bool _isSalesRouteActive;
    private bool _showRemainingStock = Preferences.Default.Get(ShowRemainingStorageKey, true);
    private bool _isSaving;
    private bool _isSaved;
    private bool _isSubmitting;
    private bool _catalogLoaded;
    private bool _isUpdatingProductSearch;
    private bool _isRefreshingAfterSignIn;
    private bool _refreshAfterSignInRequested;

    public SalesPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ReceiptPreview.Navigated += (_, args) =>
        {
            ReceiptPrintButton.IsEnabled = args.Result == WebNavigationResult.Success;
            if (args.Result != WebNavigationResult.Success)
            {
                ReceiptPrintStatus.Text = "The receipt preview could not be loaded.";
                ReceiptPrintStatus.IsVisible = true;
            }
        };
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }



































































































    private double OrderTotal => _orderItems.Sum(item => item.Total);























    private sealed class SalesCatalogProduct
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public double Price { get; set; }
        public string? Barcode { get; set; }
    }

    private sealed class SalesAvailabilityItem
    {
        public string ProductName { get; set; } = string.Empty;
        public double AvailablePieces { get; set; }
    }

    private sealed class SalesSaveResult
    {
        public string Id { get; set; } = string.Empty;
    }

    private sealed class SalesOrderLine(string productName, int quantity, double unitPrice, double? costPrice)
    {
        public string ProductName { get; } = productName;
        public int Quantity { get; set; } = quantity;
        public double UnitPrice { get; } = unitPrice;
        public double? CostPrice { get; } = costPrice;
        public double Total => Quantity * UnitPrice;
    }
}
