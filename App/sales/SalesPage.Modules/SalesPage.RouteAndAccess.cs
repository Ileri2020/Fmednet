using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using EEE.Components.Utility;
using AutocompleteEntry = EEE.Components.UI.AutocompleteEntry;
using TailwindScale = EEE.Components.UI.TailwindScale;
using AppButton = EEE.Components.UI.Button;
using AppButtonSize = EEE.Components.UI.ButtonSize;
using AppButtonVariant = EEE.Components.UI.ButtonVariant;
using AppFlexLayout = EEE.Components.UI.TailwindFlexLayout;
using AppFlexItems = EEE.Components.UI.TailwindItems;
using AppFlexJustify = EEE.Components.UI.TailwindJustify;

namespace EEE.ClientApp.Pages;

public partial class SalesPage
{

    protected override void OnRouteActivated()
    {
        _isSalesRouteActive = true;
        _multiSalesTab?.SetEmbeddedActive(_isMultisalesTabActive);
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
        CommerceSessionState.CurrentUserChanged += OnCurrentUserChanged;
        if (SignInRequiredPrompt.IsVisible && CommerceSessionState.CurrentUser is not null)
            _ = RefreshAfterSignInAsync();
    }

    protected override void OnRouteDeactivated()
    {
        _isSalesRouteActive = false;
        _multiSalesTab?.SetEmbeddedActive(false);
        CommerceSessionState.CurrentUserChanged -= OnCurrentUserChanged;
    }

    private Task RenderAsync() =>
        Microsoft.Maui.ApplicationModel.MainThread.IsMainThread
            ? RenderCoreAsync()
            : Microsoft.Maui.ApplicationModel.MainThread.InvokeOnMainThreadAsync(RenderCoreAsync);

    private async Task RenderCoreAsync()
    {
        SalesScroll.IsVisible = true;
        SalesTabTriggerScroll.IsVisible = false;
        SalesTabTriggers.IsVisible = false;
        MultiSalesHost.IsVisible = false;
        _multiSalesTab?.SetEmbeddedActive(false);
        SignInRequiredPrompt.IsVisible = false;
        AccessLoading.IsVisible = true;
        ClearWorkspace();
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (user is null)
            {
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute("/sales"));
                return;
            }

            if (!HasSalesAccess(user.Role))
            {
                AccessLoading.IsVisible = false;
                SetHeading("Access restricted", $"You are signed in as {user.Role}, but Quick sales is limited to staff and administrators.");
                Workspace.Children.Add(CreateActionButton("Open my account", async () =>
                    await PageLayout.NavigateToAsync("/account"), outline: true));
                return;
            }

            AccessLoading.IsVisible = false;
            SetHeading(string.Empty, string.Empty);
            BuildQuickSalesWorkspace();
            await LoadCatalogAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            ClearWorkspace();
            var isForbidden = exception is HttpRequestException { StatusCode: HttpStatusCode.Forbidden };
            var isUnauthorized = exception is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized };
            SetHeading(
                isForbidden ? "Access denied" : "Quick sales unavailable",
                GetSignInFailureMessage(exception));
            if (isUnauthorized)
            {
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute("/sales"));
            }
            else if (isForbidden)
                Workspace.Children.Add(CreateActionButton("Open my account", async () =>
                    await PageLayout.NavigateToAsync("/account"), outline: true));
            else
                Workspace.Children.Add(CreateActionButton("Retry", async () =>
                {
                    CommerceSessionState.ResetFailedSessionCheck();
                    await RunInitialLoadAsync(RenderAsync);
                }, outline: true));
        }
        finally
        {
            AccessLoading.IsVisible = false;
        }
    }

    private void ClearWorkspace()
    {
        foreach (var child in Workspace.Children.ToArray())
            Workspace.Children.Remove(child);
    }

    private void ShowSignInPrompt()
    {
        SalesTabTriggerScroll.IsVisible = false;
        SalesTabTriggers.IsVisible = false;
        MultiSalesHost.IsVisible = false;
        _multiSalesTab?.SetEmbeddedActive(false);
        SalesScroll.IsVisible = false;
        SignInRequiredPrompt.IsVisible = true;
    }

    private void OnSignInRequiredClicked(object? sender, EventArgs args)
    {
        _ = PageLayout.NavigateToAsync(CreateAccountSignInRoute("/sales"));
    }

    private void OnCurrentUserChanged()
    {
        if (CommerceSessionState.CurrentUser is null)
            return;

        Dispatcher.Dispatch(() =>
        {
            if (SignInRequiredPrompt.IsVisible || AccessLoading.IsVisible)
                _ = RefreshAfterSignInAsync();
        });
    }

    private async Task RefreshAfterSignInAsync()
    {
        _refreshAfterSignInRequested = true;
        if (_isRefreshingAfterSignIn)
            return;

        _isRefreshingAfterSignIn = true;
        try
        {
            while (_refreshAfterSignInRequested)
            {
                _refreshAfterSignInRequested = false;
                await RunInitialLoadAsync(RenderAsync, force: true);
            }
        }
        finally
        {
            _isRefreshingAfterSignIn = false;
        }
    }

    private static bool HasSalesAccess(string role) =>
        string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
        || string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase);

    private static string GetSignInFailureMessage(Exception exception) =>
        exception switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } =>
                "You are not signed in or your session expired. Sign in with a staff or administrator account.",
            HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
                "You are signed in, but this account is not authorized to use Quick sales. Contact an administrator.",
            JsonException =>
                "We couldn't verify your sign-in because the session service returned invalid data. Check your connection and try again.",
            TaskCanceledException =>
                "We couldn't verify your sign-in because the service timed out. Check your connection and try again.",
            HttpRequestException =>
                "We couldn't verify your sign-in because the service is unreachable. Check your connection and try again.",
            _ =>
                "We couldn't verify your sign-in status. Please try again.",
        };

    private static string GetSalesOperationFailureMessage(Exception exception, string operation) =>
        exception switch
        {
            HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } =>
                $"Your session expired. Sign in again to {operation}.",
            HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
                $"You are signed in, but your account isn't authorized to {operation}. Contact an administrator.",
            JsonException =>
                $"The server returned invalid data while trying to {operation}. Please retry.",
            TaskCanceledException =>
                $"The request to {operation} timed out. Check your connection and retry.",
            HttpRequestException =>
                $"Unable to connect to the service to {operation}. Check your network and retry.",
            _ =>
                $"Unable to {operation}. Please try again.",
        };
}
