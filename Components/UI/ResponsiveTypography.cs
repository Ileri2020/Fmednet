using System.Runtime.CompilerServices;

namespace EEE.Components.UI;

/// <summary>Applies breakpoint-specific font sizes to a native label, analogous to sm:text-* variants.</summary>
public static class ResponsiveTypography
{
    public static readonly BindableProperty CompactFontSizeProperty = Add("CompactFontSize");
    public static readonly BindableProperty SmallFontSizeProperty = Add("SmallFontSize");
    public static readonly BindableProperty MediumFontSizeProperty = Add("MediumFontSize");
    public static readonly BindableProperty LargeFontSizeProperty = Add("LargeFontSize");
    public static readonly BindableProperty ExtraLargeFontSizeProperty = Add("ExtraLargeFontSize");
    private static readonly ConditionalWeakTable<Label, Watcher> Watchers = new();

    public static double GetCompactFontSize(BindableObject view) => (double)view.GetValue(CompactFontSizeProperty);
    public static void SetCompactFontSize(BindableObject view, double value) => view.SetValue(CompactFontSizeProperty, value);
    public static double GetSmallFontSize(BindableObject view) => (double)view.GetValue(SmallFontSizeProperty);
    public static void SetSmallFontSize(BindableObject view, double value) => view.SetValue(SmallFontSizeProperty, value);
    public static double GetMediumFontSize(BindableObject view) => (double)view.GetValue(MediumFontSizeProperty);
    public static void SetMediumFontSize(BindableObject view, double value) => view.SetValue(MediumFontSizeProperty, value);
    public static double GetLargeFontSize(BindableObject view) => (double)view.GetValue(LargeFontSizeProperty);
    public static void SetLargeFontSize(BindableObject view, double value) => view.SetValue(LargeFontSizeProperty, value);
    public static double GetExtraLargeFontSize(BindableObject view) => (double)view.GetValue(ExtraLargeFontSizeProperty);
    public static void SetExtraLargeFontSize(BindableObject view, double value) => view.SetValue(ExtraLargeFontSizeProperty, value);

    private static BindableProperty Add(string name) => BindableProperty.CreateAttached(
        name, typeof(double), typeof(ResponsiveTypography), 0d, propertyChanged: OnChanged);

    private static void OnChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is Label label)
            Watchers.GetValue(label, static item => new Watcher(item)).Apply();
    }

    private sealed class Watcher
    {
        private readonly Label _label;
        private readonly double _defaultSize;

        public Watcher(Label label)
        {
            _label = label;
            _defaultSize = label.FontSize;
            label.SizeChanged += (_, _) => Apply();
            label.Loaded += (_, _) => Apply();
        }

        public void Apply()
        {
            var width = _label.Window?.Width ?? GetPageWidth(_label);
            if (width <= 0) width = _label.Width;
            var requested = width >= TailwindScale.BreakpointXl ? GetExtraLargeFontSize(_label)
                : width >= TailwindScale.BreakpointLg ? GetLargeFontSize(_label)
                : width >= TailwindScale.BreakpointMd ? GetMediumFontSize(_label)
                : width >= TailwindScale.BreakpointSm ? GetSmallFontSize(_label)
                : GetCompactFontSize(_label);
            _label.FontSize = requested > 0 ? requested : _defaultSize;
        }

        private static double GetPageWidth(Element element)
        {
            for (Element? current = element; current is not null; current = current.Parent)
                if (current is ContentPage page && page.Width > 0)
                    return page.Width;
            return 0;
        }
    }
}
