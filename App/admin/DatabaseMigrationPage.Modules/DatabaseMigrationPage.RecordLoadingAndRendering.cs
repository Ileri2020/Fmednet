using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Maui.ApplicationModel;
using EEE.Components.Utility;
using Microsoft.Maui.Storage;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class DatabaseMigrationPage
{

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
            details.Children.Add(new Label { Text = detail, FontSize = EEE.Components.UI.TailwindScale.Text("xs"), }.Themed("TextColor", "ThemeMutedForeground"));
        if (!string.IsNullOrWhiteSpace(item.Description))
            details.Children.Add(new Label { Text = item.Description, FontSize = EEE.Components.UI.TailwindScale.Text("xs"), LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 2 });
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
        content.Children.Add(new Label { Text = $"Destination price: {FormatPrice(link.Product.Price)}", FontSize = EEE.Components.UI.TailwindScale.Text("xs") });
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
                content.Children.Add(new Label { Text = match.Description, FontSize = EEE.Components.UI.TailwindScale.Text("xs"), MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation });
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
        content.Children.Add(new Label { Text = item.Category?.Name ?? "Uncategorized", FontSize = EEE.Components.UI.TailwindScale.Text("xs"), }.Themed("TextColor", "ThemeMutedForeground"));
        content.Children.Add(image);
        content.Children.Add(price);
        if (!string.IsNullOrWhiteSpace(item.Description))
            content.Children.Add(new Label { Text = item.Description, FontSize = EEE.Components.UI.TailwindScale.Text("xs"), MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation });
        content.Children.Add(CreateButton("Save inline changes", async () => await SaveQualityProductAsync(item, image.Text, price.Text)));
        return CreateCard(content);
    }
}
