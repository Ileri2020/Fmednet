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

    private void AddCountModeTabs()
    {
        var tabs = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        tabs.Children.Add(CreateCountModeButton("Individual stock count", "individual"));
        tabs.Children.Add(CreateCountModeButton("Multi stock count", "multi"));
        tabs.Children.Add(CreateCountLinkButton("Count history", "/count/all"));
        Workspace.Children.Add(new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = tabs,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        });
    }

    private AppButton CreateCountModeButton(string text, string mode)
    {
        var button = new AppButton
        {
            Text = text,
            Variant = _activeCountMode == mode ? AppButtonVariant.Outline : AppButtonVariant.Primary,
            Size = AppButtonSize.Small,
            CornerRadius = 4,
            ButtonPadding = new Thickness(12, 6),
            HorizontalOptions = LayoutOptions.Start,
            AutomationId = mode
        };
        _countModeButtons.Add(button);
        button.Command = new Command(() =>
        {
            if (_activeCountMode == mode)
                return;

            if (_countModeContentReady)
                _countModeViews[_activeCountMode] = Workspace.Children.ToList();
            _activeCountMode = mode;
            _multiCountRenderVersion++;
            _individualCountLoadingTable = null;
            Workspace.Children.Clear();
            UpdateCountModeButtonStyles();
            if (_countModeViews.TryGetValue(mode, out var cachedViews))
            {
                foreach (var view in cachedViews)
                    Workspace.Children.Add(view);
                _countModeContentReady = true;
            }
            else
            {
                _countModeContentReady = false;
                _ = RenderCountTabInBackgroundAsync();
            }
        });
        return button;
    }

    private void UpdateCountModeButtonStyles()
    {
        foreach (var button in _countModeButtons)
            button.Variant = button.AutomationId == _activeCountMode
                ? AppButtonVariant.Outline
                : AppButtonVariant.Primary;
    }

    private AppButton CreateCountLinkButton(string text, string route)
    {
        var button = new AppButton
        {
            Text = text,
            Variant = AppButtonVariant.Primary,
            Size = AppButtonSize.Small,
            CornerRadius = 0,
            ButtonPadding = new Thickness(8, 4),
            HorizontalOptions = LayoutOptions.Start,
            Command = new Command(async () => await PageLayout.NavigateToAsync(route))
        };
        return button;
    }
}
