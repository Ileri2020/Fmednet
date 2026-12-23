using Microsoft.Maui.Layouts;

namespace EEE.Components.UI;

/// <summary>Attached native helpers for common Tailwind layout utilities.</summary>
public static class TailwindLayout
{
    public static readonly BindableProperty MxAutoProperty = BindableProperty.CreateAttached(
        "MxAuto", typeof(bool), typeof(TailwindLayout), false, propertyChanged: OnMxAutoChanged);
    public static readonly BindableProperty JustifyCenterProperty = BindableProperty.CreateAttached(
        "JustifyCenter", typeof(bool), typeof(TailwindLayout), false, propertyChanged: OnAlignmentChanged);
    public static readonly BindableProperty ItemsCenterProperty = BindableProperty.CreateAttached(
        "ItemsCenter", typeof(bool), typeof(TailwindLayout), false, propertyChanged: OnAlignmentChanged);
    public static readonly BindableProperty OverflowClipProperty = BindableProperty.CreateAttached(
        "OverflowClip", typeof(bool), typeof(TailwindLayout), false, propertyChanged: OnOverflowChanged);

    public static bool GetMxAuto(BindableObject view) => (bool)view.GetValue(MxAutoProperty);
    public static void SetMxAuto(BindableObject view, bool value) => view.SetValue(MxAutoProperty, value);
    public static bool GetJustifyCenter(BindableObject view) => (bool)view.GetValue(JustifyCenterProperty);
    public static void SetJustifyCenter(BindableObject view, bool value) => view.SetValue(JustifyCenterProperty, value);
    public static bool GetItemsCenter(BindableObject view) => (bool)view.GetValue(ItemsCenterProperty);
    public static void SetItemsCenter(BindableObject view, bool value) => view.SetValue(ItemsCenterProperty, value);
    public static bool GetOverflowClip(BindableObject view) => (bool)view.GetValue(OverflowClipProperty);
    public static void SetOverflowClip(BindableObject view, bool value) => view.SetValue(OverflowClipProperty, value);

    private static void OnMxAutoChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is View element)
            element.HorizontalOptions = (bool)newValue ? LayoutOptions.Center : LayoutOptions.Fill;
    }

    private static void OnAlignmentChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not VisualElement element) return;
        var justifyCenter = GetJustifyCenter(bindable);
        var itemsCenter = GetItemsCenter(bindable);
        if (element is TailwindFlexLayout flex)
        {
            flex.Justify = justifyCenter ? TailwindJustify.Center : TailwindJustify.Start;
            flex.Items = itemsCenter ? TailwindItems.Center : TailwindItems.Stretch;
        }
        else if (element is FlexLayout otherFlex)
        {
            otherFlex.JustifyContent = justifyCenter ? FlexJustify.Center : FlexJustify.Start;
            otherFlex.AlignItems = itemsCenter ? FlexAlignItems.Center : FlexAlignItems.Stretch;
        }
        else if (element is Grid grid)
        {
            foreach (var child in grid.Children.OfType<View>())
            {
                child.HorizontalOptions = justifyCenter ? LayoutOptions.Center : LayoutOptions.Fill;
                child.VerticalOptions = itemsCenter ? LayoutOptions.Center : LayoutOptions.Fill;
            }
        }
    }

    private static void OnOverflowChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is Layout layout)
            layout.IsClippedToBounds = (bool)newValue;
    }
}
