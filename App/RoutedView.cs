namespace EEE.ClientApp;

// A route body hosted by the persistent app page. Dialogs belong to that page.
public class RoutedView : ContentView
{
    private bool _managesInitialLoad;
    private bool _isInitialLoadComplete;

    public RoutedView()
    {
        Loaded += (_, _) =>
        {
            BackgroundColor = Colors.Transparent;
            EEE.Components.UI.TailwindStyle.SetClasses(
                this,
                "bg-gradient-to-br from-background/5 via-accent/10 to-accent-secondary/20");
            if (!_managesInitialLoad)
                CompleteInitialLoad();
        };
    }

    public string? Title { get; set; }
    public bool IsInitialLoadComplete => _isInitialLoadComplete;
    public event EventHandler? InitialLoadCompleted;

    protected void ManageInitialLoad() => _managesInitialLoad = true;

    protected async Task RunInitialLoadAsync(Func<Task> load)
    {
        try
        {
            await load();
        }
        finally
        {
            CompleteInitialLoad();
        }
    }

    protected void CompleteInitialLoad()
    {
        if (_isInitialLoadComplete)
            return;

        _isInitialLoadComplete = true;
        InitialLoadCompleted?.Invoke(this, EventArgs.Empty);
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
