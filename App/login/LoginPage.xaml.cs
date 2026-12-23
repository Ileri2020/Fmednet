using EEE.Components.Utility;

namespace EEE.ClientApp.Pages;

public partial class LoginPage : RoutedView
{
    public LoginPage()
    {
        InitializeComponent();
        LoginForm.ApiBaseUrl = PageLayout.ApiBaseUrl;
        LoginForm.LoginSucceeded += async (_, user) =>
        {
            CommerceSessionState.CurrentUser = user;
            await PageLayout.NavigateToAsync("/home");
        };
        LoginForm.SignUpRequested += async (_, _) => await PageLayout.NavigateToAsync("/signup");
        LoginForm.RequestFailed += async (_, exception) =>
            await DisplayAlertAsync("Sign-in failed", exception.Message, "OK");
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
    }
}
