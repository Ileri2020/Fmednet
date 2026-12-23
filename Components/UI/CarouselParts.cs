namespace EEE.Components.UI;

public sealed class CarouselApi
{
    private int _position;
    private int _itemCount;
    private bool _loop;

    public int Position
    {
        get => _position;
        set => SetPosition(value);
    }

    public int ItemCount
    {
        get => _itemCount;
        set
        {
            _itemCount = Math.Max(0, value);
            SetPosition(_position);
        }
    }
    public bool Loop
    {
        get => _loop;
        set { _loop = value; SetPosition(_position); }
    }

    public event Action<object?, int>? PositionChanged;
    public void ScrollPrevious() => Position = Position - 1;
    public void ScrollNext() => Position = Position + 1;
    public void ScrollTo(int position) => Position = position;

    private void SetPosition(int position)
    {
        var newPosition = ItemCount <= 0 ? 0 : Loop
            ? ((position % ItemCount) + ItemCount) % ItemCount
            : Math.Clamp(position, 0, ItemCount - 1);
        if (_position == newPosition)
            return;

        _position = newPosition;
        PositionChanged?.Invoke(this, newPosition);
    }
}

public class CarouselContent : ContentView { }

public class CarouselItem : ContentView { }

public abstract class CarouselNavigationButton : ContentView
{
    public static readonly BindableProperty PositionProperty =
        BindableProperty.Create(nameof(Position), typeof(int), typeof(CarouselNavigationButton), 0, BindingMode.TwoWay);
    public static readonly BindableProperty ItemCountProperty =
        BindableProperty.Create(nameof(ItemCount), typeof(int), typeof(CarouselNavigationButton), 0);
    public static readonly BindableProperty LoopProperty =
        BindableProperty.Create(nameof(Loop), typeof(bool), typeof(CarouselNavigationButton), false);

    protected CarouselNavigationButton()
    {
        var button = new Button();
        button.Text = Label;
        button.Command = new Command(Move);
        Content = button;
    }

    public int Position { get => (int)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    public int ItemCount { get => (int)GetValue(ItemCountProperty); set => SetValue(ItemCountProperty, value); }
    public bool Loop { get => (bool)GetValue(LoopProperty); set => SetValue(LoopProperty, value); }
    protected abstract string Label { get; }
    protected abstract int Direction { get; }

    private void Move()
    {
        var lastPosition = Math.Max(0, ItemCount - 1);
        Position = Loop && ItemCount > 0
            ? ((Position + Direction) % ItemCount + ItemCount) % ItemCount
            : Math.Clamp(Position + Direction, 0, lastPosition);
    }
}

public class CarouselPrevious : CarouselNavigationButton
{
    protected override string Label => "Previous";
    protected override int Direction => -1;
}

public class CarouselNext : CarouselNavigationButton
{
    protected override string Label => "Next";
    protected override int Direction => 1;
}
