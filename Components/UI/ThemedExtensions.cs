namespace EEE;

/// <summary>Binds a colour to a theme token so it follows light/dark changes.</summary>
public static class ThemedExtensions
{
    public static T Themed<T>(this T target, string property, string token) where T : BindableObject
    {
        var resources = Application.Current!.Resources;
        var light = (Color)resources[token + "Light"];
        var dark = (Color)resources[token + "Dark"];
        if (target is Microsoft.Maui.Controls.Border border && property == "Stroke")
        {
            border.SetAppTheme<Brush>(Microsoft.Maui.Controls.Border.StrokeProperty,
                new SolidColorBrush(light), new SolidColorBrush(dark));
            return target;
        }

        BindableProperty bindable = (target, property) switch
        {
            (Microsoft.Maui.Controls.Label, "TextColor") => Microsoft.Maui.Controls.Label.TextColorProperty,
            (Microsoft.Maui.Controls.Button, "TextColor") => Microsoft.Maui.Controls.Button.TextColorProperty,
            (InputView, "TextColor") => InputView.TextColorProperty,
            (InputView, "PlaceholderColor") => InputView.PlaceholderColorProperty,
            (EEE.Components.UI.Button, "TextColor") => EEE.Components.UI.Button.TextColorProperty,
            (Picker, "TextColor") => Picker.TextColorProperty,
            (DatePicker, "TextColor") => DatePicker.TextColorProperty,
            (ProgressBar, "ProgressColor") => ProgressBar.ProgressColorProperty,
            (EEE.Components.UI.Chart, "SeriesColor") => EEE.Components.UI.Chart.SeriesColorProperty,
            (VisualElement, "BackgroundColor") => VisualElement.BackgroundColorProperty,
            (BoxView, "Color") => BoxView.ColorProperty,
            (ActivityIndicator, "Color") => ActivityIndicator.ColorProperty,
            _ => throw new NotSupportedException($"No themed '{property}' on {target.GetType().Name}.")
        };
        target.SetAppThemeColor(bindable, light, dark);
        return target;
    }
}
