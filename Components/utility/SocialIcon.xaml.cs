using Microsoft.Maui.Controls.Shapes;

namespace EEE.Components.Utility;

public partial class SocialIcon : ContentView
{
    public static readonly BindableProperty PathDataProperty =
        BindableProperty.Create(nameof(PathData), typeof(string), typeof(SocialIcon), string.Empty, propertyChanged: OnPathDataChanged);

    public SocialIcon() => InitializeComponent();

    public string PathData { get => (string)GetValue(PathDataProperty); set => SetValue(PathDataProperty, value); }

    private static void OnPathDataChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var icon = (SocialIcon)bindable;
        var path = (string)newValue;
        icon.IconPath.Data = string.IsNullOrWhiteSpace(path)
            ? null
            : new PathGeometryConverter().ConvertFromInvariantString(path) as Geometry;
    }
}
