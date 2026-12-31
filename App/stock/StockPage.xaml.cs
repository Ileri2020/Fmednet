using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage : RoutedView, IQueryAttributable
{
    private readonly Dictionary<string, List<Microsoft.Maui.IView>> _stockModeViews = new(StringComparer.Ordinal);
    private bool _stockModeContentReady;
    private const double StockTableWidth = 1875;
    private const double StockHistoryTableWidth = 1280;
    private const double StockCountTableWidth = 1420;
    private const int StockCountPageSize = 75;
    private readonly List<StockLineEditor> _stockEditors = [];
    private readonly Dictionary<string, Entry> _countEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Entry> _countExpiryEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Label> _countDifferenceLabels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, InventoryStockPrice> _stockPricing = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _stockProductNames = [];
    private List<InventoryCompany> _stockCompanies = [];
    private Label? _stockTotalLabel;
    private Label? _stockBalanceLabel;
    private Entry? _amountPaidEntry;
    private Button? _stockAddRowButton;
    private EEE.Components.UI.AutocompleteEntry? _stockCompanyAutocomplete;
    private EEE.Components.UI.AutocompleteEntry? _individualStockCompanyAutocomplete;
    private EEE.Components.UI.TailwindGrid? _stockSupplierFields;
    private VerticalStackLayout? _stockCompanyField;
    private VerticalStackLayout? _stockRepresentativeField;
    private string _path = string.Empty;
    private string? _editId;
    private DateTime _selectedDate = DateTime.Today;
    private DateTime? _rangeTo;
    private List<InventoryCountProduct> _countProducts = [];
    private List<InventoryShelf> _countShelves = [];
    private VerticalStackLayout? _countRows;
    private Entry? _countSearch;
    private Picker? _countShelfFilter;
    private Picker? _countSaveShelf;
    private Picker? _countSort;
    private Label? _countPageStatus;
    private int _countPage = 1;
    private int _renderVersion;

    public StockPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += (_, _) =>
        {
            UtilityApi.RouteDataChanged -= OnStockRouteDataChanged;
            UtilityApi.RouteDataChanged += OnStockRouteDataChanged;
        };
        Unloaded += (_, _) => UtilityApi.RouteDataChanged -= OnStockRouteDataChanged;
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

























































































































    private sealed class StockLineEditor
    {
        public Entry Product { get; init; } = new();
        public EEE.Components.UI.AutocompleteEntry ProductAutocomplete { get; init; } = new("Product name");
        public Label SerialNumber { get; init; } = new();
        public CheckBox Carton { get; init; } = new();
        public CheckBox Pack { get; init; } = new();
        public Entry CartonQty { get; init; } = new();
        public Entry PacksPerCarton { get; init; } = new();
        public Entry PackQty { get; init; } = new();
        public Entry PiecesPerPack { get; init; } = new();
        public Entry Pieces { get; init; } = new();
        public Label TotalPieces { get; init; } = new();
        public Entry Cost { get; init; } = new();
        public Entry PiecesRate { get; init; } = new();
        public Label PreviousRate { get; init; } = new();
        public CheckBox UsePreviousRate { get; init; } = new();
        public Label PreviousPiecesPrice { get; init; } = new();
        public CheckBox UsePreviousPiecesPrice { get; init; } = new();
        public Label PreviousPackPrice { get; init; } = new();
        public CheckBox UsePreviousPackPrice { get; init; } = new();
        public Label PreviousCartonPrice { get; init; } = new();
        public CheckBox UsePreviousCartonPrice { get; init; } = new();
        public CheckBox Wholesale { get; init; } = new();
        public Entry PiecesPrice { get; init; } = new();
        public Entry PackPrice { get; init; } = new();
        public Entry CartonPrice { get; init; } = new();
        public Entry Expiry { get; init; } = new();
        public Grid Row { get; set; } = new();
        public string? CostBeforePreviousRate { get; set; }
        public bool IsUpdatingCost { get; set; }
        public bool IsUpdatingRate { get; set; }
        public bool IsEditingRate { get; set; }
        public bool SuppressPackagingDialog { get; set; }
        public bool IsUpdatingSuggestions { get; set; }
        public bool IsManualPriceEdit { get; set; }
        public string LastProductName { get; set; } = string.Empty;
        public bool ManualPiecesPrice { get; set; }
        public bool ManualPackPrice { get; set; }
        public bool ManualCartonPrice { get; set; }
    }
}
