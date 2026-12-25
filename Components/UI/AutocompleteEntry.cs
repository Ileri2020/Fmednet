namespace EEE.Components.UI;

public sealed class AutocompleteEntry : VerticalStackLayout
{
    private readonly VerticalStackLayout _options;
    private readonly DropdownMenu _optionsMenu;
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
            MaximumHeightRequest = 192,
            Content = _options
        };
        var optionsBorder = new Border
        {
            Padding = 4,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 },
            Content = scrollView
        };
        optionsBorder.SetAppThemeColor(
            Border.BackgroundColorProperty,
            (Color)Application.Current.Resources["ThemeSurfaceLight"],
            (Color)Application.Current.Resources["ThemeSurfaceDark"]);
        var stroke = new SolidColorBrush();
        stroke.SetAppThemeColor(
            SolidColorBrush.ColorProperty,
            (Color)Application.Current.Resources["ThemeBorderLight"],
            (Color)Application.Current.Resources["ThemeBorderDark"]);
        optionsBorder.Stroke = stroke;

        var inputOverlay = new AbsoluteLayout
        {
            HeightRequest = Input.HeightRequest,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Start
        };
        Input.HorizontalOptions = LayoutOptions.Fill;
        AbsoluteLayout.SetLayoutBounds(Input, new Rect(0, 0, 300, Input.HeightRequest));
        inputOverlay.Children.Add(Input);

        _optionsMenu = new DropdownMenu
        {
            Content = optionsBorder,
            ZIndex = 100
        };
        AbsoluteLayout.SetLayoutBounds(_optionsMenu, new Rect(0, Input.HeightRequest, 300, -1));
        inputOverlay.Children.Add(_optionsMenu);
        inputOverlay.SizeChanged += (_, _) =>
        {
            if (inputOverlay.Width <= 0)
                return;
            AbsoluteLayout.SetLayoutBounds(Input, new Rect(0, 0, inputOverlay.Width, Input.HeightRequest));
            AbsoluteLayout.SetLayoutBounds(_optionsMenu, new Rect(0, Input.HeightRequest, inputOverlay.Width, -1));
        };
        Children.Add(inputOverlay);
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
        _optionsMenu.IsOpen = false;
        ZIndex = 0;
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
                HeightRequest = 36,
                Padding = new Thickness(8, 4),
                CornerRadius = 4,
                FontSize = 14,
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

        _optionsMenu.IsOpen = matches.Length > 0;
        ZIndex = matches.Length > 0 ? 100 : 0;
    }
}
