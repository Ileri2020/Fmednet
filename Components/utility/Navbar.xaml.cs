namespace EEE.Components.Utility;

using EEE.Components.UI;

public partial class Navbar : ContentView
{
    public static readonly BindableProperty BrandContentProperty =
        BindableProperty.Create(nameof(BrandContent), typeof(View), typeof(Navbar));
    public static readonly BindableProperty SideNavigationProperty =
        BindableProperty.Create(nameof(SideNavigation), typeof(View), typeof(Navbar));
    public static readonly BindableProperty NavigationContentProperty =
        BindableProperty.Create(nameof(NavigationContent), typeof(View), typeof(Navbar));
    public static readonly BindableProperty SearchContentProperty =
        BindableProperty.Create(nameof(SearchContent), typeof(View), typeof(Navbar));
    public static readonly BindableProperty ActionsContentProperty =
        BindableProperty.Create(nameof(ActionsContent), typeof(View), typeof(Navbar));
    public static readonly BindableProperty BannerContentProperty =
        BindableProperty.Create(nameof(BannerContent), typeof(View), typeof(Navbar));
    public static readonly BindableProperty IsCompactProperty =
        BindableProperty.Create(nameof(IsCompact), typeof(bool), typeof(Navbar), false,
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is Navbar navbar)
                {
                    navbar.OnPropertyChanged(nameof(IsDesktop));
                    navbar.PlaceSearchContent();
                    navbar.UpdateResponsivePadding();
                }
            });
    public static readonly BindableProperty IsSearchVisibleProperty =
        BindableProperty.Create(nameof(IsSearchVisible), typeof(bool), typeof(Navbar), true);

    public Navbar()
    {
        InitializeComponent();
        UpdateResponsivePadding();
    }

    public View? BrandContent { get => (View?)GetValue(BrandContentProperty); set => SetValue(BrandContentProperty, value); }
    public View? SideNavigation { get => (View?)GetValue(SideNavigationProperty); set => SetValue(SideNavigationProperty, value); }
    public View? NavigationContent { get => (View?)GetValue(NavigationContentProperty); set => SetValue(NavigationContentProperty, value); }
    public View? SearchContent { get => (View?)GetValue(SearchContentProperty); set => SetValue(SearchContentProperty, value); }
    public View? ActionsContent { get => (View?)GetValue(ActionsContentProperty); set => SetValue(ActionsContentProperty, value); }
    public View? BannerContent { get => (View?)GetValue(BannerContentProperty); set => SetValue(BannerContentProperty, value); }
    public bool IsCompact { get => (bool)GetValue(IsCompactProperty); set => SetValue(IsCompactProperty, value); }
    public bool IsSearchVisible { get => (bool)GetValue(IsSearchVisibleProperty); set => SetValue(IsSearchVisibleProperty, value); }
    public bool IsDesktop => !IsCompact;

    private void PlaceSearchContent()
    {
        if (SearchPresenter is null)
            return;
        Grid.SetRow(SearchPresenter, IsCompact ? 1 : 0);
        Grid.SetColumn(SearchPresenter, IsCompact ? 0 : 1);
        Grid.SetColumnSpan(SearchPresenter, IsCompact ? 5 : 1);
        SearchPresenter.Margin = IsCompact
            ? new Thickness(TailwindScale.Space(4), 0, TailwindScale.Space(4), TailwindScale.Space(2.5))
            : new Thickness(TailwindScale.Space(2), 0);
    }

    private void UpdateResponsivePadding()
    {
        if (HeaderStack is null || HeaderGrid is null)
            return;

        var headerPadding = TailwindScale.Space(4);
        HeaderStack.Padding = new Thickness(0);
        HeaderGrid.Padding = new Thickness(
            TailwindScale.Space(4),
            headerPadding,
            TailwindScale.Space(4),
            headerPadding);
    }
}
