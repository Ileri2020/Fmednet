namespace EEE.Components.UI;

/// <summary>Auto-flowing native grid with Tailwind-like responsive column counts and gaps.</summary>
public sealed class TailwindGrid : Grid
{
    public static readonly BindableProperty ColumnsProperty = BindableProperty.Create(nameof(Columns), typeof(int), typeof(TailwindGrid), 1, propertyChanged: OnConfigurationChanged);
    public static readonly BindableProperty SmallColumnsProperty = BindableProperty.Create(nameof(SmallColumns), typeof(int), typeof(TailwindGrid), 0, propertyChanged: OnConfigurationChanged);
    public static readonly BindableProperty MediumColumnsProperty = BindableProperty.Create(nameof(MediumColumns), typeof(int), typeof(TailwindGrid), 0, propertyChanged: OnConfigurationChanged);
    public static readonly BindableProperty LargeColumnsProperty = BindableProperty.Create(nameof(LargeColumns), typeof(int), typeof(TailwindGrid), 0, propertyChanged: OnConfigurationChanged);
    public static readonly BindableProperty ExtraLargeColumnsProperty = BindableProperty.Create(nameof(ExtraLargeColumns), typeof(int), typeof(TailwindGrid), 0, propertyChanged: OnConfigurationChanged);
    public static readonly BindableProperty TwoXlColumnsProperty = BindableProperty.Create(nameof(TwoXlColumns), typeof(int), typeof(TailwindGrid), 0, propertyChanged: OnConfigurationChanged);
    public static readonly BindableProperty GapProperty = BindableProperty.Create(nameof(Gap), typeof(double), typeof(TailwindGrid), -1d, propertyChanged: OnConfigurationChanged);
    public static readonly BindableProperty RowGapProperty = BindableProperty.Create(nameof(RowGap), typeof(double), typeof(TailwindGrid), -1d, propertyChanged: OnConfigurationChanged);

    private int _activeColumns;
    private bool _layoutReady;
    private bool _reflowQueued;
    private int _pendingColumns;

    public TailwindGrid() => Loaded += (_, _) => QueueReflow();

    public int Columns { get => (int)GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public int SmallColumns { get => (int)GetValue(SmallColumnsProperty); set => SetValue(SmallColumnsProperty, value); }
    public int MediumColumns { get => (int)GetValue(MediumColumnsProperty); set => SetValue(MediumColumnsProperty, value); }
    public int LargeColumns { get => (int)GetValue(LargeColumnsProperty); set => SetValue(LargeColumnsProperty, value); }
    public int ExtraLargeColumns { get => (int)GetValue(ExtraLargeColumnsProperty); set => SetValue(ExtraLargeColumnsProperty, value); }
    public int TwoXlColumns { get => (int)GetValue(TwoXlColumnsProperty); set => SetValue(TwoXlColumnsProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public double RowGap { get => (double)GetValue(RowGapProperty); set => SetValue(RowGapProperty, value); }

    public void RefreshLayout()
    {
        _layoutReady = false;
        QueueReflow();
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0) return;
        var windowWidth = Application.Current?.Windows.FirstOrDefault()?.Width ?? 0;
        var columns = ColumnsForWidth(windowWidth > 0 ? windowWidth : width);
        if (!_layoutReady || columns != _activeColumns)
            QueueReflow(width);
    }

    protected override void OnChildAdded(Element child)
    {
        base.OnChildAdded(child);
        _layoutReady = false;
        QueueReflow();
    }

    protected override void OnChildRemoved(Element child, int oldLogicalIndex)
    {
        base.OnChildRemoved(child, oldLogicalIndex);
        _layoutReady = false;
        QueueReflow();
    }

    private static void OnConfigurationChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is TailwindGrid grid)
        {
            grid._layoutReady = false;
            grid.QueueReflow();
        }
    }

