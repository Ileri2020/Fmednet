using EEE.Components.Utility;

namespace EEE.ClientApp;

// A route body hosted by the persistent app page. Dialogs belong to that page.
public class RoutedView : ContentView
{
    private readonly SemaphoreSlim _initialLoadGate = new(1, 1);
    private readonly object _routeActivationSync = new();
    private TaskCompletionSource<bool> _routeActiveSignal = CreateRouteActiveSignal();
    private TaskCompletionSource<bool> _initialLoadSettled = CreateInitialLoadSignal();
    private Task _initialLoadTask = Task.CompletedTask;
    private bool _managesInitialLoad;
    private bool _isInitialLoadComplete;
    private bool _initialLoadFailed;
    private bool _rootStyleApplied;
    private bool _isRouteActive;
    private bool _routeActivationNotified;
    private bool _routeActivationInitialized;
    private bool _initialLoadStale;
    private long _dataInvalidationVersion;
    private Func<Task>? _initialLoad;

    public RoutedView()
    {
        Loaded += (_, _) =>
        {
            if (!_rootStyleApplied)
            {
                BackgroundColor = Colors.Transparent;
                EEE.Components.UI.TailwindStyle.SetClasses(
                    this,
                    "bg-gradient-to-br from-background/5 via-accent/10 to-accent-secondary/20");
                _rootStyleApplied = true;
            }
            if (!_managesInitialLoad)
                CompleteInitialLoad();
            UpdateRouteActivation();
        };
        Unloaded += (_, _) => UpdateRouteActivation();
    }

    public string? Title { get; set; }
    internal event Action<RoutedView, bool>? RouteActivationChanged;

    protected void ManageInitialLoad() => _managesInitialLoad = true;

    protected void SetInitialLoadRetry(Func<Task> retry) => _initialLoad = retry;

    protected void MarkInitialLoadFailed()
    {
        _initialLoadFailed = true;
        _initialLoadSettled.TrySetResult(false);
    }

    protected void RefreshInitialLoadForRouteChange(Func<Task> load)
    {
        if (!_routeActivationNotified)
            return;

        MarkInitialLoadStale();
        _ = RunInitialLoadAsync(load);
    }

    internal void SetRouteActive(bool isActive)
    {
        _isRouteActive = isActive;
        UpdateRouteActivation();
    }

    internal bool IsRouteActive => _routeActivationNotified;

    protected virtual void OnRouteActivated()
    {
    }

    protected virtual void OnRouteDeactivated()
    {
    }

    private void UpdateRouteActivation()
    {
        var shouldBeActive = _isRouteActive && IsLoaded;
        lock (_routeActivationSync)
        {
            if (_routeActivationInitialized && _routeActivationNotified == shouldBeActive)
                return;

            _routeActivationInitialized = true;
            _routeActivationNotified = shouldBeActive;
            if (shouldBeActive)
                _routeActiveSignal.TrySetResult(true);
            else
                _routeActiveSignal = CreateRouteActiveSignal();
        }

        if (shouldBeActive)
        {
            OnRouteActivated();
            NotifyRouteActivation(true);
            RouteActivationChanged?.Invoke(this, true);
            if (_initialLoadStale && _initialLoad is not null)
                _ = RefreshInitialLoadAsync();
        }
        else
        {
            OnRouteDeactivated();
            NotifyRouteActivation(false);
            RouteActivationChanged?.Invoke(this, false);
        }
    }

    private void NotifyRouteActivation(bool isActive)
    {
        foreach (var awareView in FindRouteAwareViews(this))
            awareView.SetRouteActive(isActive);
    }

    private static IEnumerable<IRouteActivationAware> FindRouteAwareViews(View root)
    {
        if (root is IRouteActivationAware aware)
            yield return aware;

        IEnumerable<View> children = root switch
        {
            ContentView { Content: View content } => [content],
            Border { Content: View content } => [content],
            Layout layout => layout.Children.OfType<View>(),
            _ => []
        };
        foreach (var child in children)
        {
            foreach (var descendant in FindRouteAwareViews(child))
                yield return descendant;
        }
    }

    protected Task RunInitialLoadAsync(Func<Task> load, bool force = false)
    {
        _initialLoad = load;
        _initialLoadTask = RunInitialLoadCoreAsync(load, force);
        return _initialLoadTask;
    }

