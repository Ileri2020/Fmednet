using System.Diagnostics;
using System.Threading;
using EEE.Components.Utility;
using Microsoft.Maui.Storage;

namespace EEE.ClientApp;

// Set the app's _UI_PERF environment variable to 1 before launch to record diagnostics.
public static class UiPerformance
{
    public static readonly bool Enabled = Environment.GetEnvironmentVariable(
        $"{AppEnvironment.AppSlug.ToUpperInvariant()}_UI_PERF") == "1";
    private static long _layouts, _styles, _grids, _layoutTicks;
    private static readonly SemaphoreSlim LogLock = new(1, 1);

    public static long LayoutStart() => Enabled ? Stopwatch.GetTimestamp() : 0;
    public static void LayoutCompleted(long start)
    {
        if (start == 0) return;
        Interlocked.Increment(ref _layouts);
        Interlocked.Add(ref _layoutTicks, Stopwatch.GetElapsedTime(start).Ticks);
    }
    public static void Style() { if (Enabled) Interlocked.Increment(ref _styles); }
    public static void Grid() { if (Enabled) Interlocked.Increment(ref _grids); }
    public static NavigationMeasurement? BeginNavigation(string route) => Enabled ? new(route) : null;

    public static void Note(string message)
    {
        if (Enabled) Write(message);
    }

    private static void Write(string line)
    {
        Debug.WriteLine(line);
        _ = Task.Run(async () =>
        {
            await LogLock.WaitAsync();
            try
            {
                var directory = OperatingSystem.IsWindows()
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppEnvironment.StorageDirectoryName)
                    : FileSystem.AppDataDirectory;
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "ui-performance.log");
                await File.AppendAllTextAsync(path, $"{DateTimeOffset.Now:O} {line}{Environment.NewLine}");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                Debug.WriteLine(exception.Message);
            }
            finally { LogLock.Release(); }
        });
    }

    public sealed class NavigationMeasurement
    {
        private readonly string _route;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly long _layoutStart = Interlocked.Read(ref _layouts);
        private readonly long _styleStart = Interlocked.Read(ref _styles);
        private readonly long _gridStart = Interlocked.Read(ref _grids);
        private readonly long _layoutTicksStart = Interlocked.Read(ref _layoutTicks);
        private long _constructed, _loaded = -1, _size = -1, _dispatched = -1;
        internal NavigationMeasurement(string route) => _route = route;
        public void MarkConstructed() => _constructed = _clock.ElapsedMilliseconds;

        public void Observe(VisualElement view)
        {
            var finished = false;
            void Finish()
            {
                if (finished) return;
                finished = true;
                view.Loaded -= Loaded;
                view.SizeChanged -= Sized;
                Write($"route={_route} construct_ms={_constructed} loaded_ms={_loaded} size_ms={_size} dispatched_ms={_dispatched} " +
                    $"root_layouts={Interlocked.Read(ref _layouts) - _layoutStart} root_layout_ms={TimeSpan.FromTicks(Interlocked.Read(ref _layoutTicks) - _layoutTicksStart).TotalMilliseconds:F2} " +
                    $"styles={Interlocked.Read(ref _styles) - _styleStart} " +
                    $"grid_reflows={Interlocked.Read(ref _grids) - _gridStart}");
            }
            void Loaded(object? sender, EventArgs args)
            {
                if (_loaded >= 0 || finished) return;
                _loaded = _clock.ElapsedMilliseconds;
                view.Dispatcher.Dispatch(() => _dispatched = _clock.ElapsedMilliseconds);
                view.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(700), Finish);
            }
            void Sized(object? sender, EventArgs args)
            {
                if (_size < 0 && view.Width > 0 && view.Height > 0) _size = _clock.ElapsedMilliseconds;
            }
            view.Loaded += Loaded;
            view.SizeChanged += Sized;
            if (view.IsLoaded) Loaded(view, EventArgs.Empty);
            Sized(view, EventArgs.Empty);
            view.Dispatcher.DispatchDelayed(TimeSpan.FromSeconds(10), Finish);
        }
    }
}
