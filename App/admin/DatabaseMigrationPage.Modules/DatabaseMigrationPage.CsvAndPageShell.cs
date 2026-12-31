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
}
