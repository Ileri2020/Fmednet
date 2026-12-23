namespace EEE.Components.UI;

public partial class Badge : ContentView
{
    public static readonly BindableProperty ClassesProperty = BindableProperty.Create(nameof(Classes), typeof(string), typeof(Badge), string.Empty, propertyChanged: OnClassesChanged);
    public static readonly BindableProperty TextProperty =
        BindableProperty.Create(nameof(Text), typeof(string), typeof(Badge), string.Empty);

    public Badge() => InitializeComponent();

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    /// <summary>Tailwind-style utility classes forwarded to the badge shell and text.</summary>
    public string Classes { get => (string)GetValue(ClassesProperty); set => SetValue(ClassesProperty, value); }

    private static void OnClassesChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var badge = (Badge)bindable;
        var classes = (string?)newValue ?? string.Empty;
        TailwindStyle.SetClasses(badge, classes);
        if (badge.BadgeBorder is not null) TailwindStyle.SetClasses(badge.BadgeBorder, classes);
        if (badge.BadgeLabel is not null) TailwindStyle.SetClasses(badge.BadgeLabel, classes);
    }
}
