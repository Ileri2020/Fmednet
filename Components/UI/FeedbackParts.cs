using EEE.Components.Utility;

namespace EEE.Components.UI;

public enum AlertVariant { Default, Destructive }
public class Alert : ContentView
{
    public static readonly BindableProperty VariantProperty = BindableProperty.Create(nameof(Variant), typeof(AlertVariant), typeof(Alert), AlertVariant.Default);
    public Alert() => Padding = 16;
    public AlertVariant Variant { get => (AlertVariant)GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
}
public class AlertTitle : CardTitle
{
    public AlertTitle()
    {
        Label.FontFamily = AppEnvironment.RegularFontFamily;
    }
}
public class AlertDescription : CardDescription { }
public class Progress : ContentView
{
    public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(double), typeof(Progress), 0d, propertyChanged: (b,o,n) => ((Progress)b)._bar.Progress = Math.Clamp((double)n / 100d, 0, 1));
    private readonly ProgressBar _bar = new();
    public Progress() => Content = _bar;
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
}
public class Separator : BoxView { public Separator() { HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSizePx", 1); HorizontalOptions = LayoutOptions.Fill; this.Themed("Color", "ThemeBorder"); } }
public class Skeleton : SkeletonPlaceholder { }
public class Toast : ContentView
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(Toast), string.Empty, propertyChanged: OnChanged);
    public static readonly BindableProperty DescriptionProperty = BindableProperty.Create(nameof(Description), typeof(string), typeof(Toast), string.Empty, propertyChanged: OnChanged);
    private readonly Microsoft.Maui.Controls.Label _title = new() { FontFamily = AppEnvironment.SemiboldFontFamily };
    private readonly Microsoft.Maui.Controls.Label _description = new() { LineBreakMode = LineBreakMode.WordWrap };
    public Toast()
    {
        MaximumWidthRequest = 360;
        var dismiss = new Microsoft.Maui.Controls.Button
        {
            Text = "×",
            FontSize = EEE.Components.UI.TailwindScale.Text("xl"),
            Padding = 0,
            WidthRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize8", 32),
            HeightRequest = EEE.Components.UI.TailwindScale.ResourceNumber("TWSize8", 32),
            Style = (Style)Application.Current!.Resources["ThemeButtonGhost"]
        };
        dismiss.Clicked += (_, _) => Dismissed?.Invoke(this);
        SemanticProperties.SetDescription(dismiss, "Dismiss notification");
        var content = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = 8
        };
        var text = new VerticalStackLayout
        {
            Spacing = 4,
            VerticalOptions = LayoutOptions.Center,
            Children = { _title, _description }
        };
        content.Add(text);
        content.Add(dismiss, 1);
        var border = new Border
        {
            Padding = 12,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            Content = content
        };
        border.SetAppThemeColor(Border.BackgroundColorProperty,
            (Color)Application.Current.Resources["ThemeSurfaceLight"],
            (Color)Application.Current.Resources["ThemeSurfaceDark"]);
        var stroke = new SolidColorBrush();
        stroke.SetAppThemeColor(SolidColorBrush.ColorProperty,
            (Color)Application.Current.Resources["ThemeBorderLight"],
            (Color)Application.Current.Resources["ThemeBorderDark"]);
        border.Stroke = stroke;
        _title.SetAppThemeColor(Microsoft.Maui.Controls.Label.TextColorProperty,
            (Color)Application.Current.Resources["ThemeForegroundLight"],
            (Color)Application.Current.Resources["ThemeForegroundDark"]);
        _description.SetAppThemeColor(Microsoft.Maui.Controls.Label.TextColorProperty,
            (Color)Application.Current.Resources["ThemeMutedForegroundLight"],
            (Color)Application.Current.Resources["ThemeMutedForegroundDark"]);
        Content = border;
    }
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
    public event Action<Toast>? Dismissed;
    private static void OnChanged(BindableObject b, object o, object n) { var toast=(Toast)b; toast._title.Text=toast.Title; toast._description.Text=toast.Description; }
}
public class ToastHost : Grid
{
    private readonly List<Toast> _activeToasts = [];

    public void Show(string title, string description = "")
    {
        var toast = new Toast { Title = title, Description = description };
        toast.Dismissed += Dismiss;
        _activeToasts.Insert(0, toast);
        Children.Add(toast);
        ArrangeToasts();
    }

    public void Dismiss(Toast toast)
    {
        toast.Dismissed -= Dismiss;
        _activeToasts.Remove(toast);
        Children.Remove(toast);
        ArrangeToasts();
    }

    private void ArrangeToasts()
    {
        for (var index = 0; index < _activeToasts.Count; index++)
        {
            var toast = _activeToasts[index];
            var visibleLayer = Math.Min(index, 5);
            toast.HorizontalOptions = LayoutOptions.End;
            toast.VerticalOptions = LayoutOptions.Start;
            toast.TranslationX = -visibleLayer * 10;
            toast.TranslationY = visibleLayer * 12;
            toast.Opacity = 1 - visibleLayer * 0.06;
            toast.ZIndex = _activeToasts.Count - index;
        }
    }
}
public class Sonner : ToastHost { }
public class Toaster : ToastHost { }
public class ThemeProvider : ContentView { }
