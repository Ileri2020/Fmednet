using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using Microsoft.Maui.ApplicationModel;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StockPage
{

    private async Task RenderProductsAsync()
    {
        var search = new Entry { Placeholder = "Search stock products" };
        Workspace.Children.Add(search);
        var loading = AddLoadingCards(4);
        var products = await InventoryApi.GetAsync<List<InventoryProductAvailability>>(PageLayout.ApiBaseUrl, "api/inventory/products/availability");
        RemoveLoadingCards(loading);
        var resultView = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(resultView);
        void UpdateProducts()
        {
            resultView.Children.Clear();
            var query = search.Text?.Trim() ?? string.Empty;
            var filtered = products.Where(item => item.ProductName.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(150).ToList();
            if (filtered.Count == 0)
            {
                resultView.Children.Add(CreateLabel("No products match this search."));
                return;
            }
            foreach (var product in filtered)
            {
                resultView.Children.Add(CreateCard(new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(1),
                    Children =
                    {
                        CreateLabel(product.ProductName, 16, true),
                        CreateLabel($"Available: {(product.AvailablePieces ?? product.AvailablePcs ?? 0):N0} pcs"),
                        CreateLabel($"Expiry: {InventoryApi.DateText(product.ShortestExpiry ?? product.Expiry)}")
                    }
                }));
            }
        }
        search.TextChanged += (_, _) => UpdateProducts();
        UpdateProducts();
    }

    private async Task RenderCountAsync()
    {
        var role = CommerceSessionState.CurrentUser?.Role;
        var canSave = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase);
        var date = new DatePicker
        {
            Date = _selectedDate,
            MaximumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize40", 160),
            BackgroundColor = Colors.Transparent
        };
        SetThemeColor(date, DatePicker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        date.DateSelected += async (_, args) =>
        {
            _selectedDate = args.NewDate.GetValueOrDefault().Date;
            await PageLayout.NavigateToAsync($"/stock/count?date={_selectedDate:yyyy-MM-dd}");
        };
        Workspace.Children.Add(CreateLabel("Count date", 13, true));
        Workspace.Children.Add(date);
        var countSearch = new Entry { Placeholder = "Filter products", MaximumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize80", 320), BackgroundColor = Colors.Transparent };
        var shelfFilter = new Picker { Title = "Filter shelf", MaximumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize60", 240), BackgroundColor = Colors.Transparent };
        var countSort = new Picker
        {
            Title = "Sort products",
            ItemsSource = new List<string> { "Uncounted first", "Name", "Sales price", "Shelf" },
            SelectedIndex = 0,
            MaximumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize60", 240),
            BackgroundColor = Colors.Transparent
        };
        var countSaveShelf = new Picker
        {
            Title = "Save count to shelf",
            ItemsSource = new List<string> { "No shelf" },
            SelectedIndex = 0,
            MaximumWidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize60", 240),
            BackgroundColor = Colors.Transparent
        };
        _countSearch = countSearch;
        _countShelfFilter = shelfFilter;
        _countSort = countSort;
        _countSaveShelf = countSaveShelf;
        foreach (var picker in new[] { shelfFilter, countSort, countSaveShelf })
            SetThemeColor(picker, Picker.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        SetThemeColor(countSearch, Entry.TextColorProperty, "ThemeForegroundLight", "ThemeForegroundDark");
        var filters = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star)],
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            ColumnSpacing = TailwindScale.Space(2),
            RowSpacing = TailwindScale.Space(1),
            MaximumWidthRequest = 960,
            HorizontalOptions = LayoutOptions.Center
        };
        filters.Add(countSearch);
        filters.Add(shelfFilter, 1);
        filters.Add(countSort, 0, 1);
        filters.Add(countSaveShelf, 1, 1);
        Workspace.Children.Add(filters);
        var actions = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        actions.Children.Add(CreateButton("View counts", async () => await PageLayout.NavigateToAsync("/stock/count/all")));
        if (canSave)
        {
            actions.Children.Add(CreateButton("Create shelf", CreateCountShelfAsync));
            actions.Children.Add(CreateButton("Save stock count", SaveCountAsync));
        }
        Workspace.Children.Add(actions);
        _countRows = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = _countRows
        });
        var paging = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        paging.Children.Add(CreateActionButton("Previous", () =>
        {
            _countPage = Math.Max(1, _countPage - 1);
            RenderCountRows();
        }));
        _countPageStatus = CreateLabel(string.Empty);
        paging.Children.Add(_countPageStatus);
        paging.Children.Add(CreateActionButton("Next", () =>
        {
            _countPage++;
            RenderCountRows();
        }));
        Workspace.Children.Add(paging);
        var loading = AddLoadingCards(5);
        var response = await InventoryApi.GetAsync<InventoryCountProductsResponse>(
            PageLayout.ApiBaseUrl,
            $"api/inventory/stock-counts?mode=products&date={_selectedDate:yyyy-MM-dd}");
        RemoveLoadingCards(loading);
        _countProducts = response.Products;
        _countShelves = response.Shelves;
        _countEntries.Clear();
        _countExpiryEntries.Clear();
        _countDifferenceLabels.Clear();
        foreach (var product in _countProducts)
            product.ExpiryInput = product.Expiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var shelves = _countShelves.OrderBy(shelf => shelf.Name, StringComparer.OrdinalIgnoreCase).ToList();
        _countShelfFilter.ItemsSource = new List<string> { "All shelves", "Unassigned" }
            .Concat(shelves.Select(shelf => shelf.Name)).ToList();
        _countShelfFilter.SelectedIndex = 0;
        _countSaveShelf.ItemsSource = new List<string> { "No shelf" }.Concat(shelves.Select(shelf => shelf.Name)).ToList();
        _countSaveShelf.SelectedIndex = 0;
        _countSearch.TextChanged += (_, _) => { _countPage = 1; RenderCountRows(); };
        _countShelfFilter.SelectedIndexChanged += (_, _) => { _countPage = 1; RenderCountRows(); };
        _countSort.SelectedIndexChanged += (_, _) => { _countPage = 1; RenderCountRows(); };
        RenderCountRows();
    }

    private void RenderCountRows()
    {
        if (_countRows is null)
            return;
        _countRows.Children.Clear();
        _countDifferenceLabels.Clear();
        var query = _countSearch?.Text?.Trim() ?? string.Empty;
        var shelfFilter = _countShelfFilter?.SelectedItem as string;
        var filtered = _countProducts
            .Where(product => product.ProductName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Where(product => shelfFilter == "Unassigned"
                ? string.IsNullOrWhiteSpace(product.ShelfName)
                : shelfFilter is null or "All shelves" || string.Equals(product.ShelfName, shelfFilter, StringComparison.OrdinalIgnoreCase));
        var sorted = (_countSort?.SelectedIndex ?? 0) switch
        {
            1 => filtered.OrderBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase),
            2 => filtered.OrderByDescending(product => product.SalesPrice ?? 0),
            3 => filtered.OrderBy(product => product.ShelfName, StringComparer.OrdinalIgnoreCase).ThenBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase),
            _ => filtered.OrderBy(product => product.CountedPcs.HasValue || _countEntries.ContainsKey(CountProductKey(product)) && ParseNullableNumber(_countEntries[CountProductKey(product)].Text).HasValue)
                .ThenBy(product => product.ProductName, StringComparer.OrdinalIgnoreCase)
        };
        var products = sorted.ToList();
        var pageCount = Math.Max(1, (int)Math.Ceiling(products.Count / (double)StockCountPageSize));
        _countPage = Math.Clamp(_countPage, 1, pageCount);
        if (_countPageStatus is not null)
            _countPageStatus.Text = $"Page {_countPage} of {pageCount} · {products.Count} products";

        var header = CreateCountTableRow();
        var headings = new[] { "Product", "Shelf", "Expected stock", "Expiry", "Sales price", "Count (pcs)", "Difference", "Merge" };
        for (var index = 0; index < headings.Length; index++)
        {
            var label = CreateLabel(headings[index], 12, true);
            label.HorizontalTextAlignment = TextAlignment.Center;
            AddStockTableCell(header, label, index, true);
        }
        _countRows.Children.Add(header);
        var visible = products.Skip((_countPage - 1) * StockCountPageSize).Take(StockCountPageSize);
        foreach (var product in visible)
        {
            var key = CountProductKey(product);
            if (!_countEntries.TryGetValue(key, out var counted))
            {
                counted = NumberEntry("Counted pieces");
                var savedCount = product.SavedCountedPcs ?? product.CountedPcs;
                if (savedCount.HasValue)
                {
                    product.CountedPcs = savedCount;
                    counted.Text = savedCount.Value.ToString(CultureInfo.InvariantCulture);
                }
                counted.TextChanged += (_, args) =>
                {
                    product.CountedPcs = ParseNullableNumber(args.NewTextValue);
                    if (_countDifferenceLabels.TryGetValue(key, out var currentLabel))
                        currentLabel.Text = product.CountedPcs.HasValue
                            ? CountDifferenceText(product.CountedPcs.Value - product.ExpectedPcs, product.PacksPerCarton, product.PcsCount)
                            : "Not counted";
                };
                _countEntries[key] = counted;
            }

            if (!_countExpiryEntries.TryGetValue(key, out var expiry))
            {
                expiry = new Entry
                {
                    Placeholder = "YYYY-MM-DD",
                    Text = product.ExpiryInput,
                    Keyboard = Keyboard.Text
                };
                expiry.TextChanged += (_, args) => product.ExpiryInput = args.NewTextValue;
                _countExpiryEntries[key] = expiry;
            }

            var difference = product.CountedPcs.HasValue ? product.CountedPcs.Value - product.ExpectedPcs : (double?)null;
            var differenceLabel = CreateLabel(difference.HasValue ? CountDifferenceText(difference.Value, product.PacksPerCarton, product.PcsCount) : "Not counted");
            _countDifferenceLabels[key] = differenceLabel;
            var row = CreateCountTableRow();
            AddStockTableCell(row, CreateLabel(product.ProductName, 13, true), 0);
            AddStockTableCell(row, CreateLabel(EmptyAsDash(product.ShelfName)), 1);
            AddStockTableCell(row, CreateLabel($"{product.ExpectedPcs:N0} pcs"), 2);
            AddStockTableCell(row, expiry, 3);
            AddStockTableCell(row, CreateLabel(InventoryApi.MoneyText(product.SalesPrice)), 4);
            AddStockTableCell(row, counted, 5);
            AddStockTableCell(row, differenceLabel, 6);
            if (string.Equals(CommerceSessionState.CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase))
                AddStockTableCell(row, CreateActionButton("Merge", () => _ = MergeCountProductAsync(product)), 7);
            else
                AddStockTableCell(row, CreateLabel("—"), 7);
            _countRows.Children.Add(row);
        }
        if (products.Count == 0)
            _countRows.Children.Add(CreateLabel("No products match this search."));
    }

    private async Task SaveCountAsync()
    {
        var role = CommerceSessionState.CurrentUser?.Role;
        if (!string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase))
        {
            AddMessage("Sign in with an account that can manage stock counts.", true);
            return;
        }
        var rows = _countProducts
            .Select(product =>
            {
                var key = CountProductKey(product);
                _countEntries.TryGetValue(key, out var entry);
                _countExpiryEntries.TryGetValue(key, out var expiryEntry);
                var expiryText = expiryEntry?.Text ?? product.ExpiryInput;
                var expiry = string.IsNullOrWhiteSpace(expiryText) ? product.Expiry : ParseDate(expiryText);
                return new
                {
                    productName = product.ProductName,
                    productKey = key,
                    expectedPcs = product.ExpectedPcs,
                    countedPcs = entry is null ? product.CountedPcs : ParseNullableNumber(entry.Text),
                    expiry = expiry?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty
                };
            })
            .Where(row => row.countedPcs.HasValue || !string.IsNullOrWhiteSpace(row.expiry))
            .ToList();
        if (rows.Count == 0)
        {
            AddMessage("Enter at least one counted quantity before saving.", true);
            return;
        }
        if (_countExpiryEntries.Values.Any(entry => !string.IsNullOrWhiteSpace(entry.Text) && !ParseDate(entry.Text).HasValue))
        {
            AddMessage("Enter expiry dates in YYYY-MM-DD format.", true);
            return;
        }
        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Post, "api/inventory/stock-counts", new
            {
                date = _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                shelfId = _countSaveShelf?.SelectedIndex > 0
                    ? _countShelves.FirstOrDefault(shelf => string.Equals(shelf.Name, _countSaveShelf.SelectedItem as string, StringComparison.OrdinalIgnoreCase))?.Id
                    : null,
                rows
            });
            await PageLayout.NavigateToAsync($"/stock/count/{_selectedDate:yyyy-MM-dd}");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(exception.Message, true);
        }
    }

    private async Task CreateCountShelfAsync()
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
            _countShelves.Add(shelf);
            var shelfNames = (_countShelfFilter?.ItemsSource as IList<string>)?.ToList() ?? new List<string> { "All shelves", "Unassigned" };
            if (!shelfNames.Contains(shelf.Name, StringComparer.OrdinalIgnoreCase))
                shelfNames.Add(shelf.Name);
            if (_countShelfFilter is not null)
            {
                _countShelfFilter.ItemsSource = shelfNames;
                _countShelfFilter.SelectedIndex = 0;
            }
            if (_countSaveShelf is not null)
            {
                var saveNames = (_countSaveShelf.ItemsSource as IList<string>)?.ToList() ?? new List<string> { "No shelf" };
                saveNames.Add(shelf.Name);
                _countSaveShelf.ItemsSource = saveNames;
                _countSaveShelf.SelectedItem = shelf.Name;
            }
            AddMessage("Shelf created.");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(exception.Message, true);
        }
    }

    private async Task MergeCountProductAsync(InventoryCountProduct source)
    {
        var target = await DisplayPromptAsync("Merge product", $"Enter the product name that should keep the records for {source.ProductName}.");
        if (string.IsNullOrWhiteSpace(target) || string.Equals(target.Trim(), source.ProductName, StringComparison.OrdinalIgnoreCase))
            return;
        var confirmed = await DisplayAlertAsync("Confirm merge", $"Merge {source.ProductName} into {target.Trim()}? This changes saved stock, sales, and count records.", "Merge", "Cancel");
        if (!confirmed)
            return;
        try
        {
            await InventoryApi.SendAsync(PageLayout.ApiBaseUrl, HttpMethod.Patch, "api/inventory/stock-counts/merge", new
            {
                sourceProductName = source.ProductName,
                targetProductName = target.Trim()
            });
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            AddMessage(exception.Message, true);
        }
    }

    private static Grid CreateCountTableRow()
    {
        var row = new Grid
        {
            WidthRequest = StockCountTableWidth,
            RowDefinitions = [new RowDefinition(GridLength.Auto)],
            ColumnSpacing = 0
        };
        foreach (var width in new double[] { 320, 145, 145, 160, 130, 145, 250, 125 })
            row.ColumnDefinitions.Add(new ColumnDefinition(width));
        return row;
    }

    private static string CountProductKey(InventoryCountProduct product) =>
        string.IsNullOrWhiteSpace(product.ProductKey) ? product.ProductName : product.ProductKey;

    private static string CountDifferenceText(double difference, double? packsPerCarton, double? piecesPerPack)
    {
        var sign = difference > 0 ? "+" : difference < 0 ? "-" : string.Empty;
        var remaining = Math.Abs(difference);
        var cartonSize = Math.Max(1, (packsPerCarton ?? 1) * (piecesPerPack ?? 1));
        var cartons = (int)Math.Floor(remaining / cartonSize);
        remaining %= cartonSize;
        var packs = (int)Math.Floor(remaining / Math.Max(1, piecesPerPack ?? 1));
        var pieces = (int)(remaining % Math.Max(1, piecesPerPack ?? 1));
        return $"{sign}{cartons} carton(s), {packs} pack(s), {pieces} pcs";
    }

    private async Task RenderCountHistoryAsync(string token)
    {
        var (from, to) = GetRange(token);
        var query = string.IsNullOrWhiteSpace(from) ? string.Empty : $"?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}";
        var loading = AddLoadingCards(4);
        var counts = await InventoryApi.GetAsync<List<InventoryCountRecord>>(PageLayout.ApiBaseUrl, $"api/inventory/stock-counts{query}");
        RemoveLoadingCards(loading);
        Workspace.Children.Add(CreateLabel($"{counts.Count} saved counts", 16, true));
        if (counts.Count == 0)
        {
            AddMessage("No stock counts found for this date range.");
            return;
        }
        var detailArea = new VerticalStackLayout { Spacing = TailwindScale.Space(2) };
        Workspace.Children.Add(detailArea);
        foreach (var count in counts)
        {
            var card = new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(1),
                Children =
                {
                    CreateLabel(InventoryApi.DateText(count.Date), 16, true),
                    CreateLabel($"Shelf: {EmptyAsDash(count.Shelf?.Name)} · Products: {count.TotalLines} · Counted: {count.CountedLines}")
                }
            };
            Workspace.Children.Add(CreateCard(card));
            Workspace.Children.Add(CreateActionButton("View count", () =>
            {
                detailArea.Children.Clear();
                detailArea.Children.Add(CreateLabel($"Count details · {InventoryApi.DateText(count.Date)}", 18, true));
                foreach (var line in count.Lines)
                    detailArea.Children.Add(CreateCard(new VerticalStackLayout
                    {
                        Spacing = TailwindScale.Space(1),
                        Children =
                        {
                            CreateLabel(line.ProductName, 15, true),
                            CreateLabel($"Expected: {line.ExpectedPcs:N0} · Counted: {line.CountedPcs?.ToString("N0") ?? "—"} · Difference: {(line.DifferencePcs ?? line.Difference)?.ToString("N0") ?? "—"}")
                        }
                    }));
            }));
        }
    }
}
