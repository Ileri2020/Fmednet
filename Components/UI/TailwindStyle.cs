using System.Globalization;
using System.Runtime.CompilerServices;
using EEE.ClientApp;
using EEE.Components.Utility;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Controls.Shapes;

namespace EEE.Components.UI;

/// <summary>
/// A small, global Tailwind utility adapter for MAUI XAML. It applies native layout
/// values and reevaluates responsive variants as the window changes on resizable platforms.
/// Android fixes its viewport and applies each view's layout once at startup.
/// Values are device-independent units, matching MAUI layout measurements.
/// </summary>
public static class TailwindStyle
{
    public static readonly BindableProperty ClassesProperty = BindableProperty.CreateAttached(
        "Classes", typeof(string), typeof(TailwindStyle), string.Empty, propertyChanged: OnClassesChanged);

    private static readonly ConditionalWeakTable<Microsoft.Maui.Controls.View, ClassObserver> Observers = new();
#if ANDROID
    private static double _androidViewportWidth;
    private static double _androidViewportHeight;
    private static readonly object ThemeObserversLock = new();
    private static readonly HashSet<ClassObserver> LiveThemeObservers = [];
    private static bool _themeChangedHandlerAttached;
#endif

    public static string GetClasses(BindableObject view) => (string)view.GetValue(ClassesProperty);
    public static void SetClasses(BindableObject view, string value) => view.SetValue(ClassesProperty, value);

#if ANDROID
    public static void InitializeAndroidViewport(double windowWidth, double windowHeight)
    {
        if (_androidViewportWidth > 0 && _androidViewportHeight > 0)
            return;

        var display = DeviceDisplay.MainDisplayInfo;
        var density = display.Density > 0 ? display.Density : 1;
        _androidViewportWidth = windowWidth > 0 ? windowWidth : display.Width / density;
        _androidViewportHeight = windowHeight > 0 ? windowHeight : display.Height / density;

        if (_androidViewportWidth <= 0 || _androidViewportHeight <= 0)
            throw new InvalidOperationException("The Android viewport could not be determined at startup.");
    }

    public static void UpdateAndroidViewport(double windowWidth, double windowHeight)
    {
        if (windowWidth <= 0 || windowHeight <= 0)
            return;

        _androidViewportWidth = windowWidth;
        _androidViewportHeight = windowHeight;
    }
#endif

    internal static double GetViewportWidth(double fallback)
    {
#if ANDROID
        return _androidViewportWidth > 0
            ? _androidViewportWidth
            : fallback;
#else
        var width = Application.Current?.Windows.FirstOrDefault()?.Width ?? 0;
        return width > 0 ? width : fallback;
#endif
    }

