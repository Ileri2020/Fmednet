using EEE.Components.Utility;

namespace EEE.ClientApp;

// The route owns its scroll tree for its entire lifetime. The footer is created
// alongside the body and never moved between native scroll elements.
[ContentProperty(nameof(Body))]
public sealed class RouteScrollView : ScrollView
{
    private readonly ContentView _bodyHost;
    private readonly Grid _stack;
    private readonly RouteFooter _footer;
    private RouteLayout? _route;

    public RouteScrollView()
    {
        _bodyHost = new ContentView { HorizontalOptions = LayoutOptions.Fill };
        _footer = new RouteFooter { HorizontalOptions = LayoutOptions.Fill };
        _stack = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
            Children = { _bodyHost, _footer }
        };
        Grid.SetRow(_footer, 1);
        base.Content = _stack;
        SizeChanged += (_, _) => UpdateSize();
    }

    public static readonly BindableProperty BodyProperty = BindableProperty.Create(
        nameof(Body), typeof(View), typeof(RouteScrollView),
        propertyChanged: (owner, _, value) => ((RouteScrollView)owner)._bodyHost.Content = (View?)value);

    public View? Body { get => (View?)GetValue(BodyProperty); set => SetValue(BodyProperty, value); }

    internal void Configure(RouteLayout route)
    {
        if (ReferenceEquals(_route, route)) return;
        if (_route is not null) _route.PropertyChanged -= OnRouteChanged;
        _route = route;
        BackgroundColor = Colors.Transparent;
        route.PropertyChanged += OnRouteChanged;
        UpdateSize();
    }

    private void OnRouteChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(RouteLayout.IsFullBleedContent)) UpdateSize();
    }

    private void UpdateSize()
    {
        if (Height > 0 && _stack.MinimumHeightRequest != Height) _stack.MinimumHeightRequest = Height;
        var fullBleed = _route?.IsFullBleedContent ?? false;
        var width = fullBleed || Width <= 0 ? -1 : Math.Min(Width, 1440);
        var alignment = fullBleed ? LayoutOptions.Fill : LayoutOptions.Center;
        if (_bodyHost.WidthRequest != width) _bodyHost.WidthRequest = width;
        if (_bodyHost.HorizontalOptions != alignment) _bodyHost.HorizontalOptions = alignment;
    }
}
