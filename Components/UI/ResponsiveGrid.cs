namespace EEE.Components.UI;

public sealed class ResponsiveGrid : Grid
{
    private readonly List<GridLength> _columnWidths = [];
    private readonly List<GridLength> _rowHeights = [];
    private readonly List<ChildPlacement> _childPlacements = [];
    private bool _capturedLayout;
    private bool? _isCompact;
    private bool _layoutUpdateQueued;
    private double _pendingWidth;
    private (int Breakpoint, int Compact, int Small, int Medium, int Large, int Extra)? _lastAppliedLayout;

    public double CompactBreakpoint { get; set; } = TailwindScale.BreakpointSm;
    public double SmallBreakpoint { get; set; } = TailwindScale.BreakpointMd;
    public double LargeBreakpoint { get; set; } = TailwindScale.BreakpointLg;
    public double ExtraLargeBreakpoint { get; set; } = TailwindScale.BreakpointXl;
    public int CompactColumns { get; set; } = 1;
    public int SmallColumns { get; set; }
    public int MediumColumns { get; set; }
    public int LargeColumns { get; set; }
    public int ExtraLargeColumns { get; set; }
    public bool UseWindowWidthForBreakpoints { get; set; }

    public ResponsiveGrid() => Loaded += OnLoaded;

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0)
            return;

        QueueResponsiveUpdate(width);
    }

    private void OnLoaded(object? sender, EventArgs args) =>
        QueueResponsiveUpdate(Width);

    private void QueueResponsiveUpdate(double width)
    {
        _pendingWidth = width;
        if (width <= 0 || !IsLoaded || _layoutUpdateQueued)
            return;
        if (LayoutKey(GetBreakpointWidth(width)) == _lastAppliedLayout)
            return;

        _layoutUpdateQueued = true;
        Dispatcher.Dispatch(() =>
        {
            _layoutUpdateQueued = false;
            if (IsLoaded)
                ApplyResponsiveWidth(GetBreakpointWidth(_pendingWidth));
        });
    }

    private int BreakpointFor(double width) => width < CompactBreakpoint ? 0
        : width < SmallBreakpoint ? 1
        : width < LargeBreakpoint ? 2
        : width < ExtraLargeBreakpoint ? 3 : 4;

    private (int, int, int, int, int, int) LayoutKey(double width) =>
        (BreakpointFor(width), CompactColumns, SmallColumns, MediumColumns, LargeColumns, ExtraLargeColumns);

    private double GetBreakpointWidth(double width)
    {
        if (!UseWindowWidthForBreakpoints)
            return width;
        var windowWidth = Application.Current?.Windows.FirstOrDefault()?.Width ?? 0;
        return windowWidth > 0 ? windowWidth : width;
    }

    private void ApplyResponsiveWidth(double width)
    {
        if (width <= 0 || !IsLoaded)
            return;

        _lastAppliedLayout = LayoutKey(width);
        CaptureLayout();
        var isCompact = width < CompactBreakpoint;
        var targetColumns = width < CompactBreakpoint ? CompactColumns
            : width < SmallBreakpoint ? SmallColumns
            : width < LargeBreakpoint ? MediumColumns
            : width < ExtraLargeBreakpoint ? LargeColumns
            : ExtraLargeColumns;
        if (targetColumns <= 0)
            targetColumns = isCompact ? CompactColumns : _columnWidths.Count;
        if (_isCompact == isCompact && _lastColumns == targetColumns)
            return;
        EEE.ClientApp.UiPerformance.Grid();

        _isCompact = isCompact;
        _lastColumns = targetColumns;
        if (isCompact || targetColumns != _columnWidths.Count)
            ApplyColumns(targetColumns);
        else
            RestoreLayout();
    }

    private int _lastColumns = -1;

    private void CaptureLayout()
    {
        if (_capturedLayout)
            return;

        _columnWidths.AddRange(ColumnDefinitions.Select(column => column.Width));
        _rowHeights.AddRange(RowDefinitions.Select(row => row.Height));
        var children = Children.OfType<View>().ToArray();
        var usesImplicitSingleColumnFlow = _columnWidths.Count == 1
            && children.Length > 1
            && children.All(view =>
                GetRow((Microsoft.Maui.IView)view) == 0
                && GetColumn((Microsoft.Maui.IView)view) == 0);
        _childPlacements.AddRange(children.Select((view, index) =>
            new ChildPlacement(view,
                usesImplicitSingleColumnFlow ? index : GetRow((Microsoft.Maui.IView)view),
                GetColumn((Microsoft.Maui.IView)view),
                GetRowSpan((Microsoft.Maui.IView)view),
                GetColumnSpan((Microsoft.Maui.IView)view))));
        _capturedLayout = true;
    }

    private void ApplyColumns(int count)
    {
        ColumnDefinitions.Clear();
        for (var column = 0; column < Math.Max(1, count); column++)
            ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        RowDefinitions.Clear();
        var children = _childPlacements.OrderBy(item => item.Row).ThenBy(item => item.Column).ToArray();
        for (var row = 0; row < (int)Math.Ceiling(children.Length / (double)Math.Max(1, count)); row++)
            RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (var index = 0; index < children.Length; index++)
        {
            var placement = children[index];
            SetRow((Microsoft.Maui.IView)placement.View, index / count);
            SetColumn((Microsoft.Maui.IView)placement.View, index % count);
            SetRowSpan((Microsoft.Maui.IView)placement.View, 1);
            SetColumnSpan((Microsoft.Maui.IView)placement.View, 1);
        }
    }

    private void RestoreLayout()
    {
        ColumnDefinitions.Clear();
        foreach (var width in _columnWidths)
            ColumnDefinitions.Add(new ColumnDefinition(width));

        RowDefinitions.Clear();
        foreach (var height in _rowHeights)
            RowDefinitions.Add(new RowDefinition(height));

        foreach (var placement in _childPlacements)
        {
            SetRow((Microsoft.Maui.IView)placement.View, placement.Row);
            SetColumn((Microsoft.Maui.IView)placement.View, placement.Column);
            SetRowSpan((Microsoft.Maui.IView)placement.View, placement.RowSpan);
            SetColumnSpan((Microsoft.Maui.IView)placement.View, placement.ColumnSpan);
        }
    }

    private sealed record ChildPlacement(View View, int Row, int Column, int RowSpan, int ColumnSpan);
}
