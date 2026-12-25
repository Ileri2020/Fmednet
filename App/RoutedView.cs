using EEE.Components.Utility;

namespace EEE.ClientApp;

// A route body hosted by the persistent app page. Dialogs belong to that page.
public class RoutedView : ContentView
{
    private readonly SemaphoreSlim _initialLoadGate = new(1, 1);
    private bool _managesInitialLoad;
    private bool _isInitialLoadComplete;
    private bool _initialLoadFailed;
    private bool _rootStyleApplied;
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
        };
    }

    public string? Title { get; set; }

    protected void ManageInitialLoad() => _managesInitialLoad = true;

    protected void SetInitialLoadRetry(Func<Task> retry) => _initialLoad = retry;

    protected void MarkInitialLoadFailed() => _initialLoadFailed = true;

    protected async Task RunInitialLoadAsync(Func<Task> load, bool force = false)
    {
        _initialLoad = load;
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
                    CompleteInitialLoad();
            }
        }
        finally
        {
            _initialLoadGate.Release();
        }
    }

    internal Task RefreshInitialLoadAsync() =>
        _initialLoad is { } load
            ? RunInitialLoadAsync(load, force: true)
            : Task.CompletedTask;

    internal void MarkInitialLoadStale()
    {
        if (_initialLoad is null)
            return;

        Interlocked.Increment(ref _dataInvalidationVersion);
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
