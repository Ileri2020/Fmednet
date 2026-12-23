using System.Runtime.CompilerServices;

namespace EEE.Components.UI;

/// <summary>Reusable native equivalents for Tailwind pulse, ping and bounce utilities.</summary>
public static class UiMotion
{
    private static readonly ConditionalWeakTable<VisualElement, MotionState> States = new();

    public static readonly BindableProperty PulseProperty = BindableProperty.CreateAttached(
        "Pulse", typeof(bool), typeof(UiMotion), false, propertyChanged: OnMotionChanged);
    public static readonly BindableProperty PingProperty = BindableProperty.CreateAttached(
        "Ping", typeof(bool), typeof(UiMotion), false, propertyChanged: OnMotionChanged);
    public static readonly BindableProperty BounceProperty = BindableProperty.CreateAttached(
        "Bounce", typeof(bool), typeof(UiMotion), false, propertyChanged: OnMotionChanged);
    public static readonly BindableProperty DurationMillisecondsProperty = BindableProperty.CreateAttached(
        "DurationMilliseconds", typeof(uint), typeof(UiMotion), 600u, propertyChanged: OnMotionChanged);
    public static readonly BindableProperty RepeatDelayMillisecondsProperty = BindableProperty.CreateAttached(
        "RepeatDelayMilliseconds", typeof(uint), typeof(UiMotion), 350u, propertyChanged: OnMotionChanged);

    public static bool GetPulse(BindableObject view) => (bool)view.GetValue(PulseProperty);
    public static void SetPulse(BindableObject view, bool value) => view.SetValue(PulseProperty, value);
    public static bool GetPing(BindableObject view) => (bool)view.GetValue(PingProperty);
    public static void SetPing(BindableObject view, bool value) => view.SetValue(PingProperty, value);
    public static bool GetBounce(BindableObject view) => (bool)view.GetValue(BounceProperty);
    public static void SetBounce(BindableObject view, bool value) => view.SetValue(BounceProperty, value);
    public static uint GetDurationMilliseconds(BindableObject view) => (uint)view.GetValue(DurationMillisecondsProperty);
    public static void SetDurationMilliseconds(BindableObject view, uint value) => view.SetValue(DurationMillisecondsProperty, value);
    public static uint GetRepeatDelayMilliseconds(BindableObject view) => (uint)view.GetValue(RepeatDelayMillisecondsProperty);
    public static void SetRepeatDelayMilliseconds(BindableObject view, uint value) => view.SetValue(RepeatDelayMillisecondsProperty, value);

    private static void OnMotionChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not VisualElement element)
            return;
        var state = States.GetValue(element, static view => new MotionState(view));
        state.Refresh();
    }

    private sealed class MotionState
    {
        private readonly VisualElement _view;
        private CancellationTokenSource? _run;

        public MotionState(VisualElement view)
        {
            _view = view;
            view.Loaded += OnLoaded;
            view.Unloaded += OnUnloaded;
        }

        public void Refresh()
        {
            if (_view.IsLoaded)
                Start();
        }

        private void OnLoaded(object? sender, EventArgs args) => Start();
        private void OnUnloaded(object? sender, EventArgs args) => Stop();

        private void Start()
        {
            Stop();
            if (!GetPulse(_view) && !GetPing(_view) && !GetBounce(_view))
                return;
            _run = new CancellationTokenSource();
            _ = AnimateAsync(_run.Token);
        }

        private void Stop()
        {
            var hadAnimation = _run is not null;
            _run?.Cancel();
            _run?.Dispose();
            _run = null;
            // Avoid invoking the platform animation manager when no animation was started.
            if (hadAnimation)
            {
                _view.AbortAnimation("ScaleTo");
                _view.AbortAnimation("FadeTo");
                _view.AbortAnimation("TranslateTo");
            }
        }

        private async Task AnimateAsync(CancellationToken token)
        {
            try
            {
                var duration = GetDurationMilliseconds(_view);
                while (!token.IsCancellationRequested && _view.IsLoaded)
                {
                    if (GetPulse(_view))
                    {
                        await _view.ScaleToAsync(1.045, duration, Easing.SinInOut);
                        await _view.ScaleToAsync(1, duration, Easing.SinInOut);
                    }
                    else if (GetBounce(_view))
                    {
                        await _view.TranslateToAsync(0, -5, duration / 2, Easing.SinOut);
                        await _view.TranslateToAsync(0, 0, duration / 2, Easing.SinIn);
                    }
                    else
                    {
                        await _view.ScaleToAsync(1.22, duration, Easing.SinOut);
                        await _view.FadeToAsync(0.35, duration, Easing.SinOut);
                        await _view.ScaleToAsync(1, 0, Easing.Linear);
                        await _view.FadeToAsync(1, 0, Easing.Linear);
                    }
                    await Task.Delay((int)GetRepeatDelayMilliseconds(_view), token);
                }
            }
            catch (OperationCanceledException) { }
        }
    }
}
