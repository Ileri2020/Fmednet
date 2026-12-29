namespace EEE.Components.Utility;

public class DeferredContentView : ContentView, EEE.ClientApp.IRouteActivationAware
{
    private bool _routeActive = true;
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

    void EEE.ClientApp.IRouteActivationAware.SetRouteActive(bool isActive)
    {
        _routeActive = isActive;
        if (_routeActive && IsLoaded && IsLoadEnabled)
            OnLoadEnabled();
    }

    private void OnLoaded(object? sender, EventArgs args)
    {
        if (IsLoadEnabled && _routeActive)
            OnLoadEnabled();
    }

    private static void OnIsLoadEnabledChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (newValue is true && bindable is DeferredContentView view && view.IsLoaded && view._routeActive)
            view.OnLoadEnabled();
    }
}
