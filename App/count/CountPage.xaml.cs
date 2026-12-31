using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class CountPage : RoutedView, IQueryAttributable
{
    private const double CountTableWidth = 1180;
    private const int CountPageSize = 75;
    private string _path = string.Empty;
    private string? _from;
    private string? _to;
    private string? _countId;
    private DateTime _date = DateTime.Today;
    private CommerceChatUser? _user;
    private readonly Dictionary<string, List<Microsoft.Maui.IView>> _countModeViews = new(StringComparer.Ordinal);
    private readonly List<EEE.Components.UI.Button> _countModeButtons = [];
    private bool _countModeContentReady;
    private bool _isRendering;
    private bool _renderRequested;
    private int _multiCountRenderVersion;
    private View? _individualCountLoadingTable;
    private EEE.Components.UI.TailwindGrid? _countFilterGrid;
    private VerticalStackLayout? _countSearchField;
    private VerticalStackLayout? _countSortField;
    private VerticalStackLayout? _countShelfField;
    private bool IsAdmin => string.Equals(_user?.Role, "admin", StringComparison.OrdinalIgnoreCase);
    private bool CanSave => IsAdmin || string.Equals(_user?.Role, "staff", StringComparison.OrdinalIgnoreCase);

    public CountPage()
    {
        InitializeComponent();
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += (_, _) =>
        {
            UtilityApi.RouteDataChanged -= OnCountRouteDataChanged;
            UtilityApi.RouteDataChanged += OnCountRouteDataChanged;
        };
        Unloaded += (_, _) => UtilityApi.RouteDataChanged -= OnCountRouteDataChanged;
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _path = Query(query, "path") ?? string.Empty;
        _from = Query(query, "from");
        _to = Query(query, "to");
        _countId = Query(query, "id");
        if (DateTime.TryParse(Query(query, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            _date = date.Date;
        RefreshInitialLoadForRouteChange(RenderAsync);
    }

    private async Task RenderAsync()
    {
        if (_isRendering)
        {
            _renderRequested = true;
            return;
        }

        _isRendering = true;
        try
        {
            do
            {
                _renderRequested = false;
                await RenderPageAsync();
            }
            while (_renderRequested && IsLoaded);
        }
        finally
        {
            _isRendering = false;
        }
    }

    private async Task RenderPageAsync()
    {
        _multiCountRenderVersion++;
        _countModeViews.Clear();
        _countModeButtons.Clear();
        _countModeContentReady = false;
        _individualCountLoadingTable = null;
        Workspace.Children.Clear();
        if (IsHistory)
            AddHeading("Stock count history", "Review saved product counts.");
        else
        {
            AddHeading("Stock count", "Count products in the shared inventory.");
            AddCountFormLoadingShell();
        }
        try
        {
            _user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (_user is null)
            {
                var returnTo = CreateRouteWithQuery("/count",
                    ("path", _path),
                    ("from", _from),
                    ("to", _to),
                    ("id", _countId),
                    ("date", _date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(returnTo));
                return;
            }
            if (!string.Equals(_user.Role, "admin", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(_user.Role, "staff", StringComparison.OrdinalIgnoreCase))
            {
                Workspace.Children.Clear();
                AddLabel("Stock counts are available to signed-in staff and administrators.");
                Workspace.Children.Add(CreateButton("Open my account", async () => await PageLayout.NavigateToAsync("/account")));
                return;
            }

            if (IsHistory)
            {
                AddNavigation();
                await RenderHistoryAsync();
            }
            else
            {
                Workspace.Children.Clear();
                _countModeButtons.Clear();
                _ = RenderCountTabInBackgroundAsync();
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (exception is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized })
            {
                var returnTo = CreateRouteWithQuery("/count",
                    ("path", _path),
                    ("from", _from),
                    ("to", _to),
                    ("id", _countId),
                    ("date", _date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(returnTo));
                return;
            }
            if (!IsHistory)
            {
                Workspace.Children.Clear();
                AddHeading("Stock count", "The stock count service could not verify your access.");
            }
            AddLabel($"Stock count service unavailable: {exception.Message}", error: true);
        }
    }

    private bool IsHistory => !string.IsNullOrWhiteSpace(_path);

    private void AddCountFormLoadingShell()
    {
        var tabs = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        tabs.Children.Add(CreateLoadingCountModeButton("Individual stock count", EEE.Components.UI.ButtonVariant.Outline));
        tabs.Children.Add(CreateLoadingCountModeButton("Multi stock count", EEE.Components.UI.ButtonVariant.Primary));
        tabs.Children.Add(CreateLoadingCountModeButton("Count history", EEE.Components.UI.ButtonVariant.Primary));
        var dateAndTemplateShell = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)],
            ColumnSpacing = TailwindScale.Space(2)
        };
        for (var column = 0; column < 2; column++)
        {
            var placeholder = new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 42 };
            Grid.SetColumn(placeholder, column);
            dateAndTemplateShell.Children.Add(placeholder);
        }
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = tabs,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        });

        Workspace.Children.Add(new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(3),
            Children =
            {
                new HorizontalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        new EEE.Components.UI.SkeletonPlaceholder { WidthRequest = 22, HeightRequest = 22 },
                        CreateLabel("Preparing count form…", 14)
                    }
                },
                dateAndTemplateShell,
                new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 48 },
                CreateCountTableSkeleton()
            }
        });
    }

    private static EEE.Components.UI.Button CreateLoadingCountModeButton(
        string text,
        EEE.Components.UI.ButtonVariant variant) =>
        new()
        {
            Text = text,
            Variant = variant,
            Size = EEE.Components.UI.ButtonSize.Small,
            IsEnabled = false
        };

    private void OnCountRouteDataChanged(Uri? mutationUri)
    {
        if (!UtilityApi.MutationAffectsRoute(mutationUri, "count"))
            return;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            _countModeViews.Clear();
            _countModeContentReady = false;
        });
    }

    private async Task RenderCountTabInBackgroundAsync()
    {
        var renderVersion = _multiCountRenderVersion;
        _countModeContentReady = false;
        try
        {
            await RenderCountFormAsync();
            if (renderVersion == _multiCountRenderVersion && !IsHistory)
            {
                _countModeViews[_activeCountMode] = Workspace.Children.ToList();
                _countModeContentReady = true;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            _countModeContentReady = false;
            if (renderVersion == _multiCountRenderVersion && !IsHistory)
            {
                if (_individualCountLoadingTable is not null)
                    Workspace.Children.Remove(_individualCountLoadingTable);
                _individualCountLoadingTable = null;
                AddLabel($"Stock count service unavailable: {exception.Message}", error: true);
            }
        }
    }

    private async Task RenderCountFormAsync()
    {
        var renderVersion = _multiCountRenderVersion;
        if (!CanSave)
            AddLabel("Only authorized staff and administrators can save stock counts.");
        if (_countId is not null)
        {
            await RenderHistoryAsync();
            return;
        }

        AddHeading("Stock count", "Count products in the shared inventory.");
        AddCountModeTabs();
        if (_activeCountMode == "individual")
        {
            await RenderIndividualCountFormAsync(renderVersion);
            return;
        }

        var datePicker = new DatePicker { Date = _date, MaximumDate = DateTime.Today.AddYears(2) };
        datePicker.DateSelected += async (_, args) =>
        {
            var selectedDate = args.NewDate.GetValueOrDefault().Date;
            if (selectedDate == _date.Date)
                return;
            _date = selectedDate;
            await RenderAsync();
        };
        Workspace.Children.Add(datePicker);

        var loadingTable = CreateCountTableSkeleton();
        Workspace.Children.Add(loadingTable);
        StockCountProductsResponse response;
        try
        {
            response = await InventoryApi.GetAsync<StockCountProductsResponse>(
                PageLayout.ApiBaseUrl, $"api/inventory/count?date={_date:yyyy-MM-dd}");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (renderVersion != _multiCountRenderVersion)
                return;
            Workspace.Children.Remove(loadingTable);
            AddLabel($"Stock count service unavailable: {exception.Message}", error: true);
            return;
        }

        if (renderVersion != _multiCountRenderVersion || _activeCountMode != "multi")
            return;
        Workspace.Children.Remove(loadingTable);
        var products = response.Products;
        foreach (var product in products)
        {
            product.CountedPcs ??= product.SavedCountedPcs?.ToString(CultureInfo.InvariantCulture);
            product.ExpiryInput ??= (product.SavedExpiry ?? product.ShortestExpiry)?.ToLocalTime()
                .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        if (products.Count == 0)
        {
            AddLabel("No products are available for this count date.");
            return;
        }

        const string allShelves = "All shelves";
        const string addToShelf = "Add to shelf";
        var shelfPicker = new Picker
        {
            Title = "Shelf filter",
            ItemsSource = new[] { allShelves }.Concat(response.Shelves.Select(shelf => shelf.Name)).Append(addToShelf).ToList(),
            SelectedItem = allShelves
        };
        if (!string.IsNullOrWhiteSpace(response.SavedCount?.ShelfName))
            shelfPicker.SelectedItem = response.SavedCount.ShelfName;

        var search = new Entry { Placeholder = "Search products" };
        var sort = new Picker
        {
            Title = "Sort by",
            ItemsSource = new[] { "Count order", "Uncounted first", "Name", "Shelf", "Expected quantity", "Expiry" },
            SelectedIndex = 1
        };
        _countSearchField = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Search product", 12, true), search }
        };
        _countSortField = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Sort by", 12, true), sort }
        };
        _countShelfField = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1),
            Children = { CreateLabel("Shelf filter", 12, true), shelfPicker }
        };
        _countFilterGrid = new EEE.Components.UI.TailwindGrid
        {
            Gap = TailwindScale.Space(3),
            RowGap = TailwindScale.Space(3),
            HorizontalOptions = LayoutOptions.Fill
        };
        EEE.Components.UI.TailwindStyle.SetClasses(_countFilterGrid, "grid-cols-1 md:grid-cols-4 gap-3");
        EEE.Components.UI.TailwindStyle.SetClasses(_countSearchField, "md:col-span-2");
        _countFilterGrid.Children.Add(_countSearchField);
        _countFilterGrid.Children.Add(_countSortField);
        _countFilterGrid.Children.Add(_countShelfField);
        Workspace.Children.Add(_countFilterGrid);

        var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        actions.Children.Add(CreateButton("Create shelf", async () =>
        {
            var name = await DisplayPromptAsync("Create shelf", "Enter a shelf name.");
            if (string.IsNullOrWhiteSpace(name))
                return;
            try
            {
                var shelf = await InventoryApi.SendAsync<InventoryShelf>(
                    PageLayout.ApiBaseUrl,
                    HttpMethod.Post,
                    "api/inventory/shelves",
                    new { name = name.Trim() });
                response.Shelves.Add(shelf);
                shelfPicker.ItemsSource = new[] { allShelves }
                    .Concat(response.Shelves.Select(item => item.Name))
                    .Append(addToShelf)
                    .ToList();
                shelfPicker.SelectedItem = shelf.Name;
            }

            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
            {
                await DisplayAlertAsync("Unable to create shelf", exception.Message, "OK");
            }
        }, outline: true));
        if (CanSave)
            actions.Children.Add(CreateButton("Merge products", async () => await MergeProductsAsync(products), outline: true));
        actions.Children.Add(CreateButton("View counts", async () => await PageLayout.NavigateToAsync("/count/all"), outline: true));
        actions.Children.Add(CreateButton("Back to stock", async () => await PageLayout.NavigateToAsync("/stock"), outline: true));
        Workspace.Children.Add(actions);

        var rows = new VerticalStackLayout { Spacing = 0, WidthRequest = CountTableWidth };
        rows.Children.Add(CreateCountTableHeader());
        var table = new EEE.Components.UI.Table
        {
            BodyContent = rows,
            WidthRequest = CountTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
            VerticalScrollBarVisibility = ScrollBarVisibility.Never
        });
        var currentPage = 1;
        var pagination = new HorizontalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            HorizontalOptions = LayoutOptions.Center
        };
        var pageStatus = CreateLabel(string.Empty, 13);
        var previousPage = CreateButton("Previous", () => Task.CompletedTask, outline: true);
        var nextPage = CreateButton("Next", () => Task.CompletedTask, outline: true);
        pagination.Children.Add(previousPage);
        pagination.Children.Add(pageStatus);
        pagination.Children.Add(nextPage);
        Workspace.Children.Add(pagination);

        void RenderRows()
        {
            var query = search.Text?.Trim() ?? string.Empty;
            IEnumerable<StockCountProduct> filtered = products;
            var selectedShelf = shelfPicker.SelectedItem?.ToString();
            if (selectedShelf == addToShelf)
                filtered = filtered.Where(product => string.IsNullOrWhiteSpace(product.ShelfName));
            else if (!string.IsNullOrWhiteSpace(selectedShelf) && selectedShelf != allShelves)
                filtered = filtered.Where(product => string.Equals(product.ShelfName, selectedShelf, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(query))
                filtered = filtered.Where(product => product.ProductName.Contains(query, StringComparison.OrdinalIgnoreCase));

            filtered = sort.SelectedItem?.ToString() switch
            {
                "Count order" => filtered.OrderBy(product => product.CountOrder ?? int.MaxValue)
                    .ThenBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase),
                "Name" => filtered.OrderBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase),
                "Shelf" => filtered.OrderBy(product => product.ShelfName ?? "ZZZ", StringComparer.OrdinalIgnoreCase)
                    .ThenBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase),
                "Expected quantity" => filtered.OrderByDescending(product => product.AvailablePieces),
                "Expiry" => filtered.OrderBy(product => product.ExpiryInput ?? product.ShortestExpiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "9999-12-31")
                    .ThenBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase),
                _ => filtered.OrderBy(product => string.IsNullOrWhiteSpace(product.CountedPcs) ? 0 : 1)
                    .ThenBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase)
            };
            var matchingProducts = filtered.ToList();
            var totalPages = Math.Max(1, (int)Math.Ceiling(matchingProducts.Count / (double)CountPageSize));
            currentPage = Math.Clamp(currentPage, 1, totalPages);
            var visibleProducts = matchingProducts
                .Skip((currentPage - 1) * CountPageSize)
                .Take(CountPageSize)
                .ToList();

            rows.Children.Clear();
            rows.Children.Add(CreateCountTableHeader());
            for (var index = 0; index < visibleProducts.Count; index++)
            {
                var product = visibleProducts[index];
                var counted = new Entry
                {
                    Placeholder = "Counted pieces",
                    Keyboard = Keyboard.Numeric,
                    Text = product.CountedPcs ?? product.SavedCountedPcs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    IsEnabled = CanSave
                };
                product.CountedPcs = counted.Text;
                var existingExpiry = (product.SavedExpiry ?? product.ShortestExpiry)?.ToLocalTime().Date;
                product.ExpiryInput ??= existingExpiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var expiry = new DatePicker
                {
                    Date = DateTime.TryParse(product.ExpiryInput, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiryDate)
                        ? expiryDate.Date
                        : _date,
                    IsEnabled = CanSave
                };
                var difference = CreateLabel("Not counted", 13);
                var shelf = new Picker
                {
                    Title = "Select shelf",
                    ItemsSource = response.Shelves.Select(item => item.Name).ToList(),
                    SelectedItem = product.ShelfName,
                    IsEnabled = CanSave
                };
                shelf.SelectedIndexChanged += async (_, _) =>
                {
                    var targetShelfName = shelf.SelectedItem?.ToString();
                    if (string.IsNullOrWhiteSpace(targetShelfName))
                        return;
                    product.ShelfName = targetShelfName;
                    if (shelfPicker.SelectedItem?.ToString() == addToShelf)
                    {
                        var targetShelf = response.Shelves.FirstOrDefault(item => item.Name == targetShelfName);
                        if (targetShelf is null)
                            return;
                        try
                        {
                            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Post, "api/inventory/products/shelf",
                                new { productName = product.ProductName, shelfId = targetShelf.Id });
                        }
                        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
                        {
                            await DisplayAlertAsync("Unable to assign shelf", exception.Message, "OK");
                            return;
                        }
                    }
                    if (shelfPicker.SelectedItem?.ToString() != allShelves)
                    {
                        currentPage = 1;
                        RenderRows();
                    }
                };
                var row = CreateCountTableRow();
                AddCountTableCell(row, CreateLabel($"{(currentPage - 1) * CountPageSize + index + 1}. {product.ProductName}", 14, true), 0);
                AddCountTableCell(row, shelf, 1);
                AddCountTableCell(row, CreateLabel($"{product.AvailablePieces:N0} pcs"), 2);
                AddCountTableCell(row, expiry, 3);
                AddCountTableCell(row, counted, 4);
                AddCountTableCell(row, difference, 5);
                rows.Children.Add(row);
                counted.TextChanged += (_, args) =>
                {
                    product.CountedPcs = args.NewTextValue;
                    RefreshCountDifference(product, difference);
                };
                expiry.DateSelected += (_, args) =>
                    product.ExpiryInput = args.NewDate.GetValueOrDefault().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                RefreshCountDifference(product, difference);
            }

            pageStatus.Text = $"Page {currentPage} of {totalPages} · {matchingProducts.Count} products";
            previousPage.IsEnabled = currentPage > 1;
            nextPage.IsEnabled = currentPage < totalPages;
        }

        previousPage.Clicked += (_, _) =>
        {
            currentPage = Math.Max(1, currentPage - 1);
            RenderRows();
        };
        nextPage.Clicked += (_, _) =>
        {
            currentPage++;
            RenderRows();
        };
        search.TextChanged += (_, _) => { currentPage = 1; RenderRows(); };
        shelfPicker.SelectedIndexChanged += (_, _) => { currentPage = 1; RenderRows(); };
        sort.SelectedIndexChanged += (_, _) => { currentPage = 1; RenderRows(); };
        RenderRows();
        if (CanSave)
            Workspace.Children.Add(CreateButton(response.SavedCount is null ? "Save stock count" : "Save count changes",
                async () =>
                {
                    var selectedShelf = shelfPicker.SelectedItem?.ToString();
                    var saveProducts = selectedShelf == allShelves || selectedShelf == addToShelf
                        ? products
                        : products.Where(product => string.Equals(product.ShelfName, selectedShelf, StringComparison.OrdinalIgnoreCase)).ToList();
                    await SaveCountAsync(saveProducts, response,
                        selectedShelf == allShelves || selectedShelf == addToShelf ? null : selectedShelf);
                }));
    }

    private static View CreateCountTableSkeleton()
    {
        var rows = new VerticalStackLayout { Spacing = 0, WidthRequest = CountTableWidth };
        rows.Children.Add(CreateCountTableHeader());
        for (var rowIndex = 0; rowIndex < 6; rowIndex++)
        {
            var row = CreateCountTableRow();
            for (var column = 0; column < 6; column++)
            {
                var placeholder = new BoxView
                {
                    HeightRequest = 14,
                    WidthRequest = column == 0 ? 210 : 90,
                    CornerRadius = 4,
                    BackgroundColor = TailwindScale.ThemeColor(
                        "ThemeMutedLight", "ThemeMutedDark", Colors.LightGray),
                    Opacity = 0.75
                };
                AddCountTableCell(row, placeholder, column);
            }
            rows.Children.Add(row);
        }

        var table = new EEE.Components.UI.Table
        {
            BodyContent = rows,
            WidthRequest = CountTableWidth,
            HorizontalOptions = LayoutOptions.Start
        };
        return new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(2),
            Children =
            {
                new HorizontalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        new EEE.Components.UI.SkeletonPlaceholder { WidthRequest = 22, HeightRequest = 22 },
                        CreateLabel("Loading stock count products…", 13)
                    }
                },
                new ScrollView
                {
                    Orientation = ScrollOrientation.Horizontal,
                    Content = table,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Always,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Never
                }
            }
        };
    }

    private static Grid CreateCountTableHeader()
    {
        var header = CreateCountTableRow();
        var headings = new[] { "Product", "Shelf", "Expected stock", "Expiry", "Count", "Difference" };
        for (var index = 0; index < headings.Length; index++)
        {
            var label = CreateLabel(headings[index], 12, true);
            label.HorizontalTextAlignment = TextAlignment.Center;
            AddCountTableCell(header, label, index, true);
        }
        return header;
    }

    private static Grid CreateCountTableRow() =>
        new()
        {
            WidthRequest = CountTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto)],
            ColumnDefinitions = [new ColumnDefinition(320), new ColumnDefinition(180), new ColumnDefinition(180),
                new ColumnDefinition(180), new ColumnDefinition(160), new ColumnDefinition(160)],
            ColumnSpacing = 0
        };

    private static Label CreateLabel(string text, double size = 14, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
        TextColor = TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
    };

    private static void AddCountTableCell(Grid row, View content, int column, bool isHeader = false)
    {
        row.Add(new Border
        {
            Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
            StrokeThickness = 0.5,
            Padding = isHeader ? new Thickness(8, 8) : new Thickness(6, 5),
            BackgroundColor = isHeader
                ? TailwindScale.ThemeColor("ThemeSecondaryLight", "ThemeSecondaryDark", Colors.LightGray)
                : TailwindScale.ThemeColor("ThemeMutedLight", "ThemeMutedDark", Colors.LightGray),
            Content = content,
            VerticalOptions = LayoutOptions.Fill
        }, column);
    }

    private static void RefreshCountDifference(StockCountProduct product, Label difference)
    {
        if (!double.TryParse(product.CountedPcs, NumberStyles.Number, CultureInfo.InvariantCulture, out var counted)
            || !double.IsFinite(counted))
        {
            difference.Text = "Not counted";
            difference.TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray);
            return;
        }

        var delta = counted - product.AvailablePieces;
        difference.Text = $"{delta:+0.##;-0.##;0} pcs";
        difference.TextColor = delta < 0
            ? TailwindScale.ThemeColor("ThemeDestructiveLight", "ThemeDestructiveDark", Colors.Red)
            : TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black);
    }

    private async Task SaveCountAsync(
        List<StockCountProduct> products,
        StockCountProductsResponse response,
        string? selectedShelf)
    {
        var lines = new List<StockCountSaveLine>();
        foreach (var product in products)
        {
            double? counted = null;
            if (!string.IsNullOrWhiteSpace(product.CountedPcs))
            {
                if (!double.TryParse(product.CountedPcs, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
                    || !double.IsFinite(parsed) || parsed < 0)
                {
                    await DisplayAlertAsync("Invalid count", $"Enter a valid non-negative count for {product.ProductName}.", "OK");
                    return;
                }
                counted = parsed;
            }

            var defaultExpiry = (product.SavedExpiry ?? product.ShortestExpiry)?.ToLocalTime().Date;
            var hasExpiry = DateTime.TryParse(product.ExpiryInput, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiryDate);
            var expiryChanged = hasExpiry && expiryDate.Date != defaultExpiry;
            if (counted is null && !expiryChanged)
                continue;

            var shelfName = selectedShelf ?? product.ShelfName;
            lines.Add(new StockCountSaveLine
            {
                ProductName = product.ProductName,
                ShelfName = shelfName,
                ShelfId = response.Shelves.FirstOrDefault(shelf => shelf.Name == shelfName)?.Id,
                ExpectedPcs = product.AvailablePieces,
                CountedPcs = counted,
                CountOrder = product.CountOrder,
                PacksPerCarton = product.PacksPerCarton,
                PiecesPerPack = product.PiecesPerPack,
                Expiry = hasExpiry ? new DateTime(expiryDate.Year, expiryDate.Month, expiryDate.Day, 0, 0, 0, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture) : null
            });
        }

        if (lines.Count == 0)
        {
            await DisplayAlertAsync("Stock count", "Enter at least one product count or update an expiry date.", "OK");
            return;
        }
        try
        {
            var payload = new
            {
                date = _date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                shelfName = selectedShelf,
                shelfId = response.Shelves.FirstOrDefault(shelf => shelf.Name == selectedShelf)?.Id,
                lines
            };
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Post, "api/inventory/count", payload);
            await DisplayAlertAsync("Stock count", "Stock count saved successfully.", "OK");
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to save stock count", exception.Message, "OK");
        }
    }

    private async Task RenderHistoryAsync()
    {
        if (!string.IsNullOrWhiteSpace(_countId))
        {
            var session = await InventoryApi.GetAsync<StockCountSession>(
                PageLayout.ApiBaseUrl, $"api/inventory/count/range?id={Uri.EscapeDataString(_countId)}");
            await RenderSessionAsync(session);
            return;
        }

        var query = BuildHistoryQuery();
        if (_path.Equals("all", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(_from) && string.IsNullOrWhiteSpace(_to))
        {
            var summaries = await InventoryApi.GetAsync<List<StockCountHistorySummary>>(PageLayout.ApiBaseUrl, query);
            foreach (var summary in summaries.OrderByDescending(item => item.Date))
                AddSessionSummary(summary);
            if (summaries.Count == 0)
                AddLabel("No saved stock counts found.");
            return;
        }

        var loaded = await InventoryApi.GetAsync<List<StockCountSession>>(PageLayout.ApiBaseUrl, query);
        foreach (var session in loaded.OrderByDescending(item => item.Date))
            AddSessionSummary(session);
        if (loaded.Count == 0)
            AddLabel("No saved stock counts found.");
    }

    private string BuildHistoryQuery()
    {
        if (_path.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(_from) || !string.IsNullOrWhiteSpace(_to))
                return $"api/inventory/count/range?from={Uri.EscapeDataString(_from ?? _to!)}&to={Uri.EscapeDataString(_to ?? _from!)}";
            return "api/inventory/count/range?history=true";
        }

        var range = _path.Split("_to_", StringSplitOptions.None);
        if (range.Length == 2)
            return $"api/inventory/count/range?from={Uri.EscapeDataString(range[0])}&to={Uri.EscapeDataString(range[1])}";
        return $"api/inventory/count/range?date={Uri.EscapeDataString(_path)}";
    }

    private void AddSessionSummary(StockCountSession session)
    {
        AddSessionSummary(session.Id, session.Date, session.ShelfName, session.Note, session.Normalized, session.Lines.Count);
    }

    private void AddSessionSummary(StockCountHistorySummary summary)
    {
        AddSessionSummary(summary.Id, summary.Date, summary.ShelfName, summary.Note, summary.Normalized, summary.Count?.Lines ?? 0);
    }

    private void AddSessionSummary(string id, DateTime date, string? shelfName, bool normalized, int productCount)
        => AddSessionSummary(id, date, shelfName, null, normalized, productCount);

    private void AddSessionSummary(string id, DateTime date, string? shelfName, string? note, bool normalized, int productCount)
    {
        var content = new VerticalStackLayout
        {
            Spacing = TailwindScale.Space(1.25),
            Children =
            {
                new Label { Text = date.ToLocalTime().ToString("MMM d, yyyy"), FontAttributes = FontAttributes.Bold },
                new Label { Text = $"Shelf: {shelfName ?? "All shelves"} · {productCount} product(s)" },
                new Label { Text = normalized ? "Baseline normalized" : "Pending review" }
            }
        };
        if (!string.IsNullOrWhiteSpace(note))
            content.Children.Insert(0, new Label { Text = note, FontAttributes = FontAttributes.Bold });

        var card = new Border
        {
            Padding = TailwindScale.Space(3),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
            Content = content
        };
        Workspace.Children.Add(card);
        Workspace.Children.Add(CreateButton("View count", async () =>
            await PageLayout.NavigateToAsync($"/count/{date:yyyy-MM-dd}?id={Uri.EscapeDataString(id)}")));
    }

    private async Task MergeProductsAsync(IReadOnlyCollection<StockCountProduct> products)
    {
        var names = products.Select(product => product.ProductName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (names.Length < 2)
        {
            await DisplayAlertAsync("Merge products", "At least two products are required.", "OK");
            return;
        }

        var cancel = "Cancel";
        var source = await DisplayActionSheetAsync("Choose duplicate product", cancel, null, names);
        if (string.IsNullOrWhiteSpace(source) || source == cancel)
            return;
        var target = await DisplayActionSheetAsync("Choose product to keep", cancel, null,
            names.Where(name => !name.Equals(source, StringComparison.OrdinalIgnoreCase)).ToArray());
        if (string.IsNullOrWhiteSpace(target) || target == cancel)
            return;

        var confirmed = await DisplayAlertAsync(
            "Merge products",
            $"Merge {source} into {target}? This updates saved stock, sales, and count records.",
            "Merge",
            "Cancel");
        if (!confirmed)
            return;

        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Post, "api/inventory/products/merge",
                new { sourceProductNames = new[] { source }, targetProductName = target });
            await DisplayAlertAsync("Products merged", $"{source} was merged into {target}.", "OK");
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to merge products", exception.Message, "OK");
        }
    }

    private async Task RenderSessionAsync(StockCountSession session)
    {
        Workspace.Children.Add(CreateButton("Back to history", async () => await PageLayout.NavigateToAsync("/count/all"), outline: true));
        AddLabel(string.IsNullOrWhiteSpace(session.Note) ? $"{session.Date.ToLocalTime():MMM d, yyyy} · {session.ShelfName ?? "All shelves"}" : $"{session.Note} · {session.Date.ToLocalTime():MMM d, yyyy}", 20, true);
        if (session.Lines.Count == 0)
            AddLabel("This stock count contains no product lines.");
        foreach (var line in session.Lines)
        {
            var difference = line.DifferencePcs ?? (line.CountedPcs.HasValue ? line.CountedPcs.Value - line.ExpectedPcs : (double?)null);
            var panel = new VerticalStackLayout
            {
                Padding = TailwindScale.Space(2.5),
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    new Label { Text = line.ProductName, FontAttributes = FontAttributes.Bold },
                    new Label { Text = $"Expected: {line.ExpectedPcs:N0} · Counted: {line.CountedPcs?.ToString("N0") ?? "Not counted"}" },
                    new Label { Text = difference.HasValue ? $"Difference: {difference.Value:+0;-0;0} pcs" : "Difference: —" },
                    new Label { Text = line.NormalizedPcs.HasValue ? $"Approved baseline: {line.NormalizedPcs.Value:N0}" : "Baseline not normalized" }
                }
            };
            Workspace.Children.Add(new Border
            {
                Padding = TailwindScale.Space(0.5),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                Content = panel
            });
            if (IsAdmin && line.CountedPcs.HasValue && !line.NormalizedPcs.HasValue)
                Workspace.Children.Add(CreateButton("Normalize this product", async () =>
                    await NormalizeAsync(session.Id, line.Id)));
        }

        if (IsAdmin && !session.Normalized)
            Workspace.Children.Add(CreateButton("Normalize all counted products", async () => await NormalizeAsync(session.Id, null, normalizeAll: true)));
    }

    private async Task NormalizeAsync(string countId, string? lineId, bool normalizeAll = false)
    {
        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Post, "api/inventory/count/normalize",
                new { countId, lineId, normalizeAll });
            await DisplayAlertAsync("Stock count", "Count baseline updated.", "OK");
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to normalize count", exception.Message, "OK");
        }
    }

    private void AddNavigation()
    {
        var links = new HorizontalStackLayout { Spacing = TailwindScale.Space(3) };
        links.Children.Add(CreateCountLinkButton("New count", "/count"));
        links.Children.Add(CreateCountLinkButton("Count history", "/count/all"));
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = links,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        });
    }

    private void AddHeading(string title, string subtitle)
    {
        AddLabel(title, 28, true);
        AddLabel(subtitle);
    }

    private Label AddLabel(string text, double size = 14, bool bold = false, bool error = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            TextColor = error ? TailwindScale.ThemeColor("ThemeDestructiveLight", "ThemeDestructiveDark", Colors.Red) : TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
        };
        Workspace.Children.Add(label);
        return label;
    }

    private static string? Query(IDictionary<string, object> query, string key) =>
        query.TryGetValue(key, out var value) ? Uri.UnescapeDataString(value?.ToString() ?? string.Empty) : null;

    private static Button CreateButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new Button { Text = text };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }
}
