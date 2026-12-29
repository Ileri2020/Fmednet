using System.Collections;
using System.Collections.Specialized;
using System.Threading;
using EEE.Components.Utility;

namespace EEE.Components.UI;

/// <summary>A responsive horizontal rail with a single scrolling track.</summary>
public sealed class AutoPlayCarousel : ContentView
{
    private static readonly List<WeakReference<AutoPlayCarousel>> RegisteredCarousels = [];
    private static object? _activeGroup;
    private static int _electionQueued;

    private readonly ScrollView _scroll;
    private readonly HorizontalStackLayout _track;
    private IDispatcherTimer? _timer;
    private ScrollView? _ancestorScrollView;
    private INotifyCollectionChanged? _notifyingSource;
    private double _offset;
    private double _maxOffset;
    private DateTime _lastTick;
    private bool _isScrolling;
    private bool _trackRebuildQueued;
    private int _itemCount;

    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(nameof(ItemsSource), typeof(IEnumerable), typeof(AutoPlayCarousel), propertyChanged: OnItemsChanged);
    public static readonly BindableProperty ItemTemplateProperty = BindableProperty.Create(nameof(ItemTemplate), typeof(DataTemplate), typeof(AutoPlayCarousel), propertyChanged: OnTemplateChanged);
    public static readonly BindableProperty ItemsLayoutProperty = BindableProperty.Create(nameof(ItemsLayout), typeof(IItemsLayout), typeof(AutoPlayCarousel), propertyChanged: OnLayoutChanged);
    public static readonly BindableProperty HorizontalScrollBarVisibilityProperty = BindableProperty.Create(nameof(HorizontalScrollBarVisibility), typeof(ScrollBarVisibility), typeof(AutoPlayCarousel), ScrollBarVisibility.Never, propertyChanged: (b, o, n) => ((AutoPlayCarousel)b)._scroll.HorizontalScrollBarVisibility = (ScrollBarVisibility)n);
    public static readonly BindableProperty ResponsiveItemWidthProperty = BindableProperty.Create(nameof(ResponsiveItemWidth), typeof(double), typeof(AutoPlayCarousel), 0d);
    public static readonly BindableProperty DesktopItemScaleProperty = BindableProperty.Create(nameof(DesktopItemScale), typeof(double), typeof(AutoPlayCarousel), 1d, propertyChanged: OnColumnsChanged);
    public static readonly BindableProperty AutoPlayProperty = BindableProperty.Create(nameof(AutoPlay), typeof(bool), typeof(AutoPlayCarousel), true, propertyChanged: OnPlaybackChanged);
    public static readonly BindableProperty AutoPlayIntervalSecondsProperty = BindableProperty.Create(nameof(AutoPlayIntervalSeconds), typeof(double), typeof(AutoPlayCarousel), 3.5d, propertyChanged: OnPlaybackChanged);
    public static readonly BindableProperty AutoPlayReverseProperty = BindableProperty.Create(nameof(AutoPlayReverse), typeof(bool), typeof(AutoPlayCarousel), false, propertyChanged: OnPlaybackChanged);
    public static readonly BindableProperty SmallColumnsProperty = BindableProperty.Create(nameof(SmallColumns), typeof(int), typeof(AutoPlayCarousel), 2, propertyChanged: OnColumnsChanged);
    public static readonly BindableProperty MediumColumnsProperty = BindableProperty.Create(nameof(MediumColumns), typeof(int), typeof(AutoPlayCarousel), 3, propertyChanged: OnColumnsChanged);
    public static readonly BindableProperty LargeColumnsProperty = BindableProperty.Create(nameof(LargeColumns), typeof(int), typeof(AutoPlayCarousel), 5, propertyChanged: OnColumnsChanged);
    public static readonly BindableProperty ExtraLargeColumnsProperty = BindableProperty.Create(nameof(ExtraLargeColumns), typeof(int), typeof(AutoPlayCarousel), 5, propertyChanged: OnColumnsChanged);
    public static readonly BindableProperty TwoXlColumnsProperty = BindableProperty.Create(nameof(TwoXlColumns), typeof(int), typeof(AutoPlayCarousel), 5, propertyChanged: OnColumnsChanged);

