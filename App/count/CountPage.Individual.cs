using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using AutocompleteEntry = EEE.Components.UI.AutocompleteEntry;
using AppButton = EEE.Components.UI.Button;
using AppDropdownMenu = EEE.Components.UI.DropdownMenu;
using AppButtonSize = EEE.Components.UI.ButtonSize;
using AppButtonVariant = EEE.Components.UI.ButtonVariant;
using TailwindScale = EEE.Components.UI.TailwindScale;
using AppFlexLayout = EEE.Components.UI.TailwindFlexLayout;
using AppFlexItems = EEE.Components.UI.TailwindItems;
using AppFlexJustify = EEE.Components.UI.TailwindJustify;

namespace EEE.ClientApp.Pages;

public partial class CountPage
{
    private const string NewCountTableOption = "Start a new table";
    private readonly List<IndividualCountDraft> _individualDraftLines = [];
    private readonly Dictionary<string, List<string>> _individualBarcodeProducts = new(StringComparer.Ordinal);
    private readonly List<StockCountHistorySummary> _savedCountTables = [];
    private string _activeCountMode = "individual";
    private string _individualTableNameValue = string.Empty;
    private string _individualQuantityMode = "Pieces";
    private string _individualPiecesValue = string.Empty;
    private string _individualCartonsValue = string.Empty;
    private string _individualPacksValue = string.Empty;
    private string _individualLoosePiecesValue = string.Empty;
    private bool _individualAutoExpected;
    private bool _individualCardHasUncommittedChanges;
    private bool _isUpdatingIndividualSearch;
    private bool _isLoadingCountTemplate;
    private bool _countStockSourceEnabled;
    private string _countStockSearchText = string.Empty;
    private string _countStockCompanyName = string.Empty;
    private string _countStockRepName = string.Empty;
    private string _countStockAmountPaid = string.Empty;
    private List<string> _countUnstockedProductNames = [];
    private List<InventoryProductSnapshot> _countCatalogProducts = [];
    private readonly List<CountStockDraft> _countStockLines = [];
    private CountStockDraft? _countStockDraft;
    private List<StockCountProduct> _individualProducts = [];
    private StockCountProduct? _selectedIndividualProduct;
    private IndividualCountDraft? _editingIndividualLine;
    private AutocompleteEntry? _individualProductSearch;
    private Entry? _individualTableNameEntry;
    private Picker? _savedTablePicker;
    private Picker? _insertBeforePicker;
    private Picker? _individualQuantityModePicker;
    private CheckBox? _individualAutoExpectedCheckBox;
    private Entry? _individualPiecesEntry;
    private Entry? _individualCartonsEntry;
    private Entry? _individualPacksEntry;
    private Entry? _individualLoosePiecesEntry;
    private Label? _individualComparisonLabel;
    private VerticalStackLayout? _individualSelectedCardHost;
    private VerticalStackLayout? _individualLinesHost;
    private AppDropdownMenu? _tableTemplateDropdown;
    private AppButton? _tableTemplateTrigger;
    private Border? _individualCountedTableCard;
    private AppButton? _individualSaveButton;
    private AutocompleteEntry? _countStockSearch;
    private AppButton? _countStockNewProductButton;
    private VerticalStackLayout? _countStockDraftHost;
    private VerticalStackLayout? _countStockLinesHost;
    private Border? _countStockTableCard;
    private Entry? _countStockCompanyEntry;
    private Entry? _countStockRepEntry;
    private Entry? _countStockAmountPaidEntry;
    private Label? _countStockTotalLabel;
    private bool _isSavingCountStock;





































































































    private sealed class IndividualCountDraft(StockCountProduct product, int? countedPcs)
    {
        public StockCountProduct Product { get; set; } = product;
        public int? CountedPcs { get; set; } = countedPcs;
    }



    private sealed class CountStockDraft
    {
        public string ProductName { get; set; } = string.Empty;
        public bool IsNewProduct { get; set; }
        public bool Carton { get; set; }
        public string CartonQty { get; set; } = string.Empty;
        public string PacksPerCarton { get; set; } = string.Empty;
        public bool Pack { get; set; }
        public string PackQty { get; set; } = string.Empty;
        public string PcsCount { get; set; } = string.Empty;
        public string PcsQty { get; set; } = string.Empty;
        public string CostPrice { get; set; } = string.Empty;
        public bool Wholesale { get; set; }
        public string CartonSalesPrice { get; set; } = string.Empty;
        public string PackSalesPrice { get; set; } = string.Empty;
        public string PcsSalesPrice { get; set; } = string.Empty;
        public string Expiry { get; set; } = string.Empty;
    }

    private sealed class CountBarcodeProduct
    {
        public string Name { get; set; } = string.Empty;
        public string? Barcode { get; set; }
    }
}
