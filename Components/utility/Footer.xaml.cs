using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Input;

namespace EEE.Components.Utility;

public partial class Footer : ContentView
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static List<DiscoveryCategory>? _categoryCache;
    private bool _hasLoadedCategories;
    private bool? _isMobileFooter;
    public static readonly BindableProperty ApiBaseUrlProperty = BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(Footer), string.Empty, propertyChanged: OnApiBaseUrlChanged);
    public static readonly BindableProperty CurrentPathProperty = BindableProperty.Create(nameof(CurrentPath), typeof(string), typeof(Footer), "/", propertyChanged: OnPathChanged);
    public static readonly BindableProperty SiteNameProperty = BindableProperty.Create(nameof(SiteName), typeof(string), typeof(Footer), AppEnvironment.Name);
    public static readonly BindableProperty TaglineProperty = BindableProperty.Create(nameof(Tagline), typeof(string), typeof(Footer), AppEnvironment.Tagline);
    public static readonly BindableProperty CopyrightTextProperty = BindableProperty.Create(nameof(CopyrightText), typeof(string), typeof(Footer), $"© {DateTime.Now.Year} {AppEnvironment.Name}. All rights reserved.");
    public static readonly BindableProperty ShowFooterProperty = BindableProperty.Create(nameof(ShowFooter), typeof(bool), typeof(Footer), true);
    public static readonly BindableProperty IsAffiliateFormOpenProperty = BindableProperty.Create(nameof(IsAffiliateFormOpen), typeof(bool), typeof(Footer), false);
    public static readonly BindableProperty AffiliateNameProperty = BindableProperty.Create(nameof(AffiliateName), typeof(string), typeof(Footer), string.Empty);
    public static readonly BindableProperty IsLoadingProperty = BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(Footer), false);
    public static readonly BindableProperty HasStatusProperty = BindableProperty.Create(nameof(HasStatus), typeof(bool), typeof(Footer), false);
    public static readonly BindableProperty StatusMessageProperty = BindableProperty.Create(nameof(StatusMessage), typeof(string), typeof(Footer), string.Empty);

    public Footer()
    {
        InitializeComponent();
        Categories = [];
        NavigateCommand = new Command<string>(async path => await NavigateAsync(path));
        CategoryCommand = new Command<DiscoveryCategory>(async category =>
        {
            if (category is not null)
                await NavigateToCategoryAsync(category);
        });
        ToggleAffiliateCommand = new Command(() => IsAffiliateFormOpen = !IsAffiliateFormOpen);
        AffiliateCommand = new Command(async () => await ApplyForAffiliateAsync(), () => !IsLoading);
        Loaded += async (_, _) =>
        {
            if (Width > 0)
                ShowFooter = Width >= EEE.Components.UI.TailwindScale.BreakpointLg;
            Dispatcher.Dispatch(() => { if (IsLoaded && Width > 0) ApplyResponsiveLayout(Width); });
            if (ShowFooter)
                await LoadCategoriesAsync();
        };
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public string CurrentPath { get => (string)GetValue(CurrentPathProperty); set => SetValue(CurrentPathProperty, value); }
    public string SiteName { get => (string)GetValue(SiteNameProperty); set => SetValue(SiteNameProperty, value); }
    public string Tagline { get => (string)GetValue(TaglineProperty); set => SetValue(TaglineProperty, value); }
    public string CopyrightText { get => (string)GetValue(CopyrightTextProperty); set => SetValue(CopyrightTextProperty, value); }
    public bool ShowFooter { get => (bool)GetValue(ShowFooterProperty); private set => SetValue(ShowFooterProperty, value); }
    public bool IsAffiliateFormOpen { get => (bool)GetValue(IsAffiliateFormOpenProperty); private set => SetValue(IsAffiliateFormOpenProperty, value); }
    public string AffiliateName { get => (string)GetValue(AffiliateNameProperty); set => SetValue(AffiliateNameProperty, value); }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); private set => SetValue(IsLoadingProperty, value); }
    public bool HasStatus { get => (bool)GetValue(HasStatusProperty); private set => SetValue(HasStatusProperty, value); }
    public string StatusMessage { get => (string)GetValue(StatusMessageProperty); private set => SetValue(StatusMessageProperty, value); }
    public ObservableCollection<DiscoveryCategory> Categories { get; }
    public ICommand NavigateCommand { get; }
    public ICommand CategoryCommand { get; }
    public ICommand ToggleAffiliateCommand { get; }
    public ICommand AffiliateCommand { get; }
    public event Action<object?, string>? NavigationRequested;
    public event Action<object?, DiscoveryCategory>? CategorySelected;
    public event Action<object?, Exception>? RequestFailed;
    internal Func<string, Task>? NavigationHandler { get; set; }
    internal Func<DiscoveryCategory, Task>? CategoryNavigationHandler { get; set; }

    private bool _responsiveUpdateQueued;
    private double _pendingLayoutWidth;
    private double _lastLayoutWidth = double.NaN;

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || width == _lastLayoutWidth) return;
        _pendingLayoutWidth = width;
        if (_responsiveUpdateQueued) return;
        _responsiveUpdateQueued = true;
        Dispatcher.Dispatch(() =>
        {
            _responsiveUpdateQueued = false;
            if (IsLoaded) ApplyResponsiveLayout(_pendingLayoutWidth);
        });
    }

    private void ApplyResponsiveLayout(double width)
    {
        _lastLayoutWidth = width;
        if (width <= 0)
            return;

        var shouldShowFooter = width >= EEE.Components.UI.TailwindScale.BreakpointLg;
        if (ShowFooter != shouldShowFooter)
            ShowFooter = shouldShowFooter;
        if (shouldShowFooter && !_hasLoadedCategories)
            _ = LoadCategoriesAsync();

        var isMobile = width < EEE.Components.UI.TailwindScale.BreakpointMd;
        if (_isMobileFooter == isMobile)
            return;

        _isMobileFooter = isMobile;
        PagesColumn.IsVisible = !isMobile;
        CategoriesColumn.IsVisible = !isMobile;
        FooterColumns.ColumnDefinitions.Clear();
        for (var index = 0; index < (isMobile ? 2 : 4); index++)
            FooterColumns.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        Grid.SetRow(SupportColumn, 0);
        Grid.SetColumn(SupportColumn, isMobile ? 0 : 2);
        Grid.SetRow(AdvertColumn, 0);
        Grid.SetColumn(AdvertColumn, isMobile ? 1 : 3);
    }

    private static void OnApiBaseUrlChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is Footer footer && footer.IsLoaded && footer.ShowFooter)
            _ = footer.LoadCategoriesAsync(force: true);
    }

    private static void OnPathChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var footer = (Footer)bindable;
        if (footer.Width > 0)
            footer.ShowFooter = footer.Width >= EEE.Components.UI.TailwindScale.BreakpointLg;
    }

    private async Task NavigateAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            if (NavigationHandler is { } navigationHandler)
                await navigationHandler(path);
            NavigationRequested?.Invoke(this, path);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException or UriFormatException or FeatureNotSupportedException)
        {
            SetError(exception);
        }
    }

    private async Task NavigateToCategoryAsync(DiscoveryCategory category)
    {
        try
        {
            if (CategoryNavigationHandler is { } categoryNavigationHandler)
                await categoryNavigationHandler(category);
            CategorySelected?.Invoke(this, category);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or ArgumentException or UriFormatException or FeatureNotSupportedException)
        {
            SetError(exception);
        }
    }

    private async Task LoadCategoriesAsync(bool force = false)
    {
        if (string.IsNullOrWhiteSpace(ApiBaseUrl) || IsLoading || (!force && _hasLoadedCategories))
            return;
        IsLoading = true;
        try
        {
            if (!force && _categoryCache is { } cached)
            {
                Categories.Clear();
                foreach (var category in cached) Categories.Add(category);
                _hasLoadedCategories = true;
                return;
            }
            var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/dbhandler?model=category&limit=5");
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null);
            var categories = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<List<DiscoveryCategory>>(response.Content, JsonOptions)
                ?? throw new JsonException("Footer category API returned an invalid response.");
            Categories.Clear();
            _categoryCache = categories.Take(5).ToList();
            foreach (var category in _categoryCache)
                Categories.Add(category);
            _hasLoadedCategories = true;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetError(exception);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task ApplyForAffiliateAsync()
    {
        if (string.IsNullOrWhiteSpace(AffiliateName) || AffiliateName.Trim().Length < 3)
        {
            SetError(new InvalidOperationException("Enter an affiliate name with at least three characters."));
            return;
        }
        IsLoading = true;
        HasStatus = false;
        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/affiliate");
            using var response = await UtilityApi.SendAsync(HttpMethod.Post, uri, new { name = AffiliateName.Trim() });
            var result = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<AffiliateResponse>(response.Content, JsonOptions)
                ?? throw new JsonException("Affiliate API returned an invalid response.");
            if (!result.Success)
                throw new InvalidOperationException("Affiliate application was not accepted.");
            AffiliateName = string.Empty;
            IsAffiliateFormOpen = false;
            StatusMessage = "Affiliate application submitted.";
            HasStatus = true;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetError(exception);
        }
        finally
        {
            IsLoading = false;
            (AffiliateCommand as Command)?.ChangeCanExecute();
        }
    }

    private void SetError(Exception exception)
    {
        StatusMessage = exception.Message;
        HasStatus = true;
        RequestFailed?.Invoke(this, exception);
    }

    private sealed class AffiliateResponse
    {
        public bool Success { get; set; }
    }
}
