using Microsoft.Maui.Controls.Shapes;

namespace EEE.Components.UI;

public enum SheetPosition
{
    Bottom,
    Right
}

public partial class Sheet : ContentView
{
    private int _animationVersion;

    public static readonly BindableProperty IsOpenProperty =
        BindableProperty.Create(
            nameof(IsOpen),
            typeof(bool),
            typeof(Sheet),
            false,
            BindingMode.TwoWay,
            propertyChanged: OnIsOpenChanged);

    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(Sheet), string.Empty);
    public static readonly BindableProperty BodyContentProperty = BindableProperty.Create(nameof(BodyContent), typeof(View), typeof(Sheet));
    public static readonly BindableProperty FooterContentProperty = BindableProperty.Create(nameof(FooterContent), typeof(View), typeof(Sheet));
    public static readonly BindableProperty PositionProperty = BindableProperty.Create(nameof(Position), typeof(SheetPosition), typeof(Sheet), SheetPosition.Bottom, propertyChanged: OnPositionChanged);
    public static readonly BindableProperty SheetWidthProperty = BindableProperty.Create(nameof(SheetWidth), typeof(double), typeof(Sheet), 420d);
    public static readonly BindableProperty SheetHeightProperty = BindableProperty.Create(nameof(SheetHeight), typeof(double), typeof(Sheet), -1d);

    public Sheet()
    {
        InitializeComponent();
        UpdateVisibility(false);
    }

    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public View? BodyContent { get => (View?)GetValue(BodyContentProperty); set => SetValue(BodyContentProperty, value); }
    public View? FooterContent { get => (View?)GetValue(FooterContentProperty); set => SetValue(FooterContentProperty, value); }
    public SheetPosition Position { get => (SheetPosition)GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    public double SheetWidth { get => (double)GetValue(SheetWidthProperty); set => SetValue(SheetWidthProperty, value); }
    public double SheetHeight { get => (double)GetValue(SheetHeightProperty); set => SetValue(SheetHeightProperty, value); }

    public event EventHandler? Dismissed;

    private static void OnIsOpenChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is Sheet sheet && newValue is bool isOpen)
        {
            sheet.UpdateVisibility(isOpen);
        }
    }

    private void UpdateVisibility(bool isOpen)
    {
        var animationVersion = Interlocked.Increment(ref _animationVersion);
        if (isOpen)
        {
            IsVisible = true;
            InputTransparent = false;
            UpdatePosition(prepareForOpening: true);
        }
        else
        {
            InputTransparent = true;
        }
        _ = AnimateVisibilityAsync(isOpen, animationVersion);
    }

    private static void OnPositionChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((Sheet)bindable).UpdatePosition();

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        UpdatePosition();
    }

    private void UpdatePosition(bool prepareForOpening = false)
    {
        if (SheetPanel is null)
            return;

        if (Position == SheetPosition.Right)
        {
            SheetPanel.WidthRequest = SheetWidth;
            SheetPanel.HeightRequest = -1;
            SheetPanel.Margin = Thickness.Zero;
            SheetPanel.HorizontalOptions = LayoutOptions.End;
            SheetPanel.VerticalOptions = LayoutOptions.Fill;
            SheetPanel.StrokeShape = new RoundRectangle();
            SheetPanel.TranslationX = prepareForOpening || !IsOpen ? SheetWidth : 0;
            SheetPanel.TranslationY = 0;
            return;
        }

        SheetPanel.WidthRequest = -1;
        SheetPanel.HeightRequest = SheetHeight;
        SheetPanel.Margin = new Thickness(12);
        SheetPanel.HorizontalOptions = LayoutOptions.Fill;
        SheetPanel.VerticalOptions = LayoutOptions.End;
        SheetPanel.StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) };
        SheetPanel.TranslationX = 0;
        SheetPanel.TranslationY = prepareForOpening || !IsOpen
            ? SheetHeight > 0 ? SheetHeight : Math.Max(Height, 520)
            : 0;
    }

    private async Task AnimateVisibilityAsync(bool isOpen, int animationVersion)
    {
        if (SheetPanel is null)
            return;

        if (!isOpen && !IsVisible)
            return;

        if (isOpen)
        {
            await Task.Yield();
            if (animationVersion == _animationVersion)
                await Task.WhenAll(
                    SheetPanel.TranslateToAsync(0, 0, 240, Easing.CubicOut),
                    SheetBackdrop.FadeToAsync(0.8, 240, Easing.CubicOut));
            return;
        }

        var translationX = Position == SheetPosition.Right ? SheetWidth : 0;
        var translationY = Position == SheetPosition.Bottom
            ? SheetHeight > 0 ? SheetHeight : Math.Max(Height, 520)
            : 0;
        await Task.WhenAll(
            SheetPanel.TranslateToAsync(translationX, translationY, 180, Easing.CubicIn),
            SheetBackdrop.FadeToAsync(0, 180, Easing.CubicIn));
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
