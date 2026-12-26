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

    private async Task RenderAsync()
    {
        Workspace.Children.Clear();
        AddText("Database migration", TailwindScale.Text("3xl"), bold: true);
        AddText("Move inventory and catalog data from Shopkite and the previous database. Legacy data is read from the configured old MongoDB; prices are excluded unless you explicitly enable them.");
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            _isAdmin = string.Equals(user?.Role, "admin", StringComparison.OrdinalIgnoreCase);
            if (!_isAdmin)
            {
                AddText("Administrator access is required.", TailwindScale.Text("base"), bold: true, error: true);
                Workspace.Children.Add(CreateButton("Open my account", () => PageLayout.NavigateToAsync("/account"), outline: true));
                return;
            }

            _sectionPicker = new Picker { Title = "Choose a migration section", ItemsSource = Sections.Select(section => section.Title).ToList() };
            _sectionPicker.SelectedIndex = Array.FindIndex(Sections, section => section.Key == _section);
            _sectionPicker.SelectedIndexChanged += OnSectionChanged;
            Workspace.Children.Add(_sectionPicker);

            _sectionBody = new VerticalStackLayout { Spacing = TailwindScale.Space(3) };
            Workspace.Children.Add(_sectionBody);
            BuildSection();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddText($"Migration service unavailable: {exception.Message}", error: true);
        }
    }

    private void OnSectionChanged(object? sender, EventArgs args)
    {
        if (_sectionPicker?.SelectedIndex is not int index || index < 0 || index >= Sections.Length)
            return;
        _section = Sections[index].Key;
        _page = 1;
        _categoryId = string.Empty;
        _selectedIds.Clear();
        _selectedLinks.Clear();
        _selectedCsv = null;
        BuildSection();
    }

    private void BuildSection()
    {
        if (_sectionBody is null)
            return;

        _sectionBody.Children.Clear();
        _searchEntry = null;
        _categoryPicker = null;
        _results = null;
        _selectionCount = null;
        _importButton = null;
        _csvImportButton = null;
        _status = new Label { IsVisible = false, FontSize = 13 };
        _sectionBody.Children.Add(_status);
        switch (_section)
        {
            case "shopkite":
                BuildCsvSection(
                    "Import every Shopkite CSV row into the inventory schema. Re-imported rows are skipped safely; selling and cost prices are excluded unless enabled.",
                    "Choose Shopkite inventory CSV",
                    "Import inventory",
                    "shopkite",
                    includePriceOption: true);
                break;
            case "shopkite-sales":
                BuildCsvSection(
                    "Import Shopkite sales as paid in-store receipts. Re-uploading the same report will not create duplicate receipts.",
                    "Choose Shopkite sales CSV",
                    "Import sales",
                    "shopkite-sales",
                    includePriceOption: false);
                break;
            case "linkage":
                BuildLinkageSection();
                break;
            case "quality":
                BuildListSection(isQuality: true);
                break;
            default:
                BuildListSection(isQuality: false);
                break;
        }
    }

    private void BuildCsvSection(
        string description,
        string pickTitle,
        string importTitle,
        string endpointSection,
        bool includePriceOption)
    {
        if (_sectionBody is null)
            return;
        AddTextTo(_sectionBody, description);

        var fileLabel = new Label { Text = _selectedCsv?.FileName ?? "No CSV selected", LineBreakMode = LineBreakMode.TailTruncation };
        var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        actions.Children.Add(CreateButton(pickTitle, async () => await SelectCsvAsync(pickTitle, fileLabel), outline: true));
        _csvImportButton = CreateButton(importTitle, async () => await ImportCsvAsync(endpointSection), enabled: _selectedCsv is not null);
        actions.Children.Add(_csvImportButton);
        _sectionBody.Children.Add(actions);
        _sectionBody.Children.Add(fileLabel);

        if (includePriceOption)
            _sectionBody.Children.Add(CreateOption("Import selling and cost prices from this CSV (disabled by default).", "includePrice"));
    }

    private async Task SelectCsvAsync(string pickerTitle, Label fileLabel)
    {
        try
        {
            var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = pickerTitle });
            if (file is null)
                return;
            if (!string.Equals(Path.GetExtension(file.FileName), ".csv", StringComparison.OrdinalIgnoreCase))
            {
                _selectedCsv = null;
                fileLabel.Text = "No CSV selected";
                if (_csvImportButton is not null)
                    _csvImportButton.IsEnabled = false;
                SetStatus("Choose a .csv file.", error: true);
                return;
            }

            _selectedCsv = file;
            fileLabel.Text = file.FileName;
            if (_csvImportButton is not null)
                _csvImportButton.IsEnabled = !_busy;
            SetStatus(string.Empty);
        }
        catch (Exception exception) when (exception is InvalidOperationException or FeatureNotSupportedException or PermissionException)
        {
            SetStatus($"Could not open the file picker: {exception.Message}", error: true);
        }
    }

    private async Task ImportCsvAsync(string endpointSection)
    {
        if (_selectedCsv is null)
        {
            SetStatus("Choose a CSV file first.", error: true);
            return;
        }

        SetBusy(true);
        try
        {
            var uri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, $"api/admin/database-migration?section={endpointSection}");
            var fields = endpointSection == "shopkite"
                ? new Dictionary<string, string> { ["importPrices"] = _transferOptions["includePrice"].ToString().ToLowerInvariant() }
                : new Dictionary<string, string>();
            using var response = await UtilityApi.SendFileAsync(HttpMethod.Post, uri, _selectedCsv, fields);
            var result = await UtilityApi.ReadJsonAsync<JsonElement>(response.Content, JsonOptions);
            var imported = GetCount(result, "imported");
            var skipped = GetCount(result, "skipped");
            SetStatus($"Imported {imported}; skipped {skipped}.");
            var extraMessages = new List<string>();
            if (endpointSection == "shopkite")
            {
                var preserved = GetCount(result, "preservedWithoutStock");
                if (preserved > 0)
                    extraMessages.Add($"Preserved {preserved} source-only rows.");
                if (TryGetBoolean(result, "pricesImported", out var pricesImported) && !pricesImported)
                    extraMessages.Add("CSV prices were not imported.");
                if (TryGetBoolean(result, "sourceCreatedDatesAvailable", out var createdDates) && !createdDates
                    || TryGetBoolean(result, "sourceModifiedDatesAvailable", out var modifiedDates) && !modifiedDates)
                    extraMessages.Add("CSV creation/modification dates were unavailable; database defaults were used.");
            }
            if (TryGetStrings(result, "unmatchedProducts", out var unmatched) && unmatched.Length > 0)
                extraMessages.Add($"Unmatched sale products: {string.Join(", ", unmatched.Take(5))}.");
            if (TryGetStrings(result, "errors", out var errors) && errors.Length > 0)
                extraMessages.Add(string.Join(" ", errors.Take(3)));
            if (extraMessages.Count > 0)
                SetStatus($"Imported {imported}; skipped {skipped}. {string.Join(" ", extraMessages)}", error: TryGetStrings(result, "errors", out errors) && errors.Length > 0);
            _selectedCsv = null;
            BuildSection();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException or IOException)
        {
            SetStatus($"CSV import failed: {exception.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void BuildListSection(bool isQuality)
    {
        if (_sectionBody is null)
            return;
        var description = _section switch
        {
            "products" => "Select legacy products to import. Categories are created when needed; product prices are never copied.",
            "categories" => "Import legacy categories that do not already exist in the current database.",
            "doYouKnow" => "Import legacy pharmacy facts and advice. Existing titles are skipped.",
            "packs" => "Import legacy Health Packs and any referenced products that are not already mapped.",
            "quality" => "Review destination products missing an image or price and update them inline.",
            _ => string.Empty
        };
        AddTextTo(_sectionBody, description);

        var filters = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = TailwindScale.Space(2) };
        _searchEntry = new Entry { Placeholder = "Search by name...", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
        filters.Children.Add(_searchEntry);
        if (_section == "products" || isQuality)
        {
            _categoryPicker = new Picker
            {
                Title = "All categories",
                ItemsSource = (isQuality ? _categories : _legacyCategories).Select(item => item.Name).Prepend("All categories").ToList(),
                WidthRequest = 240
            };
            _categoryPicker.SelectedIndexChanged += (_, _) =>
            {
                var items = isQuality ? _categories : _legacyCategories;
                var selectedIndex = _categoryPicker.SelectedIndex - 1;
                _categoryId = selectedIndex >= 0 && selectedIndex < items.Count ? items[selectedIndex].Id : string.Empty;
            };
            Grid.SetColumn(_categoryPicker, 1);
            filters.Children.Add(_categoryPicker);
        }
        _sectionBody.Children.Add(filters);
        if (_section is "products" or "quality")
            _ = LoadLookupsForFiltersAsync();
        _sectionBody.Children.Add(CreateButton("Search", async () =>
        {
            _page = 1;
            await LoadRecordsAsync();
        }, outline: true));

        if (_section == "products")
            _sectionBody.Children.Add(CreateTransferOptions(showPrice: false));

        _results = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        _sectionBody.Children.Add(_results);
        _selectionCount = new Label();
        _sectionBody.Children.Add(_selectionCount);

        if (!isQuality)
        {
            var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
            actions.Children.Add(CreateButton("Clear selection", () =>
            {
                _selectedIds.Clear();
                UpdateSelectionCount();
                RenderRecords();
                return Task.CompletedTask;
            }, outline: true));
            _importButton = CreateButton("Import selected", ImportSelectedAsync, enabled: false);
            actions.Children.Add(_importButton);
            _sectionBody.Children.Add(actions);
        }

        var pager = new HorizontalStackLayout { Spacing = TailwindScale.Space(2), HorizontalOptions = LayoutOptions.End };
        pager.Children.Add(CreateButton("Previous", async () =>
        {
            if (_page > 1)
            {
                _page--;
                await LoadRecordsAsync();
            }
        }, outline: true));
        pager.Children.Add(CreateButton("Next", async () =>
        {
            if (_page * PageSize < _total)
            {
                _page++;
                await LoadRecordsAsync();
            }
        }, outline: true));
        _sectionBody.Children.Add(pager);
        _ = LoadRecordsAsync();
    }

    private void BuildLinkageSection()
    {
        if (_sectionBody is null)
            return;
        AddTextTo(_sectionBody, "Match incomplete Shopkite Inventory products with legacy products. Select one candidate per destination product; a source product can only be linked once.");

        var filters = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)], ColumnSpacing = TailwindScale.Space(2) };
        _searchEntry = new Entry { Placeholder = "Search Shopkite product names...", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
        filters.Children.Add(_searchEntry);
        var thresholdRow = new HorizontalStackLayout { Spacing = TailwindScale.Space(1), VerticalOptions = LayoutOptions.Center };
        thresholdRow.Children.Add(new Label { Text = "Similarity %" , VerticalOptions = LayoutOptions.Center });
        _thresholdEntry = new Entry
        {
            Text = _similarityThreshold.ToString(CultureInfo.InvariantCulture),
            Keyboard = Keyboard.Numeric,
            WidthRequest = 76
        };
        thresholdRow.Children.Add(_thresholdEntry);
        Grid.SetColumn(thresholdRow, 1);
        filters.Children.Add(thresholdRow);
        _sectionBody.Children.Add(filters);
        _sectionBody.Children.Add(CreateTransferOptions(showPrice: true));
        _sectionBody.Children.Add(CreateButton("Search matches", async () =>
        {
            if (!int.TryParse(_thresholdEntry?.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var threshold)
                || threshold is < 0 or > 100)
            {
                SetStatus("Name similarity must be a whole percentage from 0 to 100.", error: true);
                return;
            }
            _similarityThreshold = threshold;
            _page = 1;
            await LoadRecordsAsync();
        }, outline: true));
        _results = new VerticalStackLayout { Spacing = TailwindScale.Space(3) };
        _sectionBody.Children.Add(_results);
        _selectionCount = new Label();
        _sectionBody.Children.Add(_selectionCount);
        var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        actions.Children.Add(CreateButton("Clear selection", () =>
        {
            _selectedLinks.Clear();
            UpdateSelectionCount();
            RenderRecords();
            return Task.CompletedTask;
        }, outline: true));
        actions.Children.Add(CreateButton("Link selected products", SubmitProductLinksAsync));
        _sectionBody.Children.Add(actions);
        var pager = new HorizontalStackLayout { Spacing = TailwindScale.Space(2), HorizontalOptions = LayoutOptions.End };
        pager.Children.Add(CreateButton("Previous", async () =>
        {
            if (_page > 1)
            {
                _page--;
                await LoadRecordsAsync();
            }
        }, outline: true));
        pager.Children.Add(CreateButton("Next", async () =>
        {
            if (_page * PageSize < _total)
            {
                _page++;
                await LoadRecordsAsync();
            }
        }, outline: true));
        _sectionBody.Children.Add(pager);
        _ = LoadRecordsAsync();
    }

    private View CreateTransferOptions(bool showPrice)
    {
        var panel = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Padding = TailwindScale.Space(3),
            BackgroundColor = Colors.Transparent
        };
        panel.Children.Add(new Label { Text = "Fields to copy", FontAttributes = FontAttributes.Bold });
        panel.Children.Add(CreateOption("Images", "includeImages"));
        panel.Children.Add(CreateOption("Description", "includeDescription"));
        if (showPrice)
            panel.Children.Add(CreateOption("Price", "includePrice"));
        panel.Children.Add(CreateOption("Active ingredients / constituents", "includeActiveIngredients"));
        panel.Children.Add(CreateOption("Health concerns", "includeHealthConcerns"));
        panel.Children.Add(CreateOption("Uses / patient groups", "includeUses"));
        panel.Children.Add(CreateOption("Product specifications and prescription details", "includeSpecifications"));
        panel.Children.Add(CreateOption("Brand", "includeBrand"));
        return panel;
    }

    private View CreateOption(string text, string key)
    {
        var row = new HorizontalStackLayout { Spacing = TailwindScale.Space(2), VerticalOptions = LayoutOptions.Center };
        var toggle = new Switch { IsToggled = _transferOptions[key], VerticalOptions = LayoutOptions.Center };
        toggle.Toggled += (_, args) => _transferOptions[key] = args.Value;
        row.Children.Add(toggle);
        row.Children.Add(new Label { Text = text, VerticalOptions = LayoutOptions.Center });
        return row;
    }

    private async Task LoadRecordsAsync()
    {
        if (_results is null)
            return;
        var cancellation = new CancellationTokenSource();
        var previousCancellation = _loadRecordsCancellation;
        _loadRecordsCancellation = cancellation;
        previousCancellation?.Cancel();
        _results.Children.Clear();
        SetStatus("Loading migration data...");
        SetBusy(true);
        try
        {
            var query = Uri.EscapeDataString(_searchEntry?.Text?.Trim() ?? string.Empty);
            var path = $"api/admin/database-migration?section={_section}&page={_page}&limit={PageSize}";
            if (query.Length > 0)
                path += $"&q={query}";
            if (!string.IsNullOrWhiteSpace(_categoryId))
                path += $"&categoryId={Uri.EscapeDataString(_categoryId)}";
            if (_section == "linkage")
                path += $"&threshold={_similarityThreshold}";

            using var response = await UtilityApi.SendAsync(
                HttpMethod.Get,
                UtilityApi.CreateUri(PageLayout.ApiBaseUrl, path),
                (object?)null,
                cancellation.Token,
                useLocalData: false,
                bypassCache: true);
            var payload = await UtilityApi.ReadJsonAsync<JsonElement>(response.Content, JsonOptions, cancellation.Token);
            if (cancellation.IsCancellationRequested || !ReferenceEquals(_loadRecordsCancellation, cancellation))
                return;
            _total = GetInt(payload, "total");
            if (_section == "linkage")
            {
                _links = ReadArray<MigrationLink>(payload, "matchedProducts");
                _items = [];
            }
            else
            {
                var key = _section switch
                {
                    "categories" => "categories",
                    "doYouKnow" => "doYouKnows",
                    _ => "products"
                };
                _items = ReadArray<MigrationItem>(payload, key);
                _links = [];
            }
            RenderRecords();
            SetStatus(_section == "linkage"
                ? $"Page {_page} · {_links.Count} matched products."
                : $"Page {_page} of {Math.Max(1, (int)Math.Ceiling((double)_total / PageSize))} · {_total} records.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Could not load migration data: {exception.Message}", error: true);
        }
        finally
        {
            if (ReferenceEquals(_loadRecordsCancellation, cancellation))
            {
                _loadRecordsCancellation = null;
                SetBusy(false);
            }
            cancellation.Dispose();
        }
    }

    private void RenderRecords()
    {
        if (_results is null)
            return;
        _results.Children.Clear();
        if (_section == "linkage")
        {
            foreach (var link in _links)
                _results.Children.Add(CreateLinkCard(link));
        }
        else if (_section == "quality")
        {
            foreach (var item in _items)
                _results.Children.Add(CreateQualityCard(item));
        }
        else
        {
            foreach (var item in _items)
                _results.Children.Add(CreateSelectableCard(item));
        }
        if ((_section == "linkage" && _links.Count == 0) || (_section != "linkage" && _items.Count == 0))
            _results.Children.Add(new Label { Text = _section == "quality" ? "No products need image or price updates." : "No matching migration records were found." });
        UpdateSelectionCount();
    }

    private View CreateSelectableCard(MigrationItem item)
    {
        var checkBox = new CheckBox { IsChecked = _selectedIds.Contains(item.Id), VerticalOptions = LayoutOptions.Start };
        checkBox.CheckedChanged += (_, args) =>
        {
            if (args.Value)
            {
                if (_selectedIds.Count >= PageSize && !_selectedIds.Contains(item.Id))
                {
                    checkBox.IsChecked = false;
                    SetStatus($"Select no more than {PageSize} items at a time.", error: true);
                    return;
                }
                _selectedIds.Add(item.Id);
            }
            else
                _selectedIds.Remove(item.Id);
            UpdateSelectionCount();
        };
        var details = new VerticalStackLayout { Spacing = 2 };
        details.Children.Add(new Label { Text = item.DisplayName, FontAttributes = FontAttributes.Bold });
        var detail = GetRecordDetails(item);
        if (!string.IsNullOrWhiteSpace(detail))
            details.Children.Add(new Label { Text = detail, FontSize = 12, TextColor = Colors.Gray });
        if (!string.IsNullOrWhiteSpace(item.Description))
            details.Children.Add(new Label { Text = item.Description, FontSize = 12, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 2 });
        var row = new Grid { ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)], ColumnSpacing = TailwindScale.Space(2) };
        row.Children.Add(checkBox);
        Grid.SetColumn(details, 1);
        row.Children.Add(details);
        return CreateCard(row);
    }

    private View CreateLinkCard(MigrationLink link)
    {
        var content = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        content.Children.Add(new Label { Text = link.Product.DisplayName, FontSize = TailwindScale.Text("lg"), FontAttributes = FontAttributes.Bold });
        content.Children.Add(new Label { Text = $"Destination price: {FormatPrice(link.Product.Price)}", FontSize = 12 });
        foreach (var match in link.Matches)
        {
            var isSelected = _selectedLinks.TryGetValue(link.Product.Id, out var sourceId) && sourceId == match.Id;
            var button = CreateButton(
                $"{(isSelected ? "Selected · " : string.Empty)}{match.DisplayName} · {Math.Round(match.Similarity * 100):N0}% match",
                () =>
                {
                    var existing = _selectedLinks.FirstOrDefault(pair => pair.Key != link.Product.Id && pair.Value == match.Id);
                    if (!string.IsNullOrEmpty(existing.Key))
                    {
                        SetStatus("A legacy product can only be linked to one destination product.", error: true);
                        return Task.CompletedTask;
                    }
                    if (!_selectedLinks.ContainsKey(link.Product.Id) && _selectedLinks.Count >= PageSize)
                    {
                        SetStatus($"Select no more than {PageSize} product matches at a time.", error: true);
                        return Task.CompletedTask;
                    }
                    _selectedLinks[link.Product.Id] = match.Id;
                    RenderRecords();
                    return Task.CompletedTask;
                },
                outline: !isSelected);
            content.Children.Add(button);
            if (!string.IsNullOrWhiteSpace(match.Description))
                content.Children.Add(new Label { Text = match.Description, FontSize = 12, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation });
        }
        return CreateCard(content);
    }

    private View CreateQualityCard(MigrationItem item)
    {
        var image = new Entry { Placeholder = "Image URL", Text = item.Images.FirstOrDefault() ?? string.Empty, ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
        var price = new Entry
        {
            Placeholder = "Price",
            Text = item.Price is > 0 ? item.Price.Value.ToString(CultureInfo.InvariantCulture) : string.Empty,
            Keyboard = Keyboard.Numeric
        };
        var content = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        content.Children.Add(new Label { Text = item.DisplayName, FontAttributes = FontAttributes.Bold });
        content.Children.Add(new Label { Text = item.Category?.Name ?? "Uncategorized", FontSize = 12, TextColor = Colors.Gray });
        content.Children.Add(image);
        content.Children.Add(price);
        if (!string.IsNullOrWhiteSpace(item.Description))
            content.Children.Add(new Label { Text = item.Description, FontSize = 12, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation });
        content.Children.Add(CreateButton("Save inline changes", async () => await SaveQualityProductAsync(item, image.Text, price.Text)));
        return CreateCard(content);
    }

    private async Task SaveQualityProductAsync(MigrationItem item, string? imageUrl, string? priceText)
    {
        var body = new Dictionary<string, object?>
        {
            ["action"] = "update-quality-product",
            ["productId"] = item.Id,
            ["imageUrl"] = imageUrl ?? string.Empty
        };
        if (!string.IsNullOrWhiteSpace(priceText))
        {
            if (!double.TryParse(priceText, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
            {
                SetStatus("Enter a non-negative price.", error: true);
                return;
            }
            body["price"] = price;
        }
        await PostActionAsync(body, $"{item.DisplayName} updated.", refresh: true);
    }

    private async Task ImportSelectedAsync()
    {
        if (_selectedIds.Count == 0)
        {
            SetStatus("Select at least one item.", error: true);
            return;
        }
        var (action, idKey) = _section switch
        {
            "products" => ("import-products", "sourceProductIds"),
            "categories" => ("import-categories", "sourceCategoryIds"),
            "doYouKnow" => ("import-do-you-knows", "sourceDoYouKnowIds"),
            "packs" => ("import-packs", "sourcePackIds"),
            _ => (string.Empty, string.Empty)
        };
        var body = new Dictionary<string, object?>
        {
            ["action"] = action,
            [idKey] = _selectedIds.ToArray()
        };
        if (_section == "products")
            AddTransferOptions(body);
        SetBusy(true);
        try
        {
            var result = await PostJsonAsync(body);
            var imported = GetCount(result, "imported");
            var skipped = GetCount(result, "skipped");
            var message = $"Imported {imported}; skipped {skipped}.";
            if (TryGetStrings(result, "errors", out var errors) && errors.Length > 0)
                message += $" {string.Join(" ", errors.Take(3))}";
            _selectedIds.Clear();
            SetStatus(message, error: TryGetStrings(result, "errors", out errors) && errors.Length > 0);
            await LoadRecordsAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Import failed: {exception.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task SubmitProductLinksAsync()
    {
        if (_selectedLinks.Count == 0)
        {
            SetStatus("Choose a legacy match for at least one product first.", error: true);
            return;
        }
        var links = _selectedLinks.Select(pair => new { targetProductId = pair.Key, sourceProductId = pair.Value }).ToArray();
        var body = new Dictionary<string, object?>
        {
            ["action"] = "link-products",
            ["links"] = links
        };
        AddTransferOptions(body);
        SetBusy(true);
        try
        {
            var result = await PostJsonAsync(body);
            var linked = GetCount(result, "linked");
            var errorsExist = TryGetProperty(result, "errors", out var errorsElement) && errorsElement.ValueKind == JsonValueKind.Array && errorsElement.GetArrayLength() > 0;
            _selectedLinks.Clear();
            SetStatus(errorsExist
                ? $"Linked {linked}; some products could not be linked: {string.Join(" ", ReadErrorMessages(errorsElement).Take(3))}"
                : $"Linked {linked} product(s).", error: errorsExist);
            await LoadRecordsAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Product linkage failed: {exception.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task PostActionAsync(Dictionary<string, object?> body, string successMessage, bool refresh)
    {
        SetBusy(true);
        try
        {
            var result = await PostJsonAsync(body);
            if (TryGetProperty(result, "success", out var success) && success.ValueKind == JsonValueKind.False)
                throw new InvalidOperationException("The server did not complete the requested update.");
            SetStatus(successMessage);
            if (refresh)
                await LoadRecordsAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Update failed: {exception.Message}", error: true);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task<JsonElement> PostJsonAsync(object body)
    {
        using var response = await UtilityApi.SendAsync(
            HttpMethod.Post,
            UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/admin/database-migration"),
            body,
            useLocalData: false);
        return await UtilityApi.ReadJsonAsync<JsonElement>(response.Content, JsonOptions);
    }

    private void AddTransferOptions(IDictionary<string, object?> body)
    {
        foreach (var option in _transferOptions)
            body[option.Key] = option.Value;
    }

    private async Task LoadLookupsAsync()
    {
        using var response = await UtilityApi.SendAsync(
            HttpMethod.Get,
            UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/admin/database-migration?section=lookups"),
            (object?)null,
            useLocalData: false,
            bypassCache: true);
        var payload = await UtilityApi.ReadJsonAsync<LookupResponse>(response.Content, JsonOptions);
        _categories = payload.Categories;
        _legacyCategories = payload.LegacyCategories;
    }

    private async Task LoadLookupsForFiltersAsync()
    {
        if (_lookupsLoaded || _lookupsLoading)
            return;
        _lookupsLoading = true;
        try
        {
            await LoadLookupsAsync();
            _lookupsLoaded = true;
            var categoryOptions = _section == "quality" ? _categories : _legacyCategories;
            if (_categoryPicker is not null && _section is "products" or "quality")
            {
                _categoryPicker.ItemsSource = categoryOptions.Select(item => item.Name).Prepend("All categories").ToList();
                var selectedIndex = categoryOptions.FindIndex(item => item.Id == _categoryId);
                _categoryPicker.SelectedIndex = selectedIndex + 1;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus($"Could not load category filters: {exception.Message}", error: true);
        }
        finally
        {
            _lookupsLoading = false;
        }
    }

    private void UpdateSelectionCount()
    {
        if (_selectionCount is not null)
            _selectionCount.Text = _section == "linkage"
                ? $"{_selectedLinks.Count} product match(es) selected."
                : $"{_selectedIds.Count} selected.";
        if (_importButton is not null)
            _importButton.IsEnabled = _selectedIds.Count > 0 && !_busy;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (_importButton is not null)
            _importButton.IsEnabled = _selectedIds.Count > 0 && !busy;
        if (_csvImportButton is not null)
            _csvImportButton.IsEnabled = _selectedCsv is not null && !busy;
    }

    private void SetStatus(string message, bool error = false)
    {
        if (_status is null)
            return;
        _status.Text = message;
        _status.TextColor = error ? Colors.IndianRed : Colors.Gray;
        _status.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    private void AddText(string text, double fontSize = 14, bool bold = false, bool error = false)
    {
        Workspace.Children.Add(new Label
        {
            Text = text,
            FontSize = fontSize,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            TextColor = error ? Colors.IndianRed : null
        });
    }

    private static void AddTextTo(VerticalStackLayout host, string text) =>
        host.Children.Add(new Label { Text = text, FontSize = 13 });

    private static Border CreateCard(View content) => new()
    {
        Padding = TailwindScale.Space(3),
        Stroke = Colors.LightGray,
        StrokeThickness = 1,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(10) },
        Content = content
    };

    private static Button CreateButton(string text, Func<Task> action, bool outline = false, bool enabled = true)
    {
        var button = new Button
        {
            Text = text,
            Style = (Style)Application.Current!.Resources[outline ? "ThemeButtonOutline" : "ThemeButtonPrimary"],
            IsEnabled = enabled,
            HorizontalOptions = LayoutOptions.Start
        };
        button.Clicked += async (_, _) => await action();
        return button;
    }

    private string GetRecordDetails(MigrationItem item) => _section switch
    {
        "products" => item.Category?.Name ?? "Uncategorized",
        "categories" => item.Description ?? string.Empty,
        "doYouKnow" => string.Join(" · ", new[] { item.CategoryTag, item.Active ? "Active" : string.Empty }.Where(value => !string.IsNullOrWhiteSpace(value))),
        "packs" => $"{item.ProductIds.Length} referenced products · {item.CategoryTag ?? "Health Pack"}",
        _ => item.Category?.Name ?? string.Empty
    };

    private static string FormatPrice(double? price) =>
        price is null ? "—" : $"₦{Math.Round(price.Value).ToString("N0", CultureInfo.InvariantCulture)}";

    private static List<T> ReadArray<T>(JsonElement payload, string property)
    {
        if (!TryGetProperty(payload, property, out var array) || array.ValueKind != JsonValueKind.Array)
            throw new JsonException($"The migration service did not return a '{property}' list.");
        return JsonSerializer.Deserialize<List<T>>(array.GetRawText(), JsonOptions) ?? [];
    }

    private static int GetInt(JsonElement payload, string property) =>
        TryGetProperty(payload, property, out var value) && value.TryGetInt32(out var result) ? result : 0;

    private static int GetCount(JsonElement payload, string property)
    {
        if (!TryGetProperty(payload, property, out var value))
            return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var count))
            return count;
        return value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() : 0;
    }

    private static bool TryGetBoolean(JsonElement payload, string property, out bool value)
    {
        value = false;
        if (!TryGetProperty(payload, property, out var element)
            || element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return false;
        value = element.GetBoolean();
        return true;
    }

    private static bool TryGetStrings(JsonElement payload, string property, out string[] values)
    {
        values = [];
        if (!TryGetProperty(payload, property, out var element) || element.ValueKind != JsonValueKind.Array)
            return false;
        values = ReadStrings(element);
        return true;
    }

    private static string[] ReadStrings(JsonElement array) =>
        array.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? string.Empty)
            .ToArray();

    private static string[] ReadErrorMessages(JsonElement array) =>
        array.EnumerateArray()
            .Select(item =>
            {
                if (item.ValueKind == JsonValueKind.String)
                    return item.GetString() ?? string.Empty;
                return TryGetProperty(item, "error", out var error) && error.ValueKind == JsonValueKind.String
                    ? error.GetString() ?? string.Empty
                    : string.Empty;
            })
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .ToArray();

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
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