    private void QueueReflow(double allocatedWidth = 0)
    {
        var windowWidth = Application.Current?.Windows.FirstOrDefault()?.Width ?? 0;
        var width = windowWidth > 0 ? windowWidth : allocatedWidth > 0 ? allocatedWidth : Width;
        if (width > 0) _pendingColumns = ColumnsForWidth(width);
        if (_reflowQueued || !IsLoaded) return;
        _reflowQueued = true;
        Dispatcher.Dispatch(() =>
        {
            _reflowQueued = false;
            if (IsLoaded && _pendingColumns > 0)
            {
                Reflow(_pendingColumns);
            }
        });
    }

    private int ColumnsForWidth(double width) => width >= TailwindScale.Breakpoint2Xl
        ? Fallback(TwoXlColumns, ExtraLargeColumns, LargeColumns, MediumColumns, SmallColumns, Columns)
        : width >= TailwindScale.BreakpointXl
        ? Fallback(ExtraLargeColumns, LargeColumns, MediumColumns, SmallColumns, Columns)
        : width >= TailwindScale.BreakpointLg ? Fallback(LargeColumns, MediumColumns, SmallColumns, Columns)
        : width >= TailwindScale.BreakpointMd ? Fallback(MediumColumns, SmallColumns, Columns)
        : width >= TailwindScale.BreakpointSm ? Fallback(SmallColumns, Columns)
        : Math.Max(1, Columns);

    private static int Fallback(params int[] options) => options.FirstOrDefault(value => value > 0, 1);

    private void Reflow(int columns)
    {
        if (_layoutReady && columns == _activeColumns) return;
        EEE.ClientApp.UiPerformance.Grid();
        _layoutReady = true;
        _activeColumns = columns;
        var items = Children.OfType<View>().ToArray();
        if (ColumnDefinitions.Count != columns)
        {
            ColumnDefinitions.Clear();
            for (var index = 0; index < columns; index++)
                ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        var placements = new List<(View View, int Row, int Column, int ColumnSpan, int RowSpan)>();
        var occupied = new HashSet<(int Row, int Column)>();
        foreach (var item in items)
        {
            var columnSpan = Math.Clamp(GetColumnSpan((Microsoft.Maui.IView)item), 1, columns);
            var rowSpan = Math.Max(1, GetRowSpan((Microsoft.Maui.IView)item));
            var row = 0;
            var column = 0;
            while (true)
            {
                if (column + columnSpan > columns)
                {
                    row++;
                    column = 0;
                    continue;
                }

                var fits = true;
                for (var spanRow = row; spanRow < row + rowSpan && fits; spanRow++)
                    for (var spanColumn = column; spanColumn < column + columnSpan; spanColumn++)
                        if (occupied.Contains((spanRow, spanColumn)))
                        {
                            fits = false;
                            break;
                        }

                if (fits)
                    break;
                column++;
            }

            placements.Add((item, row, column, columnSpan, rowSpan));
            for (var spanRow = row; spanRow < row + rowSpan; spanRow++)
                for (var spanColumn = column; spanColumn < column + columnSpan; spanColumn++)
                    occupied.Add((spanRow, spanColumn));
        }

        var rowCount = placements.Count == 0 ? 0 : placements.Max(item => item.Row + item.RowSpan);
        if (RowDefinitions.Count != rowCount)
        {
            RowDefinitions.Clear();
            for (var row = 0; row < rowCount; row++)
                RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }
        foreach (var placement in placements)
        {
            SetRow((Microsoft.Maui.IView)placement.View, placement.Row);
            SetColumn((Microsoft.Maui.IView)placement.View, placement.Column);
            SetColumnSpan((Microsoft.Maui.IView)placement.View, placement.ColumnSpan);
            SetRowSpan((Microsoft.Maui.IView)placement.View, placement.RowSpan);
        }
        if (Gap >= 0) ColumnSpacing = Gap;
        if (RowGap >= 0) RowSpacing = RowGap;
        else if (Gap >= 0) RowSpacing = Gap;
    }
}