    private async Task RunInitialLoadCoreAsync(Func<Task> load, bool force)
    {
        await WaitForRouteActivationAsync();
        await Task.Yield();
        await _initialLoadGate.WaitAsync();
        try
        {
            if (force)
                _isInitialLoadComplete = false;
            if (!force && _isInitialLoadComplete && !_initialLoadFailed)
                return;

            _initialLoadFailed = false;
            var invalidationVersion = Interlocked.Read(ref _dataInvalidationVersion);
            using var requestScope = UtilityApi.BeginRequestScope();
            var completed = false;
            try
            {
                await load();
                completed = true;
            }
            finally
            {
                _initialLoadFailed = !completed || requestScope.HasFailures;
                if (!_initialLoadFailed
                    && invalidationVersion == Interlocked.Read(ref _dataInvalidationVersion))
                {
                    _initialLoadStale = false;
                    CompleteInitialLoad();
                }
                else
                    _initialLoadSettled.TrySetResult(false);
            }
        }
        finally
        {
            _initialLoadGate.Release();
        }
    }

    private async Task WaitForRouteActivationAsync()
    {
        while (true)
        {
            Task activeTask;
            lock (_routeActivationSync)
            {
                if (_routeActivationNotified)
                    return;
                activeTask = _routeActiveSignal.Task;
            }

            await activeTask;
        }
    }

    private static TaskCompletionSource<bool> CreateRouteActiveSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task RefreshInitialLoadAsync() =>
        _initialLoad is { } load
            ? RunInitialLoadAsync(load, force: true)
            : Task.CompletedTask;

    internal async Task WarmInitialLoadAsync()
    {
        await Task.Yield();
        await _initialLoadTask;
        if (_managesInitialLoad && !_isInitialLoadComplete && !_initialLoadFailed)
            await Task.WhenAny(_initialLoadSettled.Task, Task.Delay(TimeSpan.FromSeconds(20)));
    }

    protected internal void MarkInitialLoadStale()
    {
        if (_initialLoad is null)
            return;

        Interlocked.Increment(ref _dataInvalidationVersion);
        _initialLoadSettled = CreateInitialLoadSignal();
        _initialLoadStale = true;
        _isInitialLoadComplete = false;
    }

    internal void RetryInitialLoadIfFailed()
    {
        if (!_initialLoadFailed || _initialLoad is null)
            return;

        CommerceSessionState.ResetFailedSessionCheck();
        _initialLoadFailed = false;
        _isInitialLoadComplete = false;
        _ = RunInitialLoadAsync(_initialLoad);
    }

    protected void CompleteInitialLoad()
    {
        if (_isInitialLoadComplete || UtilityApi.CurrentRequestHasFailed)
            return;

        _isInitialLoadComplete = true;
        _initialLoadStale = false;
        _initialLoadSettled.TrySetResult(true);
    }

    private static TaskCompletionSource<bool> CreateInitialLoadSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected static string CreateAccountSignInRoute(string returnToRoute) =>
        $"/account?auth=login&returnTo={Uri.EscapeDataString(returnToRoute)}";

    protected static string CreateRouteWithQuery(string route, params (string Name, string? Value)[] values)
    {
        var query = values
            .Where(item => !string.IsNullOrWhiteSpace(item.Value))
            .Select(item => $"{Uri.EscapeDataString(item.Name)}={Uri.EscapeDataString(item.Value!)}")
            .ToArray();
        return query.Length == 0 ? route : $"{route}?{string.Join("&", query)}";
    }

    private static Page Host => AppShell.Current
        ?? throw new InvalidOperationException("The app host is not available.");

    protected Task DisplayAlertAsync(string title, string message, string cancel) =>
        Host.DisplayAlertAsync(title, message, cancel);

    protected Task<bool> DisplayAlertAsync(string title, string message, string accept, string cancel) =>
        Host.DisplayAlertAsync(title, message, accept, cancel);

    protected Task<string> DisplayActionSheetAsync(string title, string cancel, string? destruction, params string[] buttons) =>
        Host.DisplayActionSheetAsync(title, cancel, destruction, buttons);

    protected Task<string?> DisplayPromptAsync(string title, string message) =>
        Host.DisplayPromptAsync(title, message);
}

internal interface IRouteActivationAware
{
    void SetRouteActive(bool isActive);
}
