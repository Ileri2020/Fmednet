using Microsoft.Maui.Controls.Shapes;

namespace EEE.Components.UI;

public enum DrawerPosition
{
    Left,
    Right,
    Bottom
}

public partial class Drawer : ContentView
{
    private int _animationVersion;
    private bool _isOpeningAnimation;

    public static readonly BindableProperty IsOpenProperty =
        BindableProperty.Create(
            nameof(IsOpen),
            typeof(bool),
            typeof(Drawer),
            false,
            BindingMode.TwoWay,
            propertyChanged: OnIsOpenChanged);

    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(Drawer), string.Empty);
    public static readonly BindableProperty BodyContentProperty = BindableProperty.Create(nameof(BodyContent), typeof(View), typeof(Drawer));
    public static readonly BindableProperty DrawerWidthProperty = BindableProperty.Create(nameof(DrawerWidth), typeof(double), typeof(Drawer), 320d, propertyChanged: OnPositionChanged);
    public static readonly BindableProperty DrawerHeightProperty = BindableProperty.Create(nameof(DrawerHeight), typeof(double), typeof(Drawer), 720d, propertyChanged: OnPositionChanged);
    public static readonly BindableProperty PositionProperty = BindableProperty.Create(nameof(Position), typeof(DrawerPosition), typeof(Drawer), DrawerPosition.Left, propertyChanged: OnPositionChanged);

    public Drawer()
    {
        InitializeComponent();
        UpdatePosition();
        UpdateVisibility(false);
    }

    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public View? BodyContent { get => (View?)GetValue(BodyContentProperty); set => SetValue(BodyContentProperty, value); }
    public double DrawerWidth { get => (double)GetValue(DrawerWidthProperty); set => SetValue(DrawerWidthProperty, value); }
    public double DrawerHeight { get => (double)GetValue(DrawerHeightProperty); set => SetValue(DrawerHeightProperty, value); }
    public DrawerPosition Position { get => (DrawerPosition)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

    public event EventHandler? Dismissed;

    private static void OnIsOpenChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is Drawer drawer && newValue is bool isOpen)
        {
            drawer.UpdateVisibility(isOpen);
        }
    }

    private void UpdateVisibility(bool isOpen)
    {
        var animationVersion = Interlocked.Increment(ref _animationVersion);
        if (isOpen)
        {
            _isOpeningAnimation = true;
            IsVisible = true;
            InputTransparent = false;
            UpdatePosition(prepareForOpening: true);
        }
        else
        {
            _isOpeningAnimation = false;
            InputTransparent = true;
        }
        _ = AnimateVisibilityAsync(isOpen, animationVersion);
    }

    private static void OnPositionChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((Drawer)bindable).UpdatePosition();

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        UpdatePosition();
    }

    private void UpdatePosition(bool prepareForOpening = false)
    {
        if (DrawerPanel is null)
            return;

        if (Position == DrawerPosition.Bottom)
        {
            DrawerPanel.WidthRequest = -1;
            DrawerPanel.HeightRequest = DrawerHeight;
            DrawerPanel.HorizontalOptions = LayoutOptions.Fill;
            DrawerPanel.VerticalOptions = LayoutOptions.End;
            DrawerPanel.StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(18, 18, 0, 0) };
            if (!_isOpeningAnimation || prepareForOpening)
            {
                DrawerPanel.TranslationX = 0;
                DrawerPanel.TranslationY = prepareForOpening || !IsOpen ? DrawerHeight : 0;
            }
            return;
        }

        var panelWidth = Width > 0 ? Math.Min(DrawerWidth, Width) : DrawerWidth;
        DrawerPanel.WidthRequest = panelWidth;
        DrawerPanel.HeightRequest = -1;
        DrawerPanel.HorizontalOptions = Position == DrawerPosition.Right ? LayoutOptions.End : LayoutOptions.Start;
        DrawerPanel.VerticalOptions = LayoutOptions.Fill;
        DrawerPanel.StrokeShape = new RoundRectangle();
        if (!_isOpeningAnimation || prepareForOpening)
        {
            DrawerPanel.TranslationX = prepareForOpening || !IsOpen
                ? Position == DrawerPosition.Right ? panelWidth : -panelWidth
                : 0;
            DrawerPanel.TranslationY = 0;
        }
    }

    private async Task AnimateVisibilityAsync(bool isOpen, int animationVersion)
    {
        if (DrawerPanel is null)
            return;

        if (!isOpen && !IsVisible)
            return;

        if (isOpen)
        {
            await Task.Yield();
            if (animationVersion == _animationVersion)
            {
                await DrawerPanel.TranslateToAsync(0, 0, 220, Easing.CubicOut);
                if (animationVersion == _animationVersion)
                    _isOpeningAnimation = false;
            }
            return;
        }

        var panelWidth = Width > 0 ? Math.Min(DrawerWidth, Width) : DrawerWidth;
        var translationX = Position == DrawerPosition.Bottom ? 0
            : Position == DrawerPosition.Right ? panelWidth : -panelWidth;
        var translationY = Position == DrawerPosition.Bottom ? DrawerHeight : 0;
        await DrawerPanel.TranslateToAsync(translationX, translationY, 180, Easing.CubicIn);
        if (animationVersion == _animationVersion)
            IsVisible = false;
    }

    private void OnCloseClicked(object? sender, EventArgs e) => Close();
    private void OnBackdropClicked(object? sender, EventArgs e) => Close();

    private void Close()
    {
        IsOpen = false;
        Dismissed?.Invoke(this, EventArgs.Empty);
    }
}
