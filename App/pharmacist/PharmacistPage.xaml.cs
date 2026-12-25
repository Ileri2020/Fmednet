using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;

namespace EEE.ClientApp.Pages;

public partial class PharmacistPage : RoutedView
{
    private bool _isLoadingIdentity;
    private string _identityError = string.Empty;

    public PharmacistPage()
    {
        InitializeComponent();
        BindingContext = this;
        SetCurrentUser(CommerceSessionState.CurrentUser);
        PharmacistChat.RequestFailed += async (_, exception) =>
            await DisplayAlertAsync("Chat unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(LoadIdentityAsync);
    }

    protected override void OnRouteActivated()
    {
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
        CommerceSessionState.CurrentUserChanged += OnCurrentUserChanged;
        SetCurrentUser(CommerceSessionState.CurrentUser);
    }

    protected override void OnRouteDeactivated() =>
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;

    public bool IsLoadingIdentity
    {
        get => _isLoadingIdentity;
        private set
        {
            if (_isLoadingIdentity == value)
                return;
            _isLoadingIdentity = value;
            OnPropertyChanged();
        }
    }
    public string IdentityError
    {
        get => _identityError;
        private set
        {
            if (_identityError == value)
                return;
            _identityError = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasIdentityError));
        }
    }
    public bool HasIdentityError => !string.IsNullOrWhiteSpace(IdentityError);

    private async Task LoadIdentityAsync()
    {
        IsLoadingIdentity = true;
        IdentityError = string.Empty;
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            SetCurrentUser(user);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            System.Diagnostics.Debug.WriteLine($"Pharmacist session request failed: {exception}");
            IdentityError = "We couldn't check your account. Sign in or try again.";
            SetCurrentUser(null);
        }
        finally
        {
            IsLoadingIdentity = false;
        }
    }

    private void SetCurrentUser(CommerceChatUser? user)
    {
        var signedIn = user is not null && !string.IsNullOrWhiteSpace(user.Id) && user.Id != "nil";
        SignInPanel.IsVisible = !signedIn;
        ChatPanel.IsVisible = signedIn;
        PharmacistChat.CurrentUserRole = signedIn ? user!.Role : "customer";
        PharmacistChat.CurrentUserName = signedIn ? user!.Name : string.Empty;
        PharmacistChat.CurrentUserId = signedIn ? user!.Id : string.Empty;
        if (signedIn)
            IdentityError = string.Empty;
    }

    private void OnCurrentUserChanged() =>
        Dispatcher.Dispatch(() => SetCurrentUser(CommerceSessionState.CurrentUser));

    private void OnOpenLogin(object? sender, EventArgs args)
    {
        if (AppShell.Current?.SharedLayout is { } sharedLayout)
            sharedLayout.LoginCommand.Execute(null);
        else
            _ = PageLayout.NavigateToAsync("/login");
    }

    private async Task OpenWhatsAppAsync()
    {
        var message = Uri.EscapeDataString($"Hello {AppEnvironment.Name}, I would like to speak with a pharmacist.");
        var uri = new Uri($"{AppEnvironment.WhatsAppUrl}?text={message}");
        try
        {
            await Launcher.Default.OpenAsync(uri);
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or UriFormatException or InvalidOperationException)
        {
            await DisplayAlertAsync("Link unavailable", exception.Message, "OK");
        }
    }

    private async void OnOpenWhatsApp(object? sender, TappedEventArgs args) =>
        await OpenWhatsAppAsync();
}
