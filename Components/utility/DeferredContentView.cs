namespace EEE.Components.Utility;

public class DeferredContentView : ContentView
{
    public static readonly BindableProperty IsLoadEnabledProperty =
        BindableProperty.Create(
            nameof(IsLoadEnabled),
            typeof(bool),
            typeof(DeferredContentView),
            true,
            propertyChanged: OnIsLoadEnabledChanged);

    public DeferredContentView()
    {
        Loaded += OnLoaded;
    }

    public bool IsLoadEnabled
    {
        get => (bool)GetValue(IsLoadEnabledProperty);
        set => SetValue(IsLoadEnabledProperty, value);
    }

    protected virtual void OnLoadEnabled()
    {
    }

    private void OnLoaded(object? sender, EventArgs args)
    {
        if (IsLoadEnabled)
            OnLoadEnabled();
    }

    private static void OnIsLoadEnabledChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (newValue is true && bindable is DeferredContentView view && view.IsLoaded)
            view.OnLoadEnabled();
    }
}