    private static void OnClassesChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not Microsoft.Maui.Controls.View view) return;
        var observer = Observers.GetValue(view, element => new ClassObserver(element));
        observer.Apply((string?)newValue ?? string.Empty);
    }

    private sealed class ClassObserver
    {
        private readonly Microsoft.Maui.Controls.View _view;
        private string _classes = string.Empty;
        private bool _applying;
        private bool _hasSnapshot;
        private string? _appliedClasses;
        private string? _appliedTokens;
        private double _appliedParentWidth = double.NaN;
        private double _appliedParentHeight = double.NaN;
        private double _appliedWindowWidth = double.NaN;
        private double _appliedWindowHeight = double.NaN;
        private double _appliedViewWidth = double.NaN;
#if ANDROID
        private bool _androidInitialLayoutApplied;
#endif
        private AppTheme? _appliedTheme;
        private readonly double _width;
        private readonly double _height;
        private readonly double _minWidth;
        private readonly double _minHeight;
        private readonly double _maxWidth;
        private readonly double _maxHeight;
        private readonly Thickness _margin;
        private readonly Thickness _padding;
        private readonly LayoutOptions _horizontal;
        private readonly LayoutOptions _vertical;
        private readonly bool _visible;
        private readonly double _opacity;
        private readonly Brush? _background;
        private readonly Brush? _borderStroke;
        private readonly double? _borderStrokeThickness;
        private readonly Shadow? _borderShadow;
        private readonly Color? _labelTextColor;
        private readonly Color? _buttonTextColor;
        private readonly bool _justifyCenter;
        private readonly bool _itemsCenter;
        private readonly bool _overflowClip;
        private readonly int? _gridColumns;
        private readonly int? _gridSmallColumns;
        private readonly int? _gridMediumColumns;
        private readonly int? _gridLargeColumns;
        private readonly int? _gridExtraLargeColumns;
        private readonly int? _gridTwoXlColumns;
        private int? _gridColumn;
        private int? _gridRow;
        private int? _gridColumnSpan;
        private int? _gridRowSpan;
        private int? _flexOrder;
        private bool _gridPlacementCaptured;
        private bool _flexOrderCaptured;
#if !ANDROID
        private Application? _themeApplication;
#endif
        private readonly double _stackSpacing;
        private readonly double _gridColumnSpacing;
        private readonly double _gridRowSpacing;
        private readonly double? _tailwindGridGap;
        private readonly double? _tailwindGridRowGap;
        private readonly double _flexGap;
        private readonly StackOrientation? _stackOrientation;
        private readonly Microsoft.Maui.Layouts.FlexDirection? _flexDirection;
        private readonly TextAlignment? _textAlignment;
        private readonly TextTransform? _textTransform;
        private readonly double? _fontSize;
        private readonly FontAttributes? _fontAttributes;
        private readonly string? _fontFamily;
        private readonly LineBreakMode? _lineBreakMode;
        private readonly int? _maxLines;
        private readonly double? _lineHeight;
        private readonly double? _characterSpacing;
        private readonly Microsoft.Maui.Layouts.FlexWrap? _flexWrap;
        private readonly TailwindJustify? _tailwindJustify;
        private readonly TailwindItems? _tailwindItems;
        private readonly IShape? _borderShape;
        private readonly Thickness? _controlPadding;
        private readonly int? _buttonRadius;
        private readonly double? _buttonFontSize;
        private readonly FontAttributes? _buttonFontAttributes;
        private readonly Dictionary<Microsoft.Maui.Controls.Label, TextAlignment> _descendantTextAlignments = new();
        private VisualElement? _observedParent;
        private RoutedView? _observedRoute;

        public ClassObserver(Microsoft.Maui.Controls.View view)
        {
            _view = view;
            _width = view.WidthRequest; _height = view.HeightRequest;
            _minWidth = view.MinimumWidthRequest; _minHeight = view.MinimumHeightRequest;
            _maxWidth = view.MaximumWidthRequest; _maxHeight = view.MaximumHeightRequest;
            _margin = view.Margin;
            _padding = view is Layout layout ? layout.Padding : Thickness.Zero;
            _horizontal = view.HorizontalOptions; _vertical = view.VerticalOptions;
            _visible = view.IsVisible; _opacity = view.Opacity;
            _background = view.Background;
            _borderStroke = view is Border border ? border.Stroke : null;
            _borderStrokeThickness = view is Border strokeBorder ? strokeBorder.StrokeThickness : null;
            _borderShadow = view is Border shadowBorder ? shadowBorder.Shadow : null;
            _labelTextColor = view is Microsoft.Maui.Controls.Label capturedTextLabel ? capturedTextLabel.TextColor : null;
            _buttonTextColor = view is Microsoft.Maui.Controls.Button textButton ? textButton.TextColor : null;
            _justifyCenter = TailwindLayout.GetJustifyCenter(view);
            _itemsCenter = TailwindLayout.GetItemsCenter(view);
            _overflowClip = TailwindLayout.GetOverflowClip(view);
            _gridColumns = view is TailwindGrid columnsGrid ? columnsGrid.Columns : null;
            _gridSmallColumns = view is TailwindGrid smallGrid ? smallGrid.SmallColumns : null;
            _gridMediumColumns = view is TailwindGrid mediumGrid ? mediumGrid.MediumColumns : null;
            _gridLargeColumns = view is TailwindGrid largeGrid ? largeGrid.LargeColumns : null;
            _gridExtraLargeColumns = view is TailwindGrid xlGrid ? xlGrid.ExtraLargeColumns : null;
            _gridTwoXlColumns = view is TailwindGrid twoXlGrid ? twoXlGrid.TwoXlColumns : null;
            _stackSpacing = view is StackLayout stack ? stack.Spacing : 0;
            _gridColumnSpacing = view is Grid grid ? grid.ColumnSpacing : 0;
            _gridRowSpacing = view is Grid gridRows ? gridRows.RowSpacing : 0;
            _tailwindGridGap = view is TailwindGrid gapGrid ? gapGrid.Gap : null;
            _tailwindGridRowGap = view is TailwindGrid tailwindGridRows ? tailwindGridRows.RowGap : null;
            _flexGap = view is TailwindFlexLayout tailwindFlex ? tailwindFlex.Gap : 0;
            _stackOrientation = view is StackLayout orientedStack ? orientedStack.Orientation : null;
            _flexDirection = view is FlexLayout orientedFlex ? orientedFlex.Direction : null;
            _textAlignment = view is Microsoft.Maui.Controls.Label textLabel ? textLabel.HorizontalTextAlignment : null;
            _textTransform = view is Microsoft.Maui.Controls.Label transformedLabel ? transformedLabel.TextTransform : null;
            _fontSize = view is Microsoft.Maui.Controls.Label fontLabel ? fontLabel.FontSize : null;
            _fontAttributes = FontAttributesOf(view);
            _fontFamily = FontFamilyOf(view);
            _lineBreakMode = view is Microsoft.Maui.Controls.Label breakLabel ? breakLabel.LineBreakMode : null;
            _maxLines = view is Microsoft.Maui.Controls.Label linesLabel ? linesLabel.MaxLines : null;
            _lineHeight = view is Microsoft.Maui.Controls.Label heightLabel ? heightLabel.LineHeight : null;
            _characterSpacing = view is Microsoft.Maui.Controls.Label spacingLabel ? spacingLabel.CharacterSpacing : null;
            _flexWrap = view is FlexLayout wrapLayout ? wrapLayout.Wrap : null;
            _tailwindJustify = view is TailwindFlexLayout justifyFlex ? justifyFlex.Justify : null;
            _tailwindItems = view is TailwindFlexLayout itemsFlex ? itemsFlex.Items : null;
            _borderShape = view is Border borderShape ? borderShape.StrokeShape : null;
            _controlPadding = view switch { Border paddedBorder => paddedBorder.Padding, Microsoft.Maui.Controls.Button button => button.Padding, _ => null };
            _buttonRadius = view is Microsoft.Maui.Controls.Button roundedButton ? roundedButton.CornerRadius : null;
            _buttonFontSize = view is Microsoft.Maui.Controls.Button fontButton ? fontButton.FontSize : null;
            _buttonFontAttributes = view is Microsoft.Maui.Controls.Button attributeButton ? attributeButton.FontAttributes : null;
            CaptureDescendantTextAlignments();
            _hasSnapshot = true;
            AttachParent();
            AttachRouteRoot();
            view.SizeChanged += (_, _) => Reapply();
            view.Loaded += (_, _) =>
            {
                CaptureDescendantTextAlignments();
                AttachParent();
                AttachRouteRoot();
                AttachTheme();
                Reapply();
            };
            view.Unloaded += (_, _) =>
            {
                DetachTheme();
                DetachRouteRoot();
            };
            view.ParentChanged += (_, _) =>
            {
                AttachParent();
                AttachRouteRoot();
                Reapply();
            };
        }

        public void Apply(string classes)
        {
            _classes = classes;
            Reapply();
        }

        private void CaptureDescendantTextAlignments()
        {
            foreach (var label in DescendantLabels(_view))
                _descendantTextAlignments.TryAdd(label, label.HorizontalTextAlignment);
        }

        private void Reapply()
        {
            if (_applying || !_hasSnapshot || !_view.IsLoaded) return;
            AttachParent();
#if ANDROID
            var currentTheme = CurrentTheme();
            if (_androidInitialLayoutApplied
                && _appliedClasses == _classes
                && _appliedTheme == currentTheme
                && Math.Abs(_appliedWindowWidth - WindowWidth()) < 0.5
                && Math.Abs(_appliedWindowHeight - WindowHeight()) < 0.5)
                return;
#endif
            _applying = true;
            try
            {
                var width = WindowWidth();
                if (width <= 0) width = _view.Width;
                var parentWidth = (_view.Parent as VisualElement)?.Width ?? width;
                if (parentWidth <= 0) parentWidth = width;
                var availableHeight = (_view.Parent as VisualElement)?.Height ?? 0;
                var tokens = ApplicableTokens(width).ToArray();
#if ANDROID
                if (_view.Parent is VisualElement parent
                    && (parent.Width <= 0
                        || (tokens.Any(IsParentRelativeHeightToken) && parent.Height <= 0)))
                    return;
#endif
                var tokenKey = string.Join("|", tokens.Select(item => $"{item.MinWidth}:{item.Token}"));
                var theme = CurrentTheme();
                var sameStyle = _appliedClasses == _classes && _appliedTokens == tokenKey && _appliedTheme == theme;
                var windowHeight = WindowHeight();
                if (sameStyle && _appliedParentWidth == parentWidth && _appliedParentHeight == availableHeight
                    && _appliedWindowWidth == width && _appliedWindowHeight == windowHeight
                    && _appliedViewWidth == _view.Width)
                    return;

                EEE.ClientApp.UiPerformance.Style();
                // Restore the original values when the class list or active breakpoint changes.
                // A size notification alone must not reset the entire visual element.
                if (!sameStyle)
                    Restore();
                else if (!tokens.Any(item => IsRelativeSizeToken(item.Token) || item.Token.StartsWith("aspect-", StringComparison.Ordinal)))
                {
                    _appliedParentWidth = parentWidth;
                    _appliedParentHeight = availableHeight;
                    _appliedWindowWidth = width;
                    _appliedWindowHeight = windowHeight;
                    _appliedViewWidth = _view.Width;
                    _appliedTheme = theme;
#if ANDROID
                    _androidInitialLayoutApplied = true;
#endif
                    return;
                }

                foreach (var (token, minWidth) in tokens)
                    ApplyToken(token, parentWidth, availableHeight, minWidth);
                ApplyVisualUtilities(tokens.Select(item => item.Token).ToArray(), theme);

                // Tailwind's `w-full max-w-* mx-auto` means a responsive, capped
                // container. Center alone gives MAUI a content-sized control, so
                // explicitly size it to the parent (up to its maximum width).
                if (tokens.Any(item => item.Token == "w-full"))
                {
                    var targetWidth = parentWidth;
                    if (_view.MaximumWidthRequest > 0)
                        targetWidth = Math.Min(targetWidth, _view.MaximumWidthRequest);
                    _view.WidthRequest = targetWidth;
                    _view.HorizontalOptions = tokens.Any(item => item.Token == "mx-auto")
                        ? LayoutOptions.Center
                        : LayoutOptions.Fill;
                }
                _appliedClasses = _classes;
                _appliedTokens = tokenKey;
                _appliedParentWidth = parentWidth;
                _appliedParentHeight = availableHeight;
                _appliedWindowWidth = width;
                _appliedWindowHeight = windowHeight;
                _appliedViewWidth = _view.Width;
#if ANDROID
                _androidInitialLayoutApplied = true;
#endif
            }
            finally { _applying = false; }
        }

#if ANDROID
        private static bool IsParentRelativeHeightToken((string Token, double MinWidth) item) =>
            item.Token is "h-full" or "min-h-full" or "max-h-full"
            || item.Token.Contains('%')
            || item.Token.Contains("vh", StringComparison.OrdinalIgnoreCase);
#endif

        private static bool IsRelativeSizeToken(string token) =>
            token.EndsWith("-full", StringComparison.Ordinal) || token.Contains('%') || token.Contains('/')
            || token.Contains("vw", StringComparison.OrdinalIgnoreCase)
            || token.Contains("vh", StringComparison.OrdinalIgnoreCase)
            || token.Contains("screen", StringComparison.Ordinal);

        private void AttachParent()
        {
            var parent = _view.Parent as VisualElement;
            if (parent is Grid grid && !_gridPlacementCaptured)
            {
                _gridColumn = grid.GetColumn((Microsoft.Maui.IView)_view);
                _gridRow = grid.GetRow((Microsoft.Maui.IView)_view);
                _gridColumnSpan = grid.GetColumnSpan((Microsoft.Maui.IView)_view);
                _gridRowSpan = grid.GetRowSpan((Microsoft.Maui.IView)_view);
                _gridPlacementCaptured = true;
            }
            if (parent is FlexLayout && !_flexOrderCaptured)
            {
                _flexOrder = FlexLayout.GetOrder(_view);
                _flexOrderCaptured = true;
            }
            if (ReferenceEquals(parent, _observedParent)) return;
            if (_observedParent is not null) _observedParent.SizeChanged -= OnParentSizeChanged;
            _observedParent = parent;
            if (_observedParent is not null) _observedParent.SizeChanged += OnParentSizeChanged;
        }

        private void AttachTheme()
        {
            if (_observedRoute is { IsRouteActive: false })
            {
                DetachTheme();
                return;
            }

            var application = Application.Current;
#if ANDROID
            if (application is null)
                return;

            lock (ThemeObserversLock)
            {
                if (!_themeChangedHandlerAttached)
                {
                    application.RequestedThemeChanged += OnApplicationRequestedThemeChanged;
                    _themeChangedHandlerAttached = true;
                }
                LiveThemeObservers.Add(this);
            }
#else
            if (ReferenceEquals(application, _themeApplication))
                return;
            DetachTheme();
            if (application is null)
                return;
            _themeApplication = application;
            _themeApplication.RequestedThemeChanged += OnRequestedThemeChanged;
#endif
        }

        private void DetachTheme()
        {
#if ANDROID
            lock (ThemeObserversLock)
                LiveThemeObservers.Remove(this);
#else
            if (_themeApplication is null)
                return;
            _themeApplication.RequestedThemeChanged -= OnRequestedThemeChanged;
            _themeApplication = null;
#endif
        }

        private void AttachRouteRoot()
        {
            RoutedView? route = null;
            Element? element = _view;
            while (element is not null)
            {
                if (element is RoutedView routeView)
                {
                    route = routeView;
                    break;
                }
                element = element.Parent;
            }

            if (ReferenceEquals(route, _observedRoute))
                return;
            DetachTheme();
            if (_observedRoute is not null)
                _observedRoute.RouteActivationChanged -= OnRouteActivationChanged;
            _observedRoute = route;
            if (_observedRoute is not null)
                _observedRoute.RouteActivationChanged += OnRouteActivationChanged;
            AttachTheme();
        }

        private void DetachRouteRoot()
        {
            if (_observedRoute is null)
                return;
            _observedRoute.RouteActivationChanged -= OnRouteActivationChanged;
            _observedRoute = null;
        }

        private void OnRouteActivationChanged(RoutedView route, bool isActive)
        {
            if (!isActive)
            {
                DetachTheme();
                return;
            }

            AttachTheme();
            var theme = CurrentTheme();
            if (_appliedTheme != theme)
                ApplyThemeColorsOnly(theme);
            Reapply();
        }

#if ANDROID
        private static void OnApplicationRequestedThemeChanged(object? sender, AppThemeChangedEventArgs args)
        {
            ClassObserver[] observers;
            lock (ThemeObserversLock)
                observers = LiveThemeObservers.ToArray();

            foreach (var observer in observers)
                observer.OnRequestedThemeChanged(sender, args);
        }
#endif

        private void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs args)
        {
            var theme = CurrentTheme();
            if (_appliedTheme != theme)
                ApplyThemeColorsOnly(theme);
        }

        private void ApplyThemeColorsOnly(AppTheme theme)
        {
            if (!_view.IsLoaded)
                return;

            var tokens = ApplicableTokens(WindowWidth()).Select(item => item.Token).ToArray();
            ApplyVisualUtilities(tokens, theme, colorsOnly: true);
            _appliedTheme = theme;
        }

        private void OnParentSizeChanged(object? sender, EventArgs args) => Reapply();

        private void Restore()
        {
            _view.WidthRequest = _width; _view.HeightRequest = _height;
            _view.MinimumWidthRequest = _minWidth; _view.MinimumHeightRequest = _minHeight;
            _view.MaximumWidthRequest = _maxWidth; _view.MaximumHeightRequest = _maxHeight;
            _view.HorizontalOptions = _horizontal; _view.VerticalOptions = _vertical;
            _view.IsVisible = _visible; _view.Opacity = _opacity;
            _view.Background = _background ?? new SolidColorBrush(Colors.Transparent);
            if (_view is Border restoredBorder)
            {
                restoredBorder.Stroke = _borderStroke ?? new SolidColorBrush(Colors.Transparent);
                if (_borderStrokeThickness is double strokeThickness) restoredBorder.StrokeThickness = strokeThickness;
                restoredBorder.Shadow = _borderShadow ?? new Shadow { Brush = Colors.Transparent, Opacity = 0 };
            }
            if (_labelTextColor is Color labelTextColor && _view is Microsoft.Maui.Controls.Label restoredTextLabel)
                restoredTextLabel.TextColor = labelTextColor;
            if (_buttonTextColor is Color buttonTextColor && _view is Microsoft.Maui.Controls.Button restoredTextButton)
                restoredTextButton.TextColor = buttonTextColor;
            TailwindLayout.SetJustifyCenter(_view, _justifyCenter);
            TailwindLayout.SetItemsCenter(_view, _itemsCenter);
            TailwindLayout.SetOverflowClip(_view, _overflowClip);
            if (_gridColumns is int columns && _view is TailwindGrid grid) grid.Columns = columns;
            if (_view is TailwindGrid responsiveGrid)
            {
                if (_gridSmallColumns is int small) responsiveGrid.SmallColumns = small;
                if (_gridMediumColumns is int medium) responsiveGrid.MediumColumns = medium;
                if (_gridLargeColumns is int large) responsiveGrid.LargeColumns = large;
                if (_gridExtraLargeColumns is int extraLarge) responsiveGrid.ExtraLargeColumns = extraLarge;
                if (_gridTwoXlColumns is int twoXl) responsiveGrid.TwoXlColumns = twoXl;
            }
            if (_view.Parent is Grid && _view is Microsoft.Maui.Controls.View gridChild)
            {
                if (_gridColumn is int column) Grid.SetColumn(gridChild, column);
                if (_gridRow is int row) Grid.SetRow(gridChild, row);
                if (_gridColumnSpan is int columnSpan) Grid.SetColumnSpan(gridChild, columnSpan);
                if (_gridRowSpan is int rowSpan) Grid.SetRowSpan(gridChild, rowSpan);
                if (_view.Parent is TailwindGrid parentTailwindGrid) parentTailwindGrid.RefreshLayout();
            }
            if (_view.Parent is FlexLayout && _view is Microsoft.Maui.Controls.View flexChild && _flexOrder is int order)
                FlexLayout.SetOrder(flexChild, order);
            if (_view is StackLayout stack)
            {
                stack.Spacing = _stackSpacing;
                if (_stackOrientation is StackOrientation orientation) stack.Orientation = orientation;
            }
            if (_view is Grid gridView) { gridView.ColumnSpacing = _gridColumnSpacing; gridView.RowSpacing = _gridRowSpacing; }
            if (_view is TailwindGrid restoredTailwindGrid)
            {
                if (_tailwindGridGap is double gap) restoredTailwindGrid.Gap = gap;
                if (_tailwindGridRowGap is double rowGap) restoredTailwindGrid.RowGap = rowGap;
            }
            if (_view is TailwindFlexLayout flex) flex.Gap = _flexGap;
            if (_view is TailwindFlexLayout tailwindFlex)
            {
                if (_tailwindJustify is TailwindJustify justify) tailwindFlex.Justify = justify;
                if (_tailwindItems is TailwindItems items) tailwindFlex.Items = items;
            }
            if (_view is FlexLayout flexView && _flexDirection is Microsoft.Maui.Layouts.FlexDirection direction) flexView.Direction = direction;
            if (_view is FlexLayout wrapView && _flexWrap is Microsoft.Maui.Layouts.FlexWrap wrap) wrapView.Wrap = wrap;
            if (_view is Border borderView) borderView.StrokeShape = _borderShape;
            if (_controlPadding is Thickness controlPadding)
            {
                if (_view is Border paddedBorder) paddedBorder.Padding = controlPadding;
                if (_view is Microsoft.Maui.Controls.Button paddedButton) paddedButton.Padding = controlPadding;
            }
            if (_buttonRadius is int buttonRadius && _view is Microsoft.Maui.Controls.Button button) button.CornerRadius = buttonRadius;
            if (_view is Microsoft.Maui.Controls.Button fontButton)
            {
                if (_buttonFontSize is double fontSize) fontButton.FontSize = fontSize;
                if (_buttonFontAttributes is FontAttributes buttonFontAttributes) fontButton.FontAttributes = buttonFontAttributes;
            }
            if (_fontAttributes is FontAttributes restoredFontAttributes)
                SetFontAttributes(_view, restoredFontAttributes);
            SetFontFamily(_view, _fontFamily);
            if (_view is Microsoft.Maui.Controls.Label restoredLabel)
            {
                if (_textAlignment is TextAlignment alignment) restoredLabel.HorizontalTextAlignment = alignment;
                if (_textTransform is TextTransform textTransform) restoredLabel.TextTransform = textTransform;
                if (_fontSize is double size) restoredLabel.FontSize = size;
                if (_lineBreakMode is LineBreakMode breakMode) restoredLabel.LineBreakMode = breakMode;
                if (_maxLines is int maxLines) restoredLabel.MaxLines = maxLines;
                if (_lineHeight is double lineHeight) restoredLabel.LineHeight = lineHeight;
                if (_characterSpacing is double characterSpacing) restoredLabel.CharacterSpacing = characterSpacing;
            }
            foreach (var (label, alignment) in _descendantTextAlignments)
                if (!HasTextAlignmentClass(label))
                    label.HorizontalTextAlignment = alignment;
            _view.Margin = _margin;
            if (_view is Layout layout) layout.Padding = _padding;
        }

        private IEnumerable<(string Token, double MinWidth)> ApplicableTokens(double width)
        {
            var applicable = new List<(string Token, double MinWidth, int Index)>();
            var index = 0;
            foreach (var raw in _classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var colon = raw.IndexOf(':');
                if (colon < 0) { applicable.Add((raw, 0, index++)); continue; }
                var variant = raw[..colon];
                var threshold = variant switch
                {
                    "sm" => TailwindScale.BreakpointSm, "md" => TailwindScale.BreakpointMd,
                    "lg" => TailwindScale.BreakpointLg, "xl" => TailwindScale.BreakpointXl,
                    "2xl" => TailwindScale.Breakpoint2Xl, _ => double.PositiveInfinity
                };
                if (width >= threshold) applicable.Add((raw[(colon + 1)..], threshold, index));
                index++;
            }
            foreach (var item in applicable.OrderBy(item => item.MinWidth).ThenBy(item => item.Index))
                yield return (item.Token, item.MinWidth);
        }

        private static FontAttributes? FontAttributesOf(Microsoft.Maui.Controls.View view) => view switch
        {
            Microsoft.Maui.Controls.Label label => label.FontAttributes,
            Entry entry => entry.FontAttributes,
            Editor editor => editor.FontAttributes,
            Picker picker => picker.FontAttributes,
            SearchBar searchBar => searchBar.FontAttributes,
            DatePicker datePicker => datePicker.FontAttributes,
            TimePicker timePicker => timePicker.FontAttributes,
            _ => null
        };

        private static string? FontFamilyOf(Microsoft.Maui.Controls.View view) => view switch
        {
            Microsoft.Maui.Controls.Label label => label.FontFamily,
            Entry entry => entry.FontFamily,
            Editor editor => editor.FontFamily,
            Picker picker => picker.FontFamily,
            SearchBar searchBar => searchBar.FontFamily,
            DatePicker datePicker => datePicker.FontFamily,
            TimePicker timePicker => timePicker.FontFamily,
            _ => null
        };

        private static void SetFontAttributes(Microsoft.Maui.Controls.View view, FontAttributes attributes)
        {
            switch (view)
            {
                case Microsoft.Maui.Controls.Label label: label.FontAttributes = attributes; break;
                case Entry entry: entry.FontAttributes = attributes; break;
                case Editor editor: editor.FontAttributes = attributes; break;
                case Picker picker: picker.FontAttributes = attributes; break;
                case SearchBar searchBar: searchBar.FontAttributes = attributes; break;
                case DatePicker datePicker: datePicker.FontAttributes = attributes; break;
                case TimePicker timePicker: timePicker.FontAttributes = attributes; break;
            }
        }

        private static void SetFontFamily(Microsoft.Maui.Controls.View view, string? family)
        {
            switch (view)
            {
                case Microsoft.Maui.Controls.Label label: label.FontFamily = family; break;
                case Entry entry: entry.FontFamily = family; break;
                case Editor editor: editor.FontFamily = family; break;
                case Picker picker: picker.FontFamily = family; break;
                case SearchBar searchBar: searchBar.FontFamily = family; break;
                case DatePicker datePicker: datePicker.FontFamily = family; break;
                case TimePicker timePicker: timePicker.FontFamily = family; break;
            }
        }

        private static void SetTextFontWeight(Microsoft.Maui.Controls.View view, FontAttributes attributes, string family)
        {
            SetFontAttributes(view, attributes);
            SetFontFamily(view, family);
        }

        private void ApplyToken(string token, double parentWidth, double parentHeight, double minWidth)
        {
            if (token.StartsWith("aspect-", StringComparison.Ordinal))
            {
                if (token == "aspect-auto")
                {
                    _view.HeightRequest = _height;
                    return;
                }
                if (TryAspectRatio(token, out var aspectRatio))
                {
                    var aspectWidth = _view.Width > 0 ? _view.Width : parentWidth;
                    if (aspectWidth > 0)
                        _view.HeightRequest = aspectWidth / aspectRatio;
                }
                return;
            }
            if (token == "hidden") { _view.IsVisible = false; return; }
            if (token is "visible" or "block" or "flex" or "grid") { _view.IsVisible = true; return; }
            if (token == "flex-col")
            {
                if (_view is FlexLayout flexColumn) flexColumn.Direction = Microsoft.Maui.Layouts.FlexDirection.Column;
                else if (_view is StackLayout stackColumn) stackColumn.Orientation = StackOrientation.Vertical;
                return;
            }
            if (token == "flex-row")
            {
                if (_view is FlexLayout flexRow) flexRow.Direction = Microsoft.Maui.Layouts.FlexDirection.Row;
                else if (_view is StackLayout stackRow) stackRow.Orientation = StackOrientation.Horizontal;
                return;
            }
            if (token == "flex-wrap" && _view is FlexLayout wrapFlex) { wrapFlex.Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap; return; }
            if (token == "flex-nowrap" && _view is FlexLayout noWrapFlex) { noWrapFlex.Wrap = Microsoft.Maui.Layouts.FlexWrap.NoWrap; return; }
            if (token == "mx-auto") { _view.HorizontalOptions = LayoutOptions.Center; return; }
            if (token == "my-auto") { _view.VerticalOptions = LayoutOptions.Center; return; }
            if (token == "w-full") { _view.WidthRequest = -1; _view.HorizontalOptions = LayoutOptions.Fill; return; }
            if (token == "w-auto") { _view.WidthRequest = -1; _view.HorizontalOptions = LayoutOptions.Start; return; }
            if (token == "w-screen") { _view.WidthRequest = WindowWidth(); return; }
            if (token == "h-full") { _view.HeightRequest = -1; _view.VerticalOptions = LayoutOptions.Fill; return; }
            if (token == "h-auto") { _view.HeightRequest = -1; _view.VerticalOptions = LayoutOptions.Start; return; }
            if (token == "h-screen") { _view.HeightRequest = WindowHeight(); return; }
            if (token.StartsWith("justify-", StringComparison.Ordinal))
            {
                var justify = token[8..] switch
                {
                    "center" => TailwindJustify.Center, "end" => TailwindJustify.End,
                    "between" => TailwindJustify.SpaceBetween, "around" => TailwindJustify.SpaceAround,
                    "evenly" => TailwindJustify.SpaceEvenly, _ => TailwindJustify.Start
                };
                if (_view is TailwindFlexLayout flex) flex.Justify = justify;
                else if (_view is FlexLayout nativeFlex) nativeFlex.JustifyContent = justify switch
                {
                    TailwindJustify.Center => Microsoft.Maui.Layouts.FlexJustify.Center, TailwindJustify.End => Microsoft.Maui.Layouts.FlexJustify.End,
                    TailwindJustify.SpaceBetween => Microsoft.Maui.Layouts.FlexJustify.SpaceBetween, TailwindJustify.SpaceAround => Microsoft.Maui.Layouts.FlexJustify.SpaceAround,
                    TailwindJustify.SpaceEvenly => Microsoft.Maui.Layouts.FlexJustify.SpaceEvenly, _ => Microsoft.Maui.Layouts.FlexJustify.Start
                };
                else if (token == "justify-center") TailwindLayout.SetJustifyCenter(_view, true);
                return;
            }
            if (token.StartsWith("items-", StringComparison.Ordinal))
            {
                var items = token[6..] switch { "center" => TailwindItems.Center, "end" => TailwindItems.End, "start" => TailwindItems.Start, "baseline" => TailwindItems.Baseline, _ => TailwindItems.Stretch };
                if (_view is TailwindFlexLayout flex) flex.Items = items;
                else if (_view is FlexLayout nativeFlex) nativeFlex.AlignItems = items switch
                {
                    TailwindItems.Center => Microsoft.Maui.Layouts.FlexAlignItems.Center, TailwindItems.End => Microsoft.Maui.Layouts.FlexAlignItems.End,
                    TailwindItems.Start or TailwindItems.Baseline => Microsoft.Maui.Layouts.FlexAlignItems.Start, _ => Microsoft.Maui.Layouts.FlexAlignItems.Stretch
                };
                else if (token == "items-center") TailwindLayout.SetItemsCenter(_view, true);
                return;
            }
            if (token == "overflow-clip" || token == "overflow-hidden") { TailwindLayout.SetOverflowClip(_view, true); return; }
            if (token is "text-left" or "text-center" or "text-right")
            {
                var alignment = token switch { "text-center" => TextAlignment.Center, "text-right" => TextAlignment.End, _ => TextAlignment.Start };
                if (_view is Microsoft.Maui.Controls.Label label)
                    label.HorizontalTextAlignment = alignment;
                else
                    foreach (var descendant in DescendantLabels(_view))
                        if (!HasTextAlignmentClass(descendant))
                            descendant.HorizontalTextAlignment = alignment;
                return;
            }
            if (token == "uppercase" && _view is Microsoft.Maui.Controls.Label uppercaseLabel)
            {
                uppercaseLabel.TextTransform = TextTransform.Uppercase;
                return;
            }
            var gridColumnPrefix = token.StartsWith("grid-cols-", StringComparison.Ordinal) ? "grid-cols-"
                : token.StartsWith("grid-col-", StringComparison.Ordinal) ? "grid-col-" : null;
            if (gridColumnPrefix is not null && _view is TailwindGrid grid && int.TryParse(token[gridColumnPrefix.Length..], out var columns))
            {
                var count = Math.Max(1, columns);
                if (minWidth >= TailwindScale.Breakpoint2Xl) grid.TwoXlColumns = count;
                else if (minWidth >= TailwindScale.BreakpointXl) grid.ExtraLargeColumns = count;
                else if (minWidth >= TailwindScale.BreakpointLg) grid.LargeColumns = count;
                else if (minWidth >= TailwindScale.BreakpointMd) grid.MediumColumns = count;
                else if (minWidth >= TailwindScale.BreakpointSm) grid.SmallColumns = count;
                else grid.Columns = count;
                return;
            }
            if (token.StartsWith("col-span-", StringComparison.Ordinal)
                && _view.Parent is Grid columnGrid
                && _view is Microsoft.Maui.Controls.View columnChild)
            {
                var spanText = token["col-span-".Length..];
                var span = spanText == "full" ? columnGrid.ColumnDefinitions.Count
                    : int.TryParse(spanText, out var parsedSpan) ? parsedSpan : 0;
                if (span > 0)
                {
                    Grid.SetColumnSpan(columnChild, span);
                    if (columnGrid is TailwindGrid tailwindGrid) tailwindGrid.RefreshLayout();
                }
                return;
            }
            if (token.StartsWith("row-span-", StringComparison.Ordinal)
                && _view.Parent is Grid rowGrid
                && _view is Microsoft.Maui.Controls.View rowChild)
            {
                var spanText = token["row-span-".Length..];
                var span = spanText == "full" ? rowGrid.RowDefinitions.Count
                    : int.TryParse(spanText, out var parsedSpan) ? parsedSpan : 0;
                if (span > 0)
                {
                    Grid.SetRowSpan(rowChild, span);
                    if (rowGrid is TailwindGrid tailwindGrid) tailwindGrid.RefreshLayout();
                }
                return;
            }
            if (token.StartsWith("order-", StringComparison.Ordinal)
                && _view.Parent is FlexLayout
                && _view is Microsoft.Maui.Controls.View flexChild
                && int.TryParse(token["order-".Length..], out var order))
            {
                FlexLayout.SetOrder(flexChild, order);
                return;
            }
            if (token.StartsWith("basis-", StringComparison.Ordinal))
            {
                var fraction = token[6..];
                if (fraction.Contains('/') && TryFraction(fraction, out var ratio)) _view.WidthRequest = Math.Max(0, parentWidth * ratio);
                return;
            }
            if (TryDirectional(token, "p", parentWidth, parentHeight, true) || TryDirectional(token, "m", parentWidth, parentHeight, false)) return;
            if (token.StartsWith("gap-", StringComparison.Ordinal))
            {
                var axis = token.Length > 5 && (token[4] is 'x' or 'y') && token[5] == '-' ? token[4] : '\0';
                var gapToken = axis == '\0' ? token[4..] : token[6..];
                if (TrySpacing(gapToken, parentWidth, parentHeight, out var gap))
                {
                    if (_view is TailwindFlexLayout flex) flex.Gap = gap;
                    else if (_view is Grid gridView)
                    {
                        if (axis is '\0' or 'x')
                        {
                            gridView.ColumnSpacing = gap;
                            if (gridView is TailwindGrid tailwindGrid) tailwindGrid.Gap = gap;
                        }
                        if (axis is '\0' or 'y')
                        {
                            gridView.RowSpacing = gap;
                            if (gridView is TailwindGrid tailwindGrid) tailwindGrid.RowGap = gap;
                        }
                    }
                    else if (_view is StackLayout stack) stack.Spacing = gap;
                }
                return;
            }
            if (TrySizeConstraint(token, "max-w-", parentWidth, parentHeight, out var maxWidth)) { _view.MaximumWidthRequest = maxWidth; return; }
            if (TrySizeConstraint(token, "min-w-", parentWidth, parentHeight, out var minWidthValue)) { _view.MinimumWidthRequest = minWidthValue; return; }
            if (TrySizeConstraint(token, "max-h-", parentWidth, parentHeight, out var maxHeight)) { _view.MaximumHeightRequest = maxHeight; return; }
            if (TrySizeConstraint(token, "min-h-", parentWidth, parentHeight, out var minHeight)) { _view.MinimumHeightRequest = minHeight; return; }
            if (TrySizeConstraint(token, "w-", parentWidth, parentHeight, out var width)) { _view.WidthRequest = width; return; }
            if (TrySizeConstraint(token, "h-", parentWidth, parentHeight, out var height)) { _view.HeightRequest = height; return; }
            if (token.StartsWith("text-", StringComparison.Ordinal) && _view is Microsoft.Maui.Controls.Label textLabel)
            {
                if (TryTextSize(token[5..], out var fontSize)) textLabel.FontSize = fontSize;
                else if (TryCssLength(token[5..], parentWidth, parentHeight, out var arbitraryFontSize)) textLabel.FontSize = arbitraryFontSize;
            }
            if (token.StartsWith("text-", StringComparison.Ordinal) && _view is Microsoft.Maui.Controls.Button textButton)
            {
                if (TryTextSize(token[5..], out var fontSize)) textButton.FontSize = fontSize;
                else if (TryCssLength(token[5..], parentWidth, parentHeight, out var arbitraryFontSize)) textButton.FontSize = arbitraryFontSize;
            }
            if (token is "font-bold" or "font-black")
                SetTextFontWeight(_view, FontAttributes.Bold, AppEnvironment.RegularFontFamily);
            if ((token == "font-bold" || token == "font-black") && _view is Microsoft.Maui.Controls.Button boldButton) boldButton.FontAttributes = FontAttributes.Bold;
            if (token == "font-normal")
                SetTextFontWeight(_view, FontAttributes.None, AppEnvironment.RegularFontFamily);
            if (token == "font-normal" && _view is Microsoft.Maui.Controls.Button normalButton) normalButton.FontAttributes = FontAttributes.None;
            if (token == "font-semibold")
                SetTextFontWeight(_view, FontAttributes.None, AppEnvironment.SemiboldFontFamily);
            if (token == "font-medium")
                SetTextFontWeight(_view, FontAttributes.None, AppEnvironment.RegularFontFamily);
            if (token == "font-serif" && _view is Microsoft.Maui.Controls.Label serif) serif.FontFamily = "Georgia";
            if (token == "truncate" && _view is Microsoft.Maui.Controls.Label truncated)
            {
                truncated.LineBreakMode = LineBreakMode.TailTruncation;
                truncated.MaxLines = 1;
            }
            if (token.StartsWith("leading-", StringComparison.Ordinal) && _view is Microsoft.Maui.Controls.Label lineLabel)
            {
                var lineHeight = token[8..] switch { "tight" => 1.15, "snug" => 1.35, "normal" => 1.5, "relaxed" => 1.625, "loose" => 2d, _ => 0d };
                if (lineHeight > 0) lineLabel.LineHeight = lineHeight;
            }
            if (token.StartsWith("tracking-", StringComparison.Ordinal) && _view is Microsoft.Maui.Controls.Label trackingLabel)
            {
                var tracking = token[9..] switch { "tighter" => -0.8, "tight" => -0.3, "normal" => 0d, "wide" => 0.5, "wider" => 0.8, "widest" => 1.6, _ => double.NaN };
                if (!double.IsNaN(tracking)) trackingLabel.CharacterSpacing = tracking;
            }
            if (token.StartsWith("opacity-", StringComparison.Ordinal) && int.TryParse(token[8..], out var opacity))
                _view.Opacity = Math.Clamp(opacity / 100d, 0, 1);
            if (token.StartsWith("rounded-", StringComparison.Ordinal) && _view is Border border)
            {
                var radius = token[8..] switch { "none" => 0, "sm" => 4, "md" => 6, "lg" => 8, "xl" => 12, "2xl" => 16, "3xl" => 24, "full" => 999, _ => -1 };
                if (radius >= 0) border.StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(radius) };
            }
            if (token.StartsWith("rounded-", StringComparison.Ordinal) && _view is Microsoft.Maui.Controls.Button roundedButton)
            {
                var radius = token[8..] switch
                {
                    "none" => 0,
                    "sm" => 4,
                    "md" or "lg" or "xl" or "2xl" or "3xl" or "full" => 6,
                    _ => -1
                };
                if (radius >= 0) roundedButton.CornerRadius = radius;
            }
        }

        private void ApplyVisualUtilities(string[] tokens, AppTheme theme, bool colorsOnly = false)
        {
            var isDark = theme == AppTheme.Dark;
            var gradient = tokens.LastOrDefault(token => token.StartsWith("bg-gradient-to-", StringComparison.Ordinal));
            var colorStops = new[]
            {
                (Prefix: "from-", Offset: 0f),
                (Prefix: "via-", Offset: 0.5f),
                (Prefix: "to-", Offset: 1f)
            };
            var stops = colorStops
                .Select(stop => (stop.Prefix, stop.Offset, Token: tokens.LastOrDefault(token => token.StartsWith(stop.Prefix, StringComparison.Ordinal))))
                .Where(stop => stop.Token is not null)
                .Select(stop => TryResolveThemeColor(stop.Token![stop.Prefix.Length..], isDark, out var color)
                    ? new GradientStop(color, stop.Offset)
                    : null)
                .Where(stop => stop is not null)
                .Cast<GradientStop>()
                .ToArray();

            if (gradient is not null && stops.Length > 0)
            {
                var (start, end) = gradient["bg-gradient-to-".Length..] switch
                {
                    "r" => (new Point(0, 0.5), new Point(1, 0.5)),
                    "b" => (new Point(0, 0), new Point(0, 1)),
                    "tr" => (new Point(0, 1), new Point(1, 0)),
                    "tl" => (new Point(1, 1), new Point(0, 0)),
                    "bl" => (new Point(1, 0), new Point(0, 1)),
                    _ => (new Point(0, 0), new Point(1, 1))
                };
                var gradientStops = new GradientStopCollection();
                foreach (var stop in stops)
                    gradientStops.Add(stop);
                _view.Background = new LinearGradientBrush(gradientStops, start, end);
            }
            else
            {
                var backgroundToken = tokens.LastOrDefault(token =>
                    token.StartsWith("bg-", StringComparison.Ordinal)
                    && TryResolveThemeColor(token[3..], isDark, out _));
                if (backgroundToken is not null
                    && TryResolveThemeColor(backgroundToken[3..], isDark, out var backgroundColor))
                    _view.Background = new SolidColorBrush(backgroundColor);
            }

            if (_view is Border border)
            {
                if (!colorsOnly && tokens.Contains("border", StringComparer.Ordinal))
                    border.StrokeThickness = 1;
                var borderToken = tokens.LastOrDefault(token =>
                    token.StartsWith("border-", StringComparison.Ordinal)
                    && TryResolveThemeColor(token[7..], isDark, out _));
                if (borderToken is not null
                    && TryResolveThemeColor(borderToken[7..], isDark, out var borderColor))
                {
                    if (!colorsOnly)
                        border.StrokeThickness = 1;
                    border.Stroke = new SolidColorBrush(borderColor);
                }

                var shadowSize = tokens.LastOrDefault(token => token is "shadow-sm" or "shadow-md" or "shadow-lg");
                var shadowColorToken = tokens.LastOrDefault(token =>
                    token.StartsWith("shadow-", StringComparison.Ordinal)
                    && token is not "shadow-sm" and not "shadow-md" and not "shadow-lg"
                    && TryResolveThemeColor(token[7..], isDark, out _));
                if (shadowSize is not null || shadowColorToken is not null)
                {
                    var (radius, offsetY, fallback) = shadowSize switch
                    {
                        "shadow-sm" => (2f, 1f, TailwindScale.ThemeColor("ThemeShadowLight", "ThemeShadowDark", Colors.Transparent)),
                        "shadow-lg" => (18f, 10f, TailwindScale.ThemeColor("ThemeShadowLight", "ThemeShadowDark", Colors.Transparent)),
                        _ => (8f, 4f, TailwindScale.ThemeColor("ThemeShadowLight", "ThemeShadowDark", Colors.Transparent))
                    };
                    var shadowColor = shadowColorToken is not null
                        && TryResolveThemeColor(shadowColorToken[7..], isDark, out var resolvedShadow)
                            ? resolvedShadow
                            : fallback;
                    if (colorsOnly)
                    {
                        if (border.Shadow is { } existingShadow)
                            existingShadow.Brush = new SolidColorBrush(shadowColor);
                    }
                    else
                        border.Shadow = new Shadow
                        {
                            Brush = new SolidColorBrush(shadowColor),
                            Radius = radius,
                            Offset = new Point(0, offsetY),
                            Opacity = 1
                        };
                }
            }

            var textColorToken = tokens.LastOrDefault(token =>
                token.StartsWith("text-", StringComparison.Ordinal)
                && TryResolveThemeColor(token[5..], isDark, out _));
            if (textColorToken is not null
                && TryResolveThemeColor(textColorToken[5..], isDark, out var textColor))
            {
                if (_view is Microsoft.Maui.Controls.Label label)
                    label.TextColor = textColor;
                else if (_view is Microsoft.Maui.Controls.Button button)
                    button.TextColor = textColor;
            }
        }

        private static bool TryResolveThemeColor(string token, bool isDark, out Color color)
        {
            color = Colors.Transparent;
            var parts = token.Split('/', 2);
            var resourcePrefix = parts[0] switch
            {
                "background" => "ThemeBackground",
                "foreground" => "ThemeForeground",
                "card" => "ThemeCard",
                "card-foreground" => "ThemeSurfaceForeground",
                "primary" => "ThemePrimary",
                "primary-foreground" => "ThemePrimaryForeground",
                "secondary" => "ThemeSecondary",
                "secondary-foreground" => "ThemeSecondaryForeground",
                "muted" => "ThemeMuted",
                "muted-foreground" => "ThemeMutedForeground",
                "accent" => "ThemeAccent",
                "accent-secondary" => "ThemeAccentSecondary",
                "accent-foreground" => "ThemeAccentForeground",
                "border" => "ThemeBorder",
                "input" => "ThemeInput",
                "ring" => "ThemeRing",
                "destructive" => "ThemeDestructive",
                "destructive-foreground" => "ThemeDestructiveForeground",
                "mint" => "ThemeMint",
                "mint-foreground" => "ThemeMintForeground",
                "mint-border" => "ThemeMintBorder",
                "white" => "ThemeWhite",
                "black" => "ThemeBlack",
                "transparent" => "ThemeTransparent",
                _ => null
            };
            if (resourcePrefix is null)
                return false;

            if (Application.Current?.Resources.TryGetValue(resourcePrefix + (isDark ? "Dark" : "Light"), out var resource) == true
                && resource is Color themeColor)
            {
                color = themeColor;
            }
            else if (resourcePrefix == "ThemeWhite")
            {
                color = Colors.White;
            }
            else if (resourcePrefix == "ThemeBlack")
            {
                color = Colors.Black;
            }
            else if (resourcePrefix == "ThemeTransparent")
            {
                color = Colors.Transparent;
            }
            else
            {
                return false;
            }

            if (parts.Length == 2)
            {
                if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var percent))
                    return false;
                color = color.WithAlpha(Math.Clamp(percent / 100f, 0, 1));
            }
            return true;
        }

        private static AppTheme CurrentTheme() =>
            Application.Current is { } app
            && (app.UserAppTheme == AppTheme.Dark
                || (app.UserAppTheme == AppTheme.Unspecified && app.RequestedTheme == AppTheme.Dark))
                ? AppTheme.Dark
                : AppTheme.Light;

        private bool TryDirectional(string token, string prefix, double parentWidth, double parentHeight, bool isPadding)
        {
            if (!token.StartsWith(prefix + "-", StringComparison.Ordinal)) return false;
            var axis = token[(prefix.Length + 1)..];
            string? direction = null;
            var separator = axis.IndexOf('-');
            if (separator >= 0) { direction = axis[..separator]; axis = axis[(separator + 1)..]; }
            if (!TrySpacing(axis, parentWidth, parentHeight, out var value)) return false;
            var current = isPadding
                ? (_view switch
                {
                    Layout layout => layout.Padding,
                    Border border => border.Padding,
                    Microsoft.Maui.Controls.Button button => button.Padding,
                    _ => Thickness.Zero
                })
                : (_view is View view ? view.Margin : Thickness.Zero);
            var next = direction switch
            {
                "x" => new Thickness(value, current.Top, value, current.Bottom),
                "y" => new Thickness(current.Left, value, current.Right, value),
                "t" => new Thickness(current.Left, value, current.Right, current.Bottom),
                "b" => new Thickness(current.Left, current.Top, current.Right, value),
                "l" => new Thickness(value, current.Top, current.Right, current.Bottom),
                "r" => new Thickness(current.Left, current.Top, value, current.Bottom),
                null => new Thickness(value), _ => current
            };
            if (isPadding && _view is Layout targetLayout) targetLayout.Padding = next;
            else if (isPadding && _view is Border targetBorder) targetBorder.Padding = next;
            else if (isPadding && _view is Microsoft.Maui.Controls.Button targetButton) targetButton.Padding = next;
            else if (!isPadding && _view is View targetView) targetView.Margin = next;
            return true;
        }

        private bool TrySizeConstraint(string token, string prefix, double parentWidth, double parentHeight, out double value)
        {
            value = 0;
            if (!token.StartsWith(prefix, StringComparison.Ordinal)) return false;
            var key = token[prefix.Length..];
            if (key == "none" && prefix is "max-w-" or "max-h-") { value = -1; return true; }
            if (key == "full") { value = prefix.Contains('w') ? parentWidth : parentHeight; return true; }
            if (key == "screen") { value = prefix.Contains('w') ? WindowWidth() : WindowHeight(); return true; }
            var maxWidthKey = key switch { "xs" => 320, "sm" => 384, "md" => 448, "lg" => 512, "xl" => 576, "2xl" => 672, "3xl" => 768, "4xl" => 896, "5xl" => 1024, "6xl" => 1152, "7xl" => 1280, "prose" => 672, _ => -1 };
            if (prefix == "max-w-" && maxWidthKey > 0) { value = maxWidthKey; return true; }
            if (prefix == "max-w-" && key.StartsWith("screen-", StringComparison.Ordinal))
                return double.TryParse(key[7..] switch { "sm" => "640", "md" => "768", "lg" => "1024", "xl" => "1280", "2xl" => "1536", _ => "" }, out value);
            if (TryFraction(key, out var fraction)) { value = parentWidth * fraction; return true; }
            return TryCssLength(key, parentWidth, parentHeight, out value) || (double.TryParse(key, NumberStyles.Float, CultureInfo.InvariantCulture, out var units) && (value = TailwindScale.Space(units)) >= 0);
        }

        private bool TrySpacing(string token, double parentWidth, double parentHeight, out double value) =>
            TryCssLength(token, parentWidth, parentHeight, out value) ||
            (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var units) && (value = TailwindScale.Space(units)) >= 0);

        private static bool TryCssLength(string token, double parentWidth, double parentHeight, out double value)
        {
            value = 0;
            if (token.StartsWith('[') && token.EndsWith(']')) token = token[1..^1];
            if (token.EndsWith("px", StringComparison.OrdinalIgnoreCase) && TryNumber(token[..^2], out value)) return true;
            if (token.EndsWith("rem", StringComparison.OrdinalIgnoreCase) && TryNumber(token[..^3], out var rem)) { value = rem * 16; return true; }
            if (token.EndsWith("vh", StringComparison.OrdinalIgnoreCase) && TryNumber(token[..^2], out var vh)) { value = WindowHeight() * vh / 100; return true; }
            if (token.EndsWith("vw", StringComparison.OrdinalIgnoreCase) && TryNumber(token[..^2], out var vw)) { value = WindowWidth() * vw / 100; return true; }
            if (token.EndsWith('%') && TryNumber(token[..^1], out var percent)) { value = parentWidth * percent / 100; return true; }
            return false;
        }

        private static bool TryNumber(string text, out double value) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        private static IEnumerable<Microsoft.Maui.Controls.Label> DescendantLabels(VisualElement root)
        {
            View[] children = root switch
            {
                Layout layout => layout.Children.OfType<View>().ToArray(),
                Border { Content: View content } => [content],
                ContentView { Content: View content } => [content],
                ScrollView { Content: View content } => [content],
                _ => []
            };
            foreach (var child in children)
            {
                if (child is Microsoft.Maui.Controls.Label label)
                    yield return label;
                foreach (var nested in DescendantLabels(child))
                    yield return nested;
            }
        }
        private static bool HasTextAlignmentClass(Microsoft.Maui.Controls.Label label) =>
            GetClasses(label).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Any(token => token is "text-left" or "text-center" or "text-right");
        private static bool TryFraction(string token, out double value)
        {
            value = 0; var parts = token.Split('/');
            return parts.Length == 2 && TryNumber(parts[0], out var numerator) && TryNumber(parts[1], out var denominator) && denominator != 0 && (value = numerator / denominator) > 0;
        }
        private static bool TryAspectRatio(string token, out double ratio)
        {
            ratio = token switch
            {
                "aspect-square" => 1,
                "aspect-video" => 16d / 9,
                _ => 0
            };
            if (ratio > 0)
                return true;

            var value = token["aspect-".Length..];
            return value.StartsWith('[') && value.EndsWith(']')
                && TryFraction(value[1..^1], out ratio);
        }
        private static bool TryTextSize(string token, out double value)
        {
            var name = token switch { "xs" => "Xs", "sm" => "Sm", "base" => "Base", "lg" => "Lg", "xl" => "Xl", "2xl" => "2Xl", "3xl" => "3Xl", "4xl" => "4Xl", "5xl" => "5Xl", "6xl" => "6Xl", "7xl" => "7Xl", "8xl" => "8Xl", "9xl" => "9Xl", _ => "" };
            value = name.Length == 0 ? 0 : TailwindScale.ResourceNumber($"TWText{name}", 16);
            return name.Length > 0;
        }
        private static double WindowWidth() => GetViewportWidth(0);
        private static double WindowHeight()
        {
#if ANDROID
            return _androidViewportHeight > 0
                ? _androidViewportHeight
                : Application.Current?.Windows.FirstOrDefault()?.Height ?? 0;
#else
            return Application.Current?.Windows.FirstOrDefault()?.Height ?? 0;
#endif
        }
    }
}
