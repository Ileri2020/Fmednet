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
    private readonly Dictionary<string, List<string>> _individualStockBarcodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _individualStockProductIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IndividualStockDraft> _individualStockDrafts = [];
    private readonly List<InventoryProductAvailability> _individualStockAvailability = [];
    private readonly List<InventoryShelf> _individualStockShelves = [];
    private string _activeStockMode = "individual";
    private IndividualStockDraft? _individualStockEntry;
    private IndividualStockDraft? _editingIndividualStockLine;
    private AutocompleteEntry? _individualStockSearch;
    private Entry? _individualStockCompany;
    private Entry? _individualStockRepresentative;
    private Entry? _individualStockAmountPaid;
    private Entry? _individualStockCostEntry;
    private Entry? _individualStockUnitCostEntry;
    private Entry? _individualStockPiecesPriceEntry;
    private Entry? _individualStockPackPriceEntry;
    private Entry? _individualStockCartonPriceEntry;
    private VerticalStackLayout? _individualStockSelectedHost;
    private VerticalStackLayout? _individualStockLinesHost;
    private Border? _individualStockOrderCard;
    private AppButton? _individualStockSaveButton;
    private Label? _individualStockTotalLabel;
    private Label? _individualStockBalanceLabel;
    private Label? _individualStockIncomingLabel;
    private bool _isUpdatingIndividualStockSearch;
    private bool _isSyncingIndividualStockEntries;
    private bool _isSavingIndividualStock;







































































    private sealed class IndividualStockDraft
    {
        public string ProductName { get; set; } = string.Empty;
        public string QuantityMode { get; set; } = "Pieces";
        public bool CartonEnabled { get; set; }
        public bool PackEnabled { get; set; }
        public string CartonQty { get; set; } = string.Empty;
        public string PackQty { get; set; } = string.Empty;
        public string PiecesQty { get; set; } = string.Empty;
        public string PacksPerCarton { get; set; } = string.Empty;
        public string PiecesPerPack { get; set; } = string.Empty;
        public string CostPrice { get; set; } = string.Empty;
        public string UnitCostPrice { get; set; } = string.Empty;
        public bool IsUnitCostManual { get; set; }
        public string RetailPiecesPrice { get; set; } = string.Empty;
        public string RetailPackPrice { get; set; } = string.Empty;
        public string RetailCartonPrice { get; set; } = string.Empty;
        public string WholesalePiecesPrice { get; set; } = string.Empty;
        public string WholesalePackPrice { get; set; } = string.Empty;
        public string WholesaleCartonPrice { get; set; } = string.Empty;
        public bool ManualRetailPiecesPrice { get; set; }
        public bool ManualRetailPackPrice { get; set; }
        public bool ManualRetailCartonPrice { get; set; }
        public bool ManualWholesalePiecesPrice { get; set; }
        public bool ManualWholesalePackPrice { get; set; }
        public bool ManualWholesaleCartonPrice { get; set; }
        public bool Wholesale { get; set; }
        public bool HasExpiry { get; set; }
        public string Expiry { get; set; } = string.Empty;
        public string ShelfId { get; set; } = string.Empty;

        public IndividualStockDraft Copy() => (IndividualStockDraft)MemberwiseClone();
    }

    private sealed class StockBarcodeProduct
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public string? Barcode { get; set; }
    }
}
