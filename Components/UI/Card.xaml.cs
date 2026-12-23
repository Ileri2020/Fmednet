namespace EEE.Components.UI;

public enum CardVariant { Default, Elevated, Outline, Ghost }

public partial class Card : ContentView
{
    private static readonly Shadow NoShadow = new()
    {
        Brush = new SolidColorBrush(Colors.Transparent),
        Opacity = 0,
        Radius = 0,
        Offset = Point.Zero
    };

    public static readonly BindableProperty ClassesProperty = BindableProperty.Create(nameof(Classes), typeof(string), typeof(Card), string.Empty, propertyChanged: OnClassesChanged);
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(Card), string.Empty, propertyChanged: OnHeaderChanged);
    public static readonly BindableProperty SubtitleProperty = BindableProperty.Create(nameof(Subtitle), typeof(string), typeof(Card), string.Empty, propertyChanged: OnHeaderChanged);
    public static readonly BindableProperty HeaderContentProperty = BindableProperty.Create(nameof(HeaderContent), typeof(View), typeof(Card), propertyChanged: OnHeaderChanged);
    public static readonly BindableProperty BodyContentProperty = BindableProperty.Create(nameof(BodyContent), typeof(View), typeof(Card));
    public static readonly BindableProperty FooterContentProperty = BindableProperty.Create(nameof(FooterContent), typeof(View), typeof(Card));
    public static readonly BindableProperty BorderColorProperty = BindableProperty.Create(nameof(BorderColor), typeof(Color), typeof(Card), null, propertyChanged: OnBorderColorChanged);
    public static readonly BindableProperty CardPaddingProperty = BindableProperty.Create(nameof(CardPadding), typeof(Thickness), typeof(Card), new Thickness(20));
    public static readonly BindableProperty HasHeaderProperty = BindableProperty.Create(nameof(HasHeader), typeof(bool), typeof(Card), false);
    public static readonly BindableProperty VariantProperty = BindableProperty.Create(nameof(Variant), typeof(CardVariant), typeof(Card), CardVariant.Default, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(nameof(CornerRadius), typeof(double), typeof(Card), 12d, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty StrokeThicknessProperty = BindableProperty.Create(nameof(StrokeThickness), typeof(double), typeof(Card), 1d, propertyChanged: OnVariantChanged);
    public new static readonly BindableProperty ShadowProperty = BindableProperty.Create(nameof(Shadow), typeof(Shadow), typeof(Card), null, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty BorderStyleProperty = BindableProperty.Create(nameof(BorderStyle), typeof(Style), typeof(Card), propertyChanged: OnVariantChanged);

    public Card()
    {
        InitializeComponent();
        ApplyVariant();
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    /// <summary>Tailwind-style utility classes applied to the card shell and outer constraint.</summary>
    public string Classes { get => (string)GetValue(ClassesProperty); set => SetValue(ClassesProperty, value); }
    public string Subtitle { get => (string)GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
    public View? HeaderContent { get => (View?)GetValue(HeaderContentProperty); set => SetValue(HeaderContentProperty, value); }
    public View? BodyContent { get => (View?)GetValue(BodyContentProperty); set => SetValue(BodyContentProperty, value); }
    public View? FooterContent { get => (View?)GetValue(FooterContentProperty); set => SetValue(FooterContentProperty, value); }
    public Color? BorderColor { get => (Color?)GetValue(BorderColorProperty); set => SetValue(BorderColorProperty, value); }
    public Thickness CardPadding { get => (Thickness)GetValue(CardPaddingProperty); set => SetValue(CardPaddingProperty, value); }
    public bool HasHeader { get => (bool)GetValue(HasHeaderProperty); private set => SetValue(HasHeaderProperty, value); }
    public CardVariant Variant { get => (CardVariant)GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public new Shadow? Shadow { get => (Shadow?)GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }
    /// <summary>Optional native Border style for app-specific visual overrides.</summary>
    public Style? BorderStyle { get => (Style?)GetValue(BorderStyleProperty); set => SetValue(BorderStyleProperty, value); }

    private static void OnVariantChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((Card)bindable).ApplyVariant();

    private static void OnClassesChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var card = (Card)bindable;
        var classes = (string?)newValue ?? string.Empty;
        TailwindStyle.SetClasses(card, classes);
        if (card.CardBorder is not null) TailwindStyle.SetClasses(card.CardBorder, classes);
    }

    private void ApplyVariant()
    {
        if (CardBorder is null) return;
        CardBorder.Style = BorderStyle;
        CardBorder.StrokeThickness = StrokeThickness;
        CardBorder.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
        {
            CornerRadius = new CornerRadius(CornerRadius)
        };
        CardBorder.Shadow = Shadow ?? NoShadow;
        if (Variant != CardVariant.Ghost)
            RestoreThemeSurface();
        if (Variant == CardVariant.Elevated)
            CardBorder.Shadow = Application.Current?.Resources["TWShadowMd"] as Shadow ?? NoShadow;
        else if (Variant == CardVariant.Ghost)
        {
            CardBorder.Stroke = Colors.Transparent;
            CardBorder.BackgroundColor = Colors.Transparent;
            CardBorder.Shadow = NoShadow;
        }
        else if (Variant == CardVariant.Outline)
        {
            RestoreThemeSurface();
            CardBorder.StrokeThickness = Math.Max(1, StrokeThickness);
            CardBorder.Shadow = NoShadow;
        }
        else
        {
            RestoreThemeSurface();
        }
    }

    private void RestoreThemeSurface()
    {
        var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var borderKey = dark ? "ThemeBorderDark" : "ThemeBorderLight";
        var surfaceKey = dark ? "ThemeSurfaceDark" : "ThemeSurfaceLight";
        if (Application.Current?.Resources.TryGetValue(borderKey, out var border) == true && border is Color borderColor)
            CardBorder.Stroke = borderColor;
        if (Application.Current?.Resources.TryGetValue(surfaceKey, out var surface) == true && surface is Color surfaceColor)
            CardBorder.BackgroundColor = surfaceColor;
    }

    private static void OnHeaderChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var card = (Card)bindable;
        card.HasHeader = !string.IsNullOrWhiteSpace(card.Title)
            || !string.IsNullOrWhiteSpace(card.Subtitle)
            || card.HeaderContent is not null;
    }

    private static void OnBorderColorChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var card = (Card)bindable;
        if (newValue is Color color && card.CardBorder is not null)
            card.CardBorder.Stroke = color;
    }
}
