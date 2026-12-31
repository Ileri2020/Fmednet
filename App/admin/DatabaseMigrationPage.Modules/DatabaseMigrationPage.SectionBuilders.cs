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
                WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize60", 240)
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
}
