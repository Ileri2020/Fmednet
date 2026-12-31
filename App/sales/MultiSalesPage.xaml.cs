using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text;
using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class MultiSalesPage : RoutedView, IQueryAttributable
{
    private const double SalesTableWidth = 1175;
    private readonly List<SaleLineEditor> _lineEditors = [];
    private readonly Dictionary<string, InventorySalePricing> _stockPricing = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _saleProductNames = [];
    private bool _saleCatalogLoaded;
    private string _path = string.Empty;
    private string? _editId;
    private string? _saleId;
    private string? _queryFrom;
    private string? _queryTo;
    private DateTime _selectedDate = DateTime.Today;
    private DateTime? _rangeTo;
    private int _renderVersion;
    private string? _afterReceiptNavigation;
    private Button? _saleAddRowButton;
    private Func<string, Task>? _embeddedNavigation;

    public MultiSalesPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ReceiptDialog.Dismissed += async (_, _) => await FinishReceiptFlowAsync();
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





























































#if INVENTORY_LOCAL_DB

#endif

























































    private sealed class SaleLineEditor
    {
        public Entry Product { get; init; } = new();
        public EEE.Components.UI.AutocompleteEntry ProductAutocomplete { get; init; } = new("Product name");
        public CheckBox Carton { get; } = new() { HorizontalOptions = LayoutOptions.Center };
        public Entry CartonQuantity { get; init; } = new();
        public CheckBox Pack { get; } = new() { HorizontalOptions = LayoutOptions.Center };
        public Entry PackQuantity { get; init; } = new();
        public Entry Quantity { get; init; } = new();
        public Entry TotalPcs { get; init; } = new();
        public Entry Price { get; init; } = new();
        public Entry Total { get; init; } = new();
        public Label SerialNumber { get; set; } = new();
        public Grid Row { get; set; } = new();
        public Label? TotalSalesLabel { get; set; }
        public string LastProductName { get; set; } = string.Empty;
        public double PacksPerCarton { get; set; } = 1;
        public double PcsCount { get; set; } = 1;
        public bool IsSettingPrice { get; set; }
        public bool HasManualPrice { get; set; }
    }

    private sealed record ReceiptLine(string ProductName, string Quantity, double UnitPrice, double Total);
}
