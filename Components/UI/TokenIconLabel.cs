namespace EEE.Components.UI;

/// <summary>A glyph label whose font size and touch box follow the shared icon scale.</summary>
public sealed class TokenIconLabel : Label
{
    public static readonly BindableProperty SizeTokenProperty = BindableProperty.Create(
        nameof(SizeToken), typeof(double), typeof(TokenIconLabel), 6d, propertyChanged: OnSizeTokenChanged);

    public double SizeToken { get => (double)GetValue(SizeTokenProperty); set => SetValue(SizeTokenProperty, value); }

    public TokenIconLabel()
    {
        HorizontalTextAlignment = TextAlignment.Center;
        VerticalOptions = LayoutOptions.Center;
        SizeChanged += (_, _) => ApplySize();
        ApplySize();
    }

    private static void OnSizeTokenChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((TokenIconLabel)bindable).ApplySize();

    private void ApplySize()
    {
        var key = $"TWIcon{SizeToken:0.#}";
        var size = Application.Current?.Resources.TryGetValue(key, out var tokenValue) == true && tokenValue is double tokenSize
            ? tokenSize
            : TailwindScale.Icon(SizeToken);
        FontSize = size;
        WidthRequest = size;
        HeightRequest = size;
    }
}