    public AutoPlayCarousel()
    {
        _track = new HorizontalStackLayout();
        _scroll = new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Content = _track };
        Content = _scroll;
        HorizontalOptions = LayoutOptions.Fill;
        ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);
        _scroll.SizeChanged += (_, _) =>
        {
            UpdateResponsiveItemWidth();
            QueueActiveCarouselElection(this);
        };
        SizeChanged += (_, _) =>
        {
            UpdateResponsiveItemWidth();
            QueueActiveCarouselElection(this);
        };
        Loaded += OnCarouselLoaded;
        Unloaded += OnCarouselUnloaded;
    }

    public IEnumerable? ItemsSource { get => (IEnumerable?)GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public DataTemplate? ItemTemplate { get => (DataTemplate?)GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public IItemsLayout ItemsLayout { get => (IItemsLayout)GetValue(ItemsLayoutProperty); set => SetValue(ItemsLayoutProperty, value); }
    public ScrollBarVisibility HorizontalScrollBarVisibility { get => (ScrollBarVisibility)GetValue(HorizontalScrollBarVisibilityProperty); set => SetValue(HorizontalScrollBarVisibilityProperty, value); }
    public bool AutoPlay { get => (bool)GetValue(AutoPlayProperty); set => SetValue(AutoPlayProperty, value); }
    public double AutoPlayIntervalSeconds { get => (double)GetValue(AutoPlayIntervalSecondsProperty); set => SetValue(AutoPlayIntervalSecondsProperty, value); }
    public bool AutoPlayReverse { get => (bool)GetValue(AutoPlayReverseProperty); set => SetValue(AutoPlayReverseProperty, value); }
    public double DesktopItemScale { get => (double)GetValue(DesktopItemScaleProperty); set => SetValue(DesktopItemScaleProperty, value); }
    public int SmallColumns { get => (int)GetValue(SmallColumnsProperty); set => SetValue(SmallColumnsProperty, value); }
    public int MediumColumns { get => (int)GetValue(MediumColumnsProperty); set => SetValue(MediumColumnsProperty, value); }
    public int LargeColumns { get => (int)GetValue(LargeColumnsProperty); set => SetValue(LargeColumnsProperty, value); }
    public int ExtraLargeColumns { get => (int)GetValue(ExtraLargeColumnsProperty); set => SetValue(ExtraLargeColumnsProperty, value); }
    public int TwoXlColumns { get => (int)GetValue(TwoXlColumnsProperty); set => SetValue(TwoXlColumnsProperty, value); }
    public double ResponsiveItemWidth { get => (double)GetValue(ResponsiveItemWidthProperty); private set => SetValue(ResponsiveItemWidthProperty, value); }
    public int Position => _itemCount > 0 ? (int)(_offset / Math.Max(1, ResponsiveItemWidth)) % _itemCount : 0;

    private static void OnItemsChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var rail = (AutoPlayCarousel)bindable;
        if (rail._notifyingSource is not null) rail._notifyingSource.CollectionChanged -= rail.OnSourceChanged;
        rail._notifyingSource = newValue as INotifyCollectionChanged;
        if (rail._notifyingSource is not null) rail._notifyingSource.CollectionChanged += rail.OnSourceChanged;
        rail.RebuildTrack();
    }
    private static void OnTemplateChanged(BindableObject b, object o, object n) => ((AutoPlayCarousel)b).RebuildTrack();
    private static void OnLayoutChanged(BindableObject b, object o, object n)
    {
        var carousel = (AutoPlayCarousel)b;
        carousel.UpdateSpacing();
        carousel.UpdateResponsiveItemWidth();
        QueueActiveCarouselElection(carousel);
    }

    private static void OnColumnsChanged(BindableObject b, object o, object n)
    {
        var carousel = (AutoPlayCarousel)b;
        carousel.UpdateResponsiveItemWidth();
        QueueActiveCarouselElection(carousel);
    }
    private static void OnPlaybackChanged(BindableObject b, object o, object n) => QueueActiveCarouselElection((AutoPlayCarousel)b);
    private void OnSourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_trackRebuildQueued)
            return;
        _trackRebuildQueued = true;
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(50), () =>
        {
            _trackRebuildQueued = false;
            _itemCount = GetItemCount(ItemsSource);
            UpdateResponsiveItemWidth();
            QueueActiveCarouselElection(this);
        });
    }

    private void RebuildTrack()
    {
        BindableLayout.SetItemTemplate(_track, ItemTemplate);
        BindableLayout.SetItemsSource(_track, ItemsSource);
        _itemCount = GetItemCount(ItemsSource);
        _offset = Math.Clamp(_offset, 0, _maxOffset);
        UpdateSpacing();
        UpdateResponsiveItemWidth();
        QueueActiveCarouselElection(this);
    }

    private static int GetItemCount(IEnumerable? itemsSource) => itemsSource switch
    {
        ICollection collection => collection.Count,
        null => 0,
        _ => itemsSource.Cast<object?>().Count()
    };

    private void UpdateSpacing()
    {
        _track.Spacing = ItemsLayout is LinearItemsLayout linear ? linear.ItemSpacing : TailwindScale.Space(2.5);
    }

    private void UpdateResponsiveItemWidth()
    {
        var width = Width;
        if (width <= 0) return;
        var previousItemWidth = ResponsiveItemWidth;
        var previousOffset = _offset;
        var columns = width >= TailwindScale.Breakpoint2Xl ? TwoXlColumns : width >= TailwindScale.BreakpointXl ? ExtraLargeColumns : width >= TailwindScale.BreakpointLg ? LargeColumns : width >= TailwindScale.BreakpointMd ? MediumColumns : width >= TailwindScale.BreakpointSm ? SmallColumns : 2;
        columns = Math.Max(1, columns);
        var itemScale = width >= TailwindScale.BreakpointMd ? Math.Clamp(DesktopItemScale, 0.1, 1) : 1;
        var result = Math.Min(360, (width - _track.Spacing * (columns - 1)) / columns) * itemScale;
        if (result > 0 && Math.Abs(ResponsiveItemWidth - result) > 1) ResponsiveItemWidth = result;
        var contentWidth = _itemCount * ResponsiveItemWidth + Math.Max(0, _itemCount - 1) * _track.Spacing;
        _maxOffset = Math.Max(0, contentWidth - _scroll.Width);
        _offset = Math.Clamp(_offset, 0, _maxOffset);
        if (AutoPlayReverse && Math.Abs(_offset) < 0.1)
            _offset = _maxOffset;
        if (CanScroll && (Math.Abs(previousItemWidth - ResponsiveItemWidth) > 1
            || Math.Abs(previousOffset - _offset) > 0.5))
            _ = ScrollToOffsetAsync(_offset);
    }

    private void OnCarouselLoaded(object? sender, EventArgs args)
    {
        AttachToAncestorScrollView();
        RegisteredCarousels.RemoveAll(reference =>
            !reference.TryGetTarget(out var carousel) || ReferenceEquals(carousel, this));
        RegisteredCarousels.Add(new WeakReference<AutoPlayCarousel>(this));
        QueueActiveCarouselElection(this);
    }

    private void OnCarouselUnloaded(object? sender, EventArgs args)
    {
        DetachFromAncestorScrollView();
        StopAutoPlay();
        RegisteredCarousels.RemoveAll(reference =>
            !reference.TryGetTarget(out var carousel) || ReferenceEquals(carousel, this));
        ElectActiveCarousel();
    }

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(IsVisible))
            QueueActiveCarouselElection(this);
    }

    private void AttachToAncestorScrollView()
    {
        DetachFromAncestorScrollView();
        Element? current = Parent;
        while (current is not null && current is not ScrollView)
            current = current.Parent;

        _ancestorScrollView = current as ScrollView;
        if (_ancestorScrollView is not null)
        {
            _ancestorScrollView.Scrolled += OnAncestorScrolled;
            _ancestorScrollView.SizeChanged += OnAncestorSizeChanged;
        }
    }

    private void DetachFromAncestorScrollView()
    {
        if (_ancestorScrollView is null)
            return;
        _ancestorScrollView.Scrolled -= OnAncestorScrolled;
        _ancestorScrollView.SizeChanged -= OnAncestorSizeChanged;
        _ancestorScrollView = null;
    }

    private void OnAncestorScrolled(object? sender, ScrolledEventArgs args) => QueueActiveCarouselElection(this);
    private void OnAncestorSizeChanged(object? sender, EventArgs args) => QueueActiveCarouselElection(this);

    private static void QueueActiveCarouselElection(AutoPlayCarousel source)
    {
        if (!source.IsLoaded)
            return;

        if (Interlocked.Exchange(ref _electionQueued, 1) != 0)
            return;

        source.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(50), () =>
        {
            Interlocked.Exchange(ref _electionQueued, 0);
            ElectActiveCarousel();
        });
    }

    private static void ElectActiveCarousel()
    {
        object? closestGroup = null;
        var closestDistance = double.MaxValue;
        for (var index = RegisteredCarousels.Count - 1; index >= 0; index--)
        {
            if (!RegisteredCarousels[index].TryGetTarget(out var carousel))
            {
                RegisteredCarousels.RemoveAt(index);
                continue;
            }

            if (carousel.TryGetViewportDistance(out var distance) && distance < closestDistance)
            {
                closestGroup = GetAutoPlayGroup(carousel);
                closestDistance = distance;
            }
        }

        if (!ReferenceEquals(_activeGroup, closestGroup))
        {
            foreach (var reference in RegisteredCarousels)
            {
                if (reference.TryGetTarget(out var carousel))
                    carousel.StopAutoPlay();
            }
            _activeGroup = closestGroup;
        }

        foreach (var reference in RegisteredCarousels)
        {
            if (!reference.TryGetTarget(out var carousel))
                continue;
            if (closestGroup is not null
                && ReferenceEquals(GetAutoPlayGroup(carousel), closestGroup)
                && carousel.TryGetViewportDistance(out _))
                carousel.StartAutoPlay();
            else
                carousel.StopAutoPlay();
        }
    }

    private static object GetAutoPlayGroup(AutoPlayCarousel carousel)
    {
        Element? current = carousel.Parent;
        ContentView? fallback = null;
        while (current is not null)
        {
            if (current is DeferredContentView)
                return current;
            if (fallback is null && current is ContentView contentView)
                fallback = contentView;
            current = current.Parent;
        }
        return fallback ?? carousel;
    }

    private bool TryGetViewportDistance(out double distance)
    {
        distance = double.MaxValue;
        if (!IsLoaded || !_scroll.IsLoaded || _scroll.Width <= 0 || !IsVisible || !AutoPlay || _itemCount < 2 || _maxOffset <= 0 || Height <= 0)
            return false;

        Element? ancestor = this;
        while (ancestor is VisualElement ancestorVisual)
        {
            if (!ancestorVisual.IsVisible)
                return false;
            ancestor = ancestorVisual.Parent;
        }

        if (_ancestorScrollView is null)
        {
            distance = 0;
            return true;
        }

        var viewportHeight = _ancestorScrollView.Height;
        if (viewportHeight <= 0 || !_ancestorScrollView.IsVisible)
            return false;
        var top = 0d;
        Element? current = this;
        while (current is VisualElement parentVisual && !ReferenceEquals(current, _ancestorScrollView))
        {
            top += parentVisual.Bounds.Y;
            current = parentVisual.Parent;
        }
        if (!ReferenceEquals(current, _ancestorScrollView))
            return false;

        var visibleTop = top - _ancestorScrollView.ScrollY;
        var prefetchMargin = viewportHeight * 0.2;
        if (visibleTop >= viewportHeight + prefetchMargin
            || visibleTop + Height <= -prefetchMargin)
            return false;

        var centerDistance = Math.Abs(visibleTop + Height / 2 - viewportHeight / 2);
        var overlapsViewport = visibleTop < viewportHeight && visibleTop + Height > 0;
        distance = centerDistance - (overlapsViewport ? viewportHeight : 0);
        return true;
    }

    private bool CanScroll => IsLoaded && _scroll.IsLoaded && _scroll.Handler is not null;

    private async Task ScrollToOffsetAsync(double offset)
    {
        try
        {
            await _scroll.ScrollToAsync(offset, 0, false);
        }
        catch (InvalidOperationException)
        {
        }
        catch (TaskCanceledException)
        {
        }
#if WINDOWS
        catch (System.Runtime.InteropServices.COMException exception)
            when (exception.HResult == unchecked((int)0x80070490))
        {
            // WinUI can remove the native scroll element during a layout or route change.
        }
#endif
    }

    private void StartAutoPlay()
    {
        if (_timer is not null || !TryGetViewportDistance(out _)) return;
        if (AutoPlayReverse && _offset == 0) _offset = _maxOffset;
        _lastTick = DateTime.UtcNow;
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(250);
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private async void OnTick(object? sender, EventArgs args)
    {
        if (_maxOffset <= 0 || !IsLoaded || !AutoPlay || _isScrolling) return;
        var now = DateTime.UtcNow;
        var elapsed = Math.Min((now - _lastTick).TotalSeconds, 0.25);
        _lastTick = now;
        var speed = Math.Max(12, ResponsiveItemWidth / Math.Max(1, AutoPlayIntervalSeconds));
        _offset += (AutoPlayReverse ? -1 : 1) * speed * elapsed;
        if (!AutoPlayReverse && _offset >= _maxOffset) _offset = 0;
        if (AutoPlayReverse && _offset <= 0) _offset = _maxOffset;
        _isScrolling = true;
        try { await ScrollToOffsetAsync(_offset); }
        finally { _isScrolling = false; }
    }

    private void StopAutoPlay() { _timer?.Stop(); _timer = null; }
}
