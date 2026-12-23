namespace EEE.Components.UI;

/// <summary>Reusable pulsing native placeholder. Set its size and corner radius at the call site.</summary>
public class SkeletonPlaceholder : BoxView
{
    public static readonly BindableProperty IsActiveProperty = BindableProperty.Create(
        nameof(IsActive), typeof(bool), typeof(SkeletonPlaceholder), true, propertyChanged: OnActiveChanged);

    public bool IsActive { get => (bool)GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

    public SkeletonPlaceholder()
    {
        var resourceKey = Application.Current?.RequestedTheme == AppTheme.Dark ? "ThemeMutedDark" : "ThemeMutedLight";
        Color = Application.Current?.Resources.TryGetValue(resourceKey, out var value) == true && value is Color themeColor
            ? themeColor
            : TailwindScale.ThemeColor("ThemeMutedLight", "ThemeMutedDark", Colors.Transparent);
        CornerRadius = 10;
        IsVisible = IsActive;
    }

    private static void OnActiveChanged(BindableObject bindable, object oldValue, object newValue)
    {
        ((SkeletonPlaceholder)bindable).IsVisible = (bool)newValue;
    }
}
