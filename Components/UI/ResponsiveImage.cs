namespace EEE.Components.UI;

/// <summary>Image with a responsive width-to-height ratio, similar to aspect-* utilities.</summary>
public sealed class ResponsiveImage : CachedImage
{
    public static readonly BindableProperty AspectRatioProperty = BindableProperty.Create(
        nameof(AspectRatio), typeof(double), typeof(ResponsiveImage), 1d, propertyChanged: OnMetricChanged);
    public static readonly BindableProperty MinimumImageHeightProperty = BindableProperty.Create(
        nameof(MinimumImageHeight), typeof(double), typeof(ResponsiveImage), 72d, propertyChanged: OnMetricChanged);
    public static readonly BindableProperty MaximumImageHeightProperty = BindableProperty.Create(
        nameof(MaximumImageHeight), typeof(double), typeof(ResponsiveImage), 240d, propertyChanged: OnMetricChanged);

    public double AspectRatio { get => (double)GetValue(AspectRatioProperty); set => SetValue(AspectRatioProperty, value); }
    public double MinimumImageHeight { get => (double)GetValue(MinimumImageHeightProperty); set => SetValue(MinimumImageHeightProperty, value); }
    public double MaximumImageHeight { get => (double)GetValue(MaximumImageHeightProperty); set => SetValue(MaximumImageHeightProperty, value); }

    public ResponsiveImage()
    {
        SizeChanged += (_, _) => UpdateHeight();
    }

    private static void OnMetricChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((ResponsiveImage)bindable).UpdateHeight();

    private void UpdateHeight()
    {
        if (Width <= 0 || AspectRatio <= 0) return;
        var height = Math.Clamp(Width / AspectRatio, MinimumImageHeight, MaximumImageHeight);
        if (Math.Abs(HeightRequest - height) > 1) HeightRequest = height;
    }
}
