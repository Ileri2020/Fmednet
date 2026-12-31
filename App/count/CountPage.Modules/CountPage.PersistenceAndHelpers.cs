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

    private Task ToggleTableTemplateDropdownAsync()
    {
        if (_tableTemplateDropdown is not null)
            _tableTemplateDropdown.IsOpen = !_tableTemplateDropdown.IsOpen;
        return Task.CompletedTask;
    }

    private static string FormatCountDifference(int difference) => difference switch
    {
        > 0 => $"Excess {difference:N0} pcs",
        < 0 => $"Shortage {Math.Abs(difference):N0} pcs",
        _ => "Exact match"
    };

    private void MoveIndividualDraftLine(int index, int direction)
    {
        var target = index + direction;
        if (target < 0 || target >= _individualDraftLines.Count)
            return;
        (_individualDraftLines[index], _individualDraftLines[target]) =
            (_individualDraftLines[target], _individualDraftLines[index]);
        RenderIndividualLines();
    }

    private void RefreshIndividualSaveButton()
    {
        if (_individualSaveButton is not null)
            _individualSaveButton.IsEnabled = CanSave
                && _individualDraftLines.Any(line => line.CountedPcs.HasValue)
                && !string.IsNullOrWhiteSpace(_individualTableNameValue)
                && !_individualCardHasUncommittedChanges;
    }

    private async Task SaveIndividualCountAsync()
    {
        var name = _individualTableNameEntry?.Text?.Trim() ?? _individualTableNameValue.Trim();
        if (name.Length == 0)
        {
            await DisplayAlertAsync("Count table name", "Enter a name before saving this count table.", "OK");
            return;
        }
        if (!_individualDraftLines.Any(line => line.CountedPcs.HasValue))
        {
            await DisplayAlertAsync("Stock count", "Count at least one product before saving this table.", "OK");
            return;
        }

        var lines = _individualDraftLines.Select((line, index) => new
        {
            productName = line.Product.ProductName,
            countedPcs = line.CountedPcs,
            countOrder = index + 1
        }).ToArray();
        try
        {
            await InventoryApi.SendAsync<StockCountSession>(
                PageLayout.ApiBaseUrl,
                HttpMethod.Post,
                "api/inventory/count",
                new
                {
                    individualTable = true,
                    tableName = name,
                    date = _date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    lines
                });
            _individualDraftLines.Clear();
            _individualTableNameValue = string.Empty;
            _selectedIndividualProduct = null;
            _editingIndividualLine = null;
            ResetSelectedQuantity();
            await DisplayAlertAsync("Stock count", "Count table saved successfully.", "OK");
            await RenderAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Unable to save stock count", exception.Message, "OK");
        }
    }

    private async Task StartNewIndividualTableAsync()
    {
        if (_individualDraftLines.Count > 0 || !string.IsNullOrWhiteSpace(_individualTableNameValue))
        {
            var discard = await DisplayAlertAsync(
                "Start a new table?",
                "This will discard the current unsaved table.",
                "Discard",
                "Cancel");
            if (!discard)
            {
                _isLoadingCountTemplate = true;
                if (_savedTablePicker is not null)
                    _savedTablePicker.SelectedIndex = 0;
                _isLoadingCountTemplate = false;
                return;
            }
        }

        _individualDraftLines.Clear();
        _individualTableNameValue = string.Empty;
        _selectedIndividualProduct = null;
        _editingIndividualLine = null;
        _individualCardHasUncommittedChanges = false;
        ResetSelectedQuantity();
        if (_individualTableNameEntry is not null)
            _individualTableNameEntry.Text = string.Empty;
        if (_individualProductSearch is not null)
            _individualProductSearch.Input.Text = string.Empty;
        if (_tableTemplateDropdown is not null)
            _tableTemplateDropdown.IsOpen = false;
        RenderIndividualLines();
        RenderIndividualSelectedCard();
        RefreshIndividualSaveButton();
    }

    private void ResetSelectedQuantity()
    {
        _individualQuantityMode = "Pieces";
        _individualAutoExpected = false;
        _individualCardHasUncommittedChanges = false;
        _individualPiecesValue = string.Empty;
        _individualCartonsValue = string.Empty;
        _individualPacksValue = string.Empty;
        _individualLoosePiecesValue = string.Empty;
    }

    private static Border CreateIndividualCard(View content) => new()
    {
        Padding = TailwindScale.Space(3),
        Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
        StrokeThickness = 1,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
        BackgroundColor = TailwindScale.ThemeColor("ThemeSurfaceLight", "ThemeSurfaceDark", Colors.White),
        Content = content
    };

    private static AppButton CreateIndividualButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new AppButton
        {
            Text = text,
            Variant = outline ? AppButtonVariant.Outline : AppButtonVariant.Primary,
            Size = AppButtonSize.Small,
            CornerRadius = 4,
            ButtonPadding = new Thickness(12, 6),
            HorizontalOptions = LayoutOptions.Start,
            Command = new Command(async () => await onClick())
        };
        return button;
    }

    private static CountStockDraft CreateCountStockDraft(string productName, bool isNew) => new()
    {
        ProductName = productName,
        IsNewProduct = isNew
    };
}
