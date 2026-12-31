using System.Runtime.CompilerServices;
using System.Threading;
using EEE.Components.Utility;

namespace EEE.Components.UI;

public class CachedImage : ContentView
{
    public static readonly TimeSpan RemoteCacheValidity = TimeSpan.FromDays(36500);
    private static readonly ConditionalWeakTable<ScrollView, ScrollViewportTracker> ViewportTrackers = new();

    public static readonly BindableProperty SourceProperty = BindableProperty.Create(
        nameof(Source),
        typeof(ImageSource),
        typeof(CachedImage),
        default(ImageSource),
        propertyChanged: OnSourceChanged);
    public static readonly BindableProperty AspectProperty = BindableProperty.Create(
        nameof(Aspect),
        typeof(Aspect),
        typeof(CachedImage),
        Microsoft.Maui.Aspect.AspectFit,
        propertyChanged: OnAspectChanged);
    private static readonly BindablePropertyKey IsLoadingPropertyKey = BindableProperty.CreateReadOnly(
        nameof(IsLoading), typeof(bool), typeof(CachedImage), false);
    public static readonly BindableProperty IsLoadingProperty = IsLoadingPropertyKey.BindableProperty;

    private readonly Image _image;
    private readonly Image _placeholder;
    private readonly List<ScrollViewportTracker> _viewportTrackers = [];
    private readonly HashSet<VisualElement> _visibilityAncestors = [];
    private ImageSource? _requestedSource;
    private bool _sourceLoaded;
    private bool _remoteLoadStarted;
    private bool _remoteLoadCompleted;

    public CachedImage()
    {
        _placeholder = new Image
        {
            Source = ImageSource.FromFile(AppEnvironment.LogoAsset),
            Aspect = Microsoft.Maui.Aspect.AspectFit,
            IsVisible = false,
            InputTransparent = true
        };
        _image = new Image
        {
            Aspect = Aspect,
            InputTransparent = true
        };
        _image.PropertyChanged += OnImagePropertyChanged;
        Content = new Grid
        {
            Children = { _placeholder, _image }
        };
        Loaded += OnImageLoaded;
        Unloaded += OnImageUnloaded;
        SizeChanged += OnImageSizeChanged;
    }

    public ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public Aspect Aspect
    {
        get => (Aspect)GetValue(AspectProperty);
        set => SetValue(AspectProperty, value);
    }

    public bool IsLoading => (bool)GetValue(IsLoadingProperty);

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
        image._remoteLoadStarted = false;
        image._remoteLoadCompleted = false;
        image.UnregisterFromViewports();

        if (image._requestedSource is UriImageSource uriSource)
        {
            EnableCache(uriSource);
            image._image.Source = null;
            image.UpdatePlaceholderVisibility();
            if (image.IsLoaded)
                image.RegisterForViewports();
            return;
        }

        image._image.Source = image._requestedSource;
        image.UpdatePlaceholderVisibility();
    }

    private static void OnAspectChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (newValue is Aspect aspect)
            ((CachedImage)bindable)._image.Aspect = aspect;
    }

    private void OnImagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(Image.IsLoading))
            return;

        var isLoading = _image.IsLoading;
        SetValue(IsLoadingPropertyKey, isLoading);
        if (isLoading)
            _remoteLoadStarted = true;
        else if (_remoteLoadStarted)
            _remoteLoadCompleted = true;
        UpdatePlaceholderVisibility();
    }

    private void UpdatePlaceholderVisibility() =>
        _placeholder.IsVisible = _requestedSource is UriImageSource && !_remoteLoadCompleted;

    private void OnImageLoaded(object? sender, EventArgs args) =>
        RegisterForViewports();

    private void OnImageUnloaded(object? sender, EventArgs args) =>
        UnregisterFromViewports();

    private void OnImageSizeChanged(object? sender, EventArgs args)
    {
        foreach (var tracker in _viewportTrackers.ToArray())
            tracker.RequestRefresh();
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
    }

    private void UnregisterFromViewports(bool keepVisibilityWatchers = false)
    {
        foreach (var tracker in _viewportTrackers.ToArray())
            tracker.Unregister(this);
        _viewportTrackers.Clear();
        if (keepVisibilityWatchers)
            return;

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
            if (!visual.IsVisible || visual.Opacity <= 0)
                return false;
            ancestor = visual.Parent;
        }
        return true;
    }

    private void OnAncestorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is not (nameof(IsVisible) or nameof(Opacity)) || !IsLoaded)
            return;

        if (IsVisibleInTree())
            RegisterForViewports();
        else
            UnregisterFromViewports(keepVisibilityWatchers: true);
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
        _image.Source = _requestedSource;
        UpdatePlaceholderVisibility();
        UnregisterFromViewports();
    }

    private static void EnableCache(UriImageSource source)
    {
        source.CachingEnabled = true;
        source.CacheValidity = RemoteCacheValidity;
    }

    private sealed class ScrollViewportTracker(ScrollView viewport)
    {
        private readonly HashSet<CachedImage> _images = [];
        private int _refreshQueued;

        public ScrollView Viewport { get; } = viewport;

        public void Register(CachedImage image)
        {
            if (_images.Add(image) && _images.Count == 1)
            {
                Viewport.Scrolled += OnViewportChanged;
                Viewport.SizeChanged += OnViewportSizeChanged;
            }
            RequestRefresh();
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

        public void RequestRefresh()
        {
            if (Interlocked.Exchange(ref _refreshQueued, 1) != 0)
                return;

            Viewport.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () =>
            {
                Interlocked.Exchange(ref _refreshQueued, 0);
                if (Viewport.IsLoaded)
                    Refresh();
            });
        }

        private void OnViewportChanged(object? sender, ScrolledEventArgs args) =>
            RequestRefresh();

        private void OnViewportSizeChanged(object? sender, EventArgs args) =>
            RequestRefresh();
    }
}
