using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text;
using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class MultiSalesPage
{

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        _path = GetQueryValue(query, "path") ?? string.Empty;
        _editId = GetQueryValue(query, "edit");
        _saleId = GetQueryValue(query, "id");
        _queryFrom = GetQueryValue(query, "from");
        _queryTo = GetQueryValue(query, "to");
        if (DateTime.TryParse(GetQueryValue(query, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            _selectedDate = date.Date;
        RefreshInitialLoadForRouteChange(RenderAsync);
    }

    internal void ConfigureEmbeddedNavigation(Func<string, Task> navigate) =>
        _embeddedNavigation = navigate;

    internal void SetEmbeddedActive(bool isActive) =>
        SetRouteActive(isActive);

    private Task NavigateWithinSalesAsync(string path) =>
        _embeddedNavigation is not null
            && (path.StartsWith("/sales", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/multisales", StringComparison.OrdinalIgnoreCase))
            ? _embeddedNavigation(path)
            : PageLayout.NavigateToAsync(path);

    private async Task RenderAsync()
    {
        var version = ++_renderVersion;
        Workspace.IsVisible = false;
        AccessLoading.IsVisible = true;
        AddHeading(GetPageTitle(), "Track daily and range-based sales.");
        AddNavigation();
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (version != _renderVersion) return;
            Workspace.Children.Clear();
            Workspace.IsVisible = true;
            if (user is null)
            {
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(GetReturnRoute()));
                return;
            }
            if (!HasSalesAccess(user.Role))
            {
                AddHeading("Access restricted", $"You are signed in as {user.Role}, but Multisales is limited to staff and administrators.");
                WorkspaceNavigation.IsVisible = false;
                Workspace.Children.Add(CreateButton("Open my account", async () => await PageLayout.NavigateToAsync("/account")));
                return;
            }
            if (!string.IsNullOrWhiteSpace(_editId) && !string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase))
            {
                AddHeading("Multisales", "Only administrators can edit saved multisales.");
                WorkspaceNavigation.IsVisible = true;
                AddNavigation();
                return;
            }

            WorkspaceNavigation.IsVisible = true;
            AddHeading(GetPageTitle(), "Track daily and range-based sales.");
            AddNavigation();
            if (string.Equals(_path, "daily", StringComparison.OrdinalIgnoreCase))
                await RenderHistoryAsync("daily");
            else if (string.Equals(_path, "unstocked", StringComparison.OrdinalIgnoreCase))
                await RenderUnstockedAsync();
            else if (_path.StartsWith("view/", StringComparison.OrdinalIgnoreCase))
                await RenderSaleDetailAsync(_path["view/".Length..]);
            else if (!string.IsNullOrWhiteSpace(_saleId))
                await RenderSaleDetailAsync(_saleId);
            else if (IsRangePath(_path))
                await RenderHistoryAsync("range");
            else
                await RenderSaleFormAsync(_editId);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            if (version != _renderVersion) return;
            Workspace.Children.Clear();
            Workspace.IsVisible = true;
            WorkspaceNavigation.IsVisible = true;
            var isForbidden = exception is HttpRequestException { StatusCode: HttpStatusCode.Forbidden };
            var isUnauthorized = exception is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized };
            AddHeading(
                isForbidden ? "Access denied" : "Unable to load sales",
                GetSignInFailureMessage(exception));
            if (isUnauthorized)
            {
                MarkInitialLoadStale();
                await PageLayout.NavigateToAsync(CreateAccountSignInRoute(GetReturnRoute()));
            }
            else if (isForbidden)
                Workspace.Children.Add(CreateButton("Open my account", async () => await PageLayout.NavigateToAsync("/account")));
            else
                Workspace.Children.Add(CreateButton("Retry", async () =>
                {
                    CommerceSessionState.ResetFailedSessionCheck();
                    await RunInitialLoadAsync(RenderAsync);
                }));
            AddNavigation();
        }
        finally
        {
            if (version == _renderVersion) AccessLoading.IsVisible = false;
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
                "You are signed in, but this account is not authorized to use Multisales. Contact an administrator.",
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

    private string GetPageTitle() =>
        _path.Equals("unstocked", StringComparison.OrdinalIgnoreCase) ? "Unstocked sales"
        : _path.Equals("daily", StringComparison.OrdinalIgnoreCase) ? "Daily sales"
        : _path.StartsWith("view/", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(_saleId) ? "Sale details"
        : IsRangePath(_path) ? "Sales history"
        : string.IsNullOrWhiteSpace(_editId) ? "Multisales" : "Edit multisale";

    private string GetReturnRoute()
    {
        var route = _embeddedNavigation is null ? "/multisales" : "/sales";
        var query = new List<string>();
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                query.Add($"{name}={Uri.EscapeDataString(value)}");
        }

        Add("path", _path);
        Add("edit", _editId);
        Add("id", _saleId);
        Add("from", _queryFrom);
        Add("to", _queryTo);
        Add("date", _selectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return query.Count == 0 ? route : $"{route}?{string.Join("&", query)}";
    }

    private void AddNavigation()
    {
        if (_embeddedNavigation is not null)
        {
            WorkspaceNavigation.IsVisible = false;
            return;
        }
        if (WorkspaceNavigation.Content is not null) return;
        var links = new HorizontalStackLayout { Spacing = TailwindScale.Space(2) };
        AddNavigationButton(links, "Quick sales", async () => await NavigateWithinSalesAsync("/sales"));
        AddNavigationButton(links, "Multisales", () => Task.CompletedTask, selected: true);
        AddNavigationButton(links, "Today's sales", async () => await NavigateWithinSalesAsync($"/multisales/daily?date={DateTime.Today:yyyy-MM-dd}"));
        AddNavigationButton(links, "View sales", async () => await NavigateWithinSalesAsync("/multisales/all"));
        AddNavigationButton(links, "Unstocked", async () => await NavigateWithinSalesAsync("/multisales/unstocked"));
        WorkspaceNavigation.Content = new ScrollView
        {
            Orientation = ScrollOrientation.Horizontal,
            Content = links,
            HeightRequest = TailwindScale.Space(11),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never
        };
    }
}
