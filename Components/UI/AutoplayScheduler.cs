namespace EEE.Components.UI;

public static class AutoplayScheduler
{
    private static readonly object Gate = new();
    private static readonly List<Registration> Registrations = [];
    private static IDispatcherTimer? _timer;
    private static bool _tickRunning;

    public static IDisposable Register(TimeSpan interval, Func<Task> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval));

        var registration = new Registration(interval, callback);
        lock (Gate)
        {
            Registrations.Add(registration);
            if (_timer is null)
            {
                var dispatcher = Application.Current?.Dispatcher
                    ?? throw new InvalidOperationException("The app dispatcher is unavailable for autoplay.");
                _timer = dispatcher.CreateTimer();
                _timer.Interval = TimeSpan.FromMilliseconds(100);
                _timer.Tick += OnTimerTick;
                _timer.Start();
            }
        }
        return registration;
    }

    private static async void OnTimerTick(object? sender, EventArgs args)
    {
        if (_tickRunning)
            return;

        _tickRunning = true;
        try
        {
            Registration[] due;
            var now = DateTime.UtcNow;
            lock (Gate)
            {
                due = Registrations
                    .Where(registration =>
                        !registration.IsDisposed
                        && !registration.IsRunning
                        && now >= registration.NextTick)
                    .ToArray();
                foreach (var registration in due)
                {
                    registration.IsRunning = true;
                    registration.NextTick = now + registration.Interval;
                }
            }

            foreach (var registration in due)
            {
                try
                {
                    await registration.Callback();
                }
                catch (Exception exception)
                {
                    System.Diagnostics.Trace.TraceError($"Autoplay callback failed: {exception}");
                }
                finally
                {
                    lock (Gate)
                        registration.IsRunning = false;
                }
            }
        }
        finally
        {
            lock (Gate)
            {
                _tickRunning = false;
                if (Registrations.Count == 0 && _timer is not null)
                {
                    _timer.Tick -= OnTimerTick;
                    _timer.Stop();
                    _timer = null;
                }
            }
        }
    }

    private sealed class Registration(TimeSpan interval, Func<Task> callback) : IDisposable
    {
        public TimeSpan Interval { get; } = interval;
        public Func<Task> Callback { get; } = callback;
        public DateTime NextTick { get; set; } = DateTime.UtcNow + interval;
        public bool IsRunning { get; set; }
        public bool IsDisposed { get; private set; }

        public void Dispose()
        {
            lock (Gate)
            {
                if (IsDisposed)
                    return;

                IsDisposed = true;
                Registrations.Remove(this);
                if (Registrations.Count == 0 && _timer is not null && !_tickRunning)
                {
                    _timer.Tick -= OnTimerTick;
                    _timer.Stop();
                    _timer = null;
                }
            }
        }
    }
}
