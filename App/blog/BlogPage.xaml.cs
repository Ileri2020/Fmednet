using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class BlogPage : RoutedView
{
    private static readonly string[] Categories = ["General", "Pharmaceutical", "Wellness", "Research", "News"];
    private bool? _isCompactBlogLayout;

    public BlogPage()
    {
        InitializeComponent();
        foreach (var category in Categories)
        {
            var button = new Button
            {
                Text = category,
                Padding = new Thickness(TailwindScale.Space(3), TailwindScale.Space(2)),
                CornerRadius = (int)Math.Round(TailwindScale.Space(6)),
                FontSize = TailwindScale.ResourceNumber("TWTextSm", 14),
                MinimumHeightRequest = TailwindScale.Space(11),
                HorizontalOptions = LayoutOptions.Fill,
                Style = Application.Current?.Resources["ThemeButtonOutline"] as Style
            };
            button.Clicked += (_, _) =>
            {
                PostList.Category = category;
                foreach (var child in CategoryButtons.Children.Concat(CompactCategoryButtons.Children))
                {
                    if (child is Button categoryButton)
                    {
                        categoryButton.BackgroundColor = Colors.Transparent;
                        categoryButton.TextColor = ThemeColor("ThemePrimaryLight", "ThemePrimaryDark", Colors.Blue);
                    }
                }
                button.BackgroundColor = ThemeColor("ThemePrimaryLight", "ThemePrimaryDark", Colors.Blue);
                button.TextColor = ThemeColor("ThemePrimaryForegroundLight", "ThemePrimaryForegroundDark", Colors.White);
            };
            button.Margin = new Thickness(0, 4);
            CategoryButtons.Children.Add(button);
        }
        if (CategoryButtons.Children.FirstOrDefault() is Button generalButton)
        {
            generalButton.BackgroundColor = ThemeColor("ThemePrimaryLight", "ThemePrimaryDark", Colors.Blue);
            generalButton.TextColor = ThemeColor("ThemePrimaryForegroundLight", "ThemePrimaryForegroundDark", Colors.White);
        }

        PostPublisher.ApiBaseUrl = PageLayout.ApiBaseUrl;
        PostList.ApiBaseUrl = PageLayout.ApiBaseUrl;
        PostPublisher.PostCreated += (_, _) => PostList.RefreshCommand.Execute(null);
        PostPublisher.PublishFailed += async (_, exception) =>
            await DisplayAlertAsync("Post could not be published", exception.Message, "OK");
        PostList.RequestFailed += async (_, exception) =>
            await DisplayAlertAsync("Posts unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(LoadIdentityAsync);
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0)
            return;

        var isCompact = width < TailwindScale.BreakpointLg;
        if (_isCompactBlogLayout == isCompact)
            return;

        _isCompactBlogLayout = isCompact;
        CategoryScroller.Orientation = isCompact ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical;
        CategoryScroller.HeightRequest = isCompact ? 56 : 260;
        if (isCompact)
        {
            foreach (var button in CategoryButtons.Children.OfType<Button>().ToArray())
            {
                CategoryButtons.Children.Remove(button);
                CompactCategoryButtons.Children.Add(button);
            }
        }
        else
        {
            foreach (var button in CompactCategoryButtons.Children.OfType<Button>().ToArray())
            {
                CompactCategoryButtons.Children.Remove(button);
                CategoryButtons.Children.Add(button);
            }
        }
        var activeCategoryButtons = isCompact ? CompactCategoryButtons.Children : CategoryButtons.Children;
        foreach (var button in activeCategoryButtons.OfType<Button>())
        {
            button.HorizontalOptions = isCompact ? LayoutOptions.Start : LayoutOptions.Fill;
            button.MinimumWidthRequest = isCompact ? 120 : -1;
        }
        CategoryButtons.IsVisible = !isCompact;
        CompactCategoryButtons.IsVisible = isCompact;
    }

    private static Color ThemeColor(string lightKey, string darkKey, Color fallback)
    {
        var dark = Application.Current is { } app
            && (app.UserAppTheme == AppTheme.Dark
                || (app.UserAppTheme == AppTheme.Unspecified && app.RequestedTheme == AppTheme.Dark));
        if (Application.Current is { } current
            && current.Resources.TryGetValue(dark ? darkKey : lightKey, out var value)
            && value is Color color)
            return color;
        return fallback;
    }

    private async Task LoadIdentityAsync()
    {
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            var isAdmin = string.Equals(user?.Role, "admin", StringComparison.OrdinalIgnoreCase);
            PostList.UserId = user?.Id ?? string.Empty;
            PostList.IsAdmin = isAdmin;
            PostPublisher.AuthorId = user?.Id ?? string.Empty;
            PostPublisher.IsAdmin = isAdmin;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or TaskCanceledException)
        {
            await DisplayAlertAsync("Account status unavailable", exception.Message, "OK");
        }
    }
}
