using System.Runtime.CompilerServices;

namespace EEE.Components.UI;

public class CachedImage : Image
{
    public static readonly TimeSpan RemoteCacheValidity = TimeSpan.FromDays(36500);
    private static readonly ConditionalWeakTable<ScrollView, ScrollViewportTracker> ViewportTrackers = new();

    public new static readonly BindableProperty SourceProperty = BindableProperty.Create(
        nameof(Source),
        typeof(ImageSource),
        typeof(CachedImage),
        default(ImageSource),
        propertyChanged: OnSourceChanged);

    private readonly List<ScrollViewportTracker> _viewportTrackers = [];
    private readonly HashSet<VisualElement> _visibilityAncestors = [];
    private ImageSource? _requestedSource;
    private bool _sourceLoaded;

    public CachedImage()
    {
        Loaded += OnImageLoaded;
        Unloaded += OnImageUnloaded;
        SizeChanged += OnImageSizeChanged;
    }

    public new ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public static UriImageSource CreateUriSource(Uri uri)
    {
        var source = new UriImageSource { Uri = uri };
        EnableCache(source);
        return source;
    }

    private static void OnSourceChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var image = (CachedImage)bindable;
        image._requestedSource = newValue as ImageSource;
        image._sourceLoaded = false;
        image.UnregisterFromViewports();

        if (image._requestedSource is UriImageSource uriSource)
        {
            EnableCache(uriSource);
            image.baseSetSource(null);
            if (image.IsLoaded)
                image.RegisterForViewports();
            return;
        }

        image.baseSetSource(image._requestedSource);
    }

    private void OnImageLoaded(object? sender, EventArgs args) =>
        RegisterForViewports();

    private void OnImageUnloaded(object? sender, EventArgs args) =>
        UnregisterFromViewports();

    private void OnImageSizeChanged(object? sender, EventArgs args)
    {
        foreach (var tracker in _viewportTrackers.ToArray())
            tracker.Refresh();
    }

    private void RegisterForViewports()
    {
        if (_requestedSource is not UriImageSource || _sourceLoaded || !IsLoaded)
            return;

        UnregisterFromViewports();
        WatchAncestorVisibility();
        if (!IsVisibleInTree())
            return;

        var hasScrollViewport = false;
        Element? ancestor = Parent;
        while (ancestor is not null)
        {
            if (ancestor is ScrollView scrollView)
            {
                hasScrollViewport = true;
                var tracker = ViewportTrackers.GetValue(scrollView, view => new ScrollViewportTracker(view));
                _viewportTrackers.Add(tracker);
                tracker.Register(this);
            }
            ancestor = ancestor.Parent;
        }

        if (!hasScrollViewport)
            LoadRequestedSource();
        else
            _viewportTrackers[0].Refresh();
    }

    private void UnregisterFromViewports()
    {
        foreach (var tracker in _viewportTrackers.ToArray())
            tracker.Unregister(this);
        _viewportTrackers.Clear();
        foreach (var ancestor in _visibilityAncestors)
            ancestor.PropertyChanged -= OnAncestorPropertyChanged;
        _visibilityAncestors.Clear();
    }

    private void WatchAncestorVisibility()
    {
        if (_visibilityAncestors.Add(this))
            PropertyChanged += OnAncestorPropertyChanged;

        Element? ancestor = Parent;
        while (ancestor is not null)
        {
            if (ancestor is VisualElement visual && _visibilityAncestors.Add(visual))
                visual.PropertyChanged += OnAncestorPropertyChanged;
            ancestor = ancestor.Parent;
        }
    }

    private bool IsVisibleInTree()
    {
        Element? ancestor = this;
        while (ancestor is VisualElement visual)
        {
            if (!visual.IsVisible)
                return false;
            ancestor = ancestor.Parent;
        }
        return true;
    }

    private void OnAncestorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(IsVisible) && sender is VisualElement { IsVisible: true } && IsLoaded)
            RegisterForViewports();
    }

    private bool IsNearEveryViewport()
    {
        foreach (var tracker in _viewportTrackers)
        {
            var scrollView = tracker.Viewport;
            if (scrollView.Width <= 0 || scrollView.Height <= 0)
                return false;

            var offset = GetOffsetFromContent(scrollView.Content);
            if (offset is null)
                return true;

            var width = Width > 0 ? Width : Math.Max(0, WidthRequest);
            var height = Height > 0 ? Height : Math.Max(0, HeightRequest);
            if (scrollView.Orientation == ScrollOrientation.Vertical)
            {
                var top = offset.Value.Y - scrollView.ScrollY;
                var margin = scrollView.Height * 0.3;
                if (top + height < -margin || top > scrollView.Height + margin)
                    return false;
            }
            else
            {
                var left = offset.Value.X - scrollView.ScrollX;
                var margin = scrollView.Width * 0.3;
                if (left + width < -margin || left > scrollView.Width + margin)
                    return false;
            }
        }

        return true;
    }

    private (double X, double Y)? GetOffsetFromContent(View? content)
    {
        if (content is null)
            return null;

        var x = 0d;
        var y = 0d;
        Element? current = this;
        while (current is not null && !ReferenceEquals(current, content))
        {
            if (current is VisualElement visual)
            {
                x += visual.Bounds.X;
                y += visual.Bounds.Y;
            }
            current = current.Parent;
        }

        return ReferenceEquals(current, content) ? (x, y) : null;
    }

    private void LoadRequestedSource()
    {
        if (_sourceLoaded || _requestedSource is null)
            return;

        _sourceLoaded = true;
        baseSetSource(_requestedSource);
        UnregisterFromViewports();
    }

    private void baseSetSource(ImageSource? source) =>
        base.Source = source;

    private static void EnableCache(UriImageSource source)
    {
        source.CachingEnabled = true;
        source.CacheValidity = RemoteCacheValidity;
    }

    private sealed class ScrollViewportTracker(ScrollView viewport)
    {
        private readonly HashSet<CachedImage> _images = [];

        public ScrollView Viewport { get; } = viewport;

        public void Register(CachedImage image)
        {
            if (_images.Add(image) && _images.Count == 1)
            {
                Viewport.Scrolled += OnViewportChanged;
                Viewport.SizeChanged += OnViewportSizeChanged;
            }
        }

        public void Unregister(CachedImage image)
        {
            _images.Remove(image);
            if (_images.Count == 0)
            {
                Viewport.Scrolled -= OnViewportChanged;
                Viewport.SizeChanged -= OnViewportSizeChanged;
            }
        }

        public void Refresh()
        {
            foreach (var image in _images.ToArray())
            {
                if (!image.IsLoaded)
                    Unregister(image);
                else if (image.IsNearEveryViewport())
                    image.LoadRequestedSource();
            }
        }

        private void OnViewportChanged(object? sender, ScrolledEventArgs args) =>
            Refresh();

        private void OnViewportSizeChanged(object? sender, EventArgs args) =>
            Refresh();
    }
}
