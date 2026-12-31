using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Maui.ApplicationModel;
using EEE.Components.Utility;
using Microsoft.Maui.Storage;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class DatabaseMigrationPage : RoutedView
{
    private const int PageSize = 30;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };
    private static readonly MigrationSection[] Sections =
    [
        new("shopkite", "Shopkite inventory migration"),
        new("shopkite-sales", "Shopkite sales records import"),
        new("linkage", "Products linkage"),
        new("products", "Products import"),
        new("categories", "Categories import"),
        new("doYouKnow", "Do You Know import"),
        new("packs", "Pack sales import"),
        new("quality", "Products missing an image or price")
    ];

    private readonly Dictionary<string, bool> _transferOptions = new(StringComparer.Ordinal)
    {
        ["includeImages"] = true,
        ["includeDescription"] = true,
        ["includePrice"] = false,
        ["includeActiveIngredients"] = false,
        ["includeHealthConcerns"] = false,
        ["includeUses"] = false,
        ["includeSpecifications"] = false,
        ["includeBrand"] = false
    };
    private readonly HashSet<string> _selectedIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _selectedLinks = new(StringComparer.Ordinal);
    private List<MigrationOption> _legacyCategories = [];
    private List<MigrationOption> _categories = [];
    private List<MigrationItem> _items = [];
    private List<MigrationLink> _links = [];
    private Picker? _sectionPicker;
    private Entry? _searchEntry;
    private Picker? _categoryPicker;
    private Button? _csvImportButton;
    private CancellationTokenSource? _loadRecordsCancellation;
    private Entry? _thresholdEntry;
    private VerticalStackLayout? _sectionBody;
    private VerticalStackLayout? _results;
    private Label? _status;
    private Label? _selectionCount;
    private Button? _importButton;
    private FileResult? _selectedCsv;
    private string _section = "shopkite";
    private string _categoryId = string.Empty;
    private int _page = 1;
    private int _total;
    private int _similarityThreshold = 40;
    private bool _isAdmin;
    private bool _busy;
    private bool _lookupsLoaded;
    private bool _lookupsLoading;

    public DatabaseMigrationPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

















































































    private sealed record MigrationSection(string Key, string Title);

    private sealed class LookupResponse
    {
        public List<MigrationOption> Categories { get; set; } = [];
        public List<MigrationOption> LegacyCategories { get; set; } = [];
    }

    private sealed class MigrationOption
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Title { get; set; }
    }

    private sealed class MigrationItem
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? CategoryTag { get; set; }
        public string? Fact { get; set; }
        public string? Advice { get; set; }
        public bool Active { get; set; }
        public string[] Images { get; set; } = [];
        public string[] ProductIds { get; set; } = [];
        public double? Price { get; set; }
        public double Similarity { get; set; }
        public MigrationOption? Category { get; set; }
        [JsonIgnore]
        public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Title ?? string.Empty : Name;
    }

    private sealed class MigrationLink
    {
        public MigrationItem Product { get; set; } = new();
        public List<MigrationItem> Matches { get; set; } = [];
    }
}
