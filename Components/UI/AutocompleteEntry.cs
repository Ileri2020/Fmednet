namespace EEE.Components.UI;

public sealed class AutocompleteEntry : VerticalStackLayout
{
    private readonly VerticalStackLayout _options;
    private readonly DropdownMenu _optionsMenu;
    private readonly Border _optionsBorder;
    private readonly AbsoluteLayout _inputOverlay;
    private IReadOnlyList<string> _suggestions = Array.Empty<string>();
    private bool _isSelecting;

    public AutocompleteEntry(string placeholder)
    {
        Spacing = 0;
        InputSizing.Apply(this);

        Input = new Entry
        {
            Placeholder = placeholder,
            HeightRequest = 42
        };
        Input.SetAppThemeColor(
            Entry.TextColorProperty,
            (Color)Application.Current!.Resources["ThemeForegroundLight"],
            (Color)Application.Current.Resources["ThemeForegroundDark"]);
        Input.SetAppThemeColor(
            Entry.PlaceholderColorProperty,
            (Color)Application.Current.Resources["ThemeMutedForegroundLight"],
            (Color)Application.Current.Resources["ThemeMutedForegroundDark"]);
        Input.SetAppThemeColor(
            Entry.BackgroundColorProperty,
            (Color)Application.Current.Resources["ThemeBackgroundLight"],
            (Color)Application.Current.Resources["ThemeBackgroundDark"]);

        _options = new VerticalStackLayout { Spacing = 0 };
        var scrollView = new ScrollView
        {
            Orientation = ScrollOrientation.Vertical,
            MaximumHeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize48", 192),
            Content = _options
        };
        _optionsBorder = new Border
        {
            Padding = 4,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 },
            Content = scrollView
        };
        _optionsBorder.SetAppThemeColor(
            Border.BackgroundColorProperty,
            (Color)Application.Current.Resources["ThemeSurfaceLight"],
            (Color)Application.Current.Resources["ThemeSurfaceDark"]);
        var stroke = new SolidColorBrush();
        stroke.SetAppThemeColor(
            SolidColorBrush.ColorProperty,
            (Color)Application.Current.Resources["ThemeBorderLight"],
            (Color)Application.Current.Resources["ThemeBorderDark"]);
        _optionsBorder.Stroke = stroke;

        _inputOverlay = new AbsoluteLayout
        {
            HeightRequest = Input.HeightRequest,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Start
        };
        Input.HorizontalOptions = LayoutOptions.Fill;
        AbsoluteLayout.SetLayoutBounds(Input, new Rect(0, 0, 300, Input.HeightRequest));
        _inputOverlay.Children.Add(Input);

        _optionsMenu = new DropdownMenu
        {
            Content = _optionsBorder,
            ZIndex = 100
        };
        _inputOverlay.SizeChanged += (_, _) =>
        {
            if (_inputOverlay.Width <= 0)
                return;
            AbsoluteLayout.SetLayoutBounds(Input, new Rect(0, 0, _inputOverlay.Width, Input.HeightRequest));
        };
        Children.Add(_inputOverlay);
        Input.TextChanged += OnTextChanged;
        Input.Focused += (_, _) => RefreshOptions();
        Input.Unfocused += (_, _) => Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(150), DismissOptions);
    }

    public Entry Input { get; }
    public int MinimumQueryLength { get; set; } = 3;
    public Func<string, string>? SuggestionLabelSelector { get; set; }

    public void SetSuggestions(IEnumerable<string> suggestions)
    {
        _suggestions = suggestions
            .Where(suggestion => !string.IsNullOrWhiteSpace(suggestion))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        RefreshOptions();
    }

    public void DismissOptions()
    {
        if (AppShell.Current?.SharedLayout is { } sharedLayout)
            sharedLayout.HideAutocompleteDropdown(Input);
        _optionsMenu.IsOpen = false;
    }

    public event Action<object?, string>? SuggestionSelected;

    private void OnTextChanged(object? sender, TextChangedEventArgs args)
    {
        if (!_isSelecting)
            RefreshOptions();
    }

    private void RefreshOptions()
    {
        _options.Children.Clear();
        var query = Input.Text?.Trim() ?? string.Empty;
        if (!Input.IsFocused || query.Length < Math.Max(1, MinimumQueryLength))
        {
            DismissOptions();
            return;
        }

        var matches = _suggestions
            .OrderByDescending(suggestion => suggestion.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .ThenBy(suggestion => suggestion, StringComparer.OrdinalIgnoreCase)
            .Where(suggestion => suggestion.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(8)
            .ToArray();
        foreach (var suggestion in matches)
        {
            var button = new Microsoft.Maui.Controls.Button
            {
                Text = SuggestionLabelSelector?.Invoke(suggestion) ?? suggestion,
                HorizontalOptions = LayoutOptions.Fill,
                HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize9", 36),
                Padding = new Thickness(8, 4),
                CornerRadius = 4,
                FontSize = EEE.Components.UI.TailwindScale.Text("sm"),
                Style = (Style)Application.Current!.Resources["ThemeButtonGhost"]
            };
            button.Clicked += (_, _) =>
            {
                _isSelecting = true;
                Input.Text = suggestion;
                _isSelecting = false;
                DismissOptions();
                SuggestionSelected?.Invoke(this, suggestion);
            };
            _options.Children.Add(button);
        }

        if (matches.Length == 0)
        {
            DismissOptions();
            return;
        }

        if (AppShell.Current?.SharedLayout is { } sharedLayout)
        {
            _inputOverlay.Children.Remove(_optionsMenu);
            _optionsMenu.Content = null;
            sharedLayout.ShowAutocompleteDropdown(Input, _optionsBorder, 192);
            return;
        }

        _optionsMenu.Content ??= _optionsBorder;
        AbsoluteLayout.SetLayoutBounds(_optionsMenu, new Rect(0, Input.HeightRequest, _inputOverlay.Width, -1));
        if (!_inputOverlay.Children.Contains(_optionsMenu))
            _inputOverlay.Children.Add(_optionsMenu);
        _optionsMenu.IsOpen = true;
    }
}
