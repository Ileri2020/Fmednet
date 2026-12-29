using System.Windows.Input;
using EEE.Components.UI;

namespace EEE.Components.Utility;

public partial class Hero : ContentView
{
    private static readonly string[] HeroMessages =
    [
        "Order authentic medications online",
        "Consult with expert pharmacists",
        "Track your medical supplies delivery",
        "Access wholesale healthcare products",
        "Read the latest clinical insights",
        "Manage your prescriptions easily",
        "NAFDAC-approved pharmacy products",
        "Professional health support",
        "Direct supply for wholesalers",
        "Verified medical research and news"
    ];
    private IDisposable? _messageRotationRegistration;
    private int _messageIndex;
    private bool? _isCompactLayout;
    private bool _heroImageCanLoad;
    private bool _heroImageActivationQueued;

    public static readonly BindableProperty ApiBaseUrlProperty = BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(Hero), string.Empty);
    public static readonly BindableProperty UserRoleProperty = BindableProperty.Create(nameof(UserRole), typeof(string), typeof(Hero), "visitor");
    public static readonly BindableProperty IsAuthenticatedProperty = BindableProperty.Create(nameof(IsAuthenticated), typeof(bool), typeof(Hero), false);
    public static readonly BindableProperty HeroImageUrlProperty = BindableProperty.Create(nameof(HeroImageUrl), typeof(string), typeof(Hero), "pharmacist.png", propertyChanged: OnHeroImageChanged);
    public static readonly BindableProperty HasHeroImageProperty = BindableProperty.Create(nameof(HasHeroImage), typeof(bool), typeof(Hero), false);
    public static readonly BindableProperty RotatingMessageProperty = BindableProperty.Create(nameof(RotatingMessage), typeof(string), typeof(Hero), HeroMessages[0]);
    public static readonly BindableProperty IsLoginPromptOpenProperty = BindableProperty.Create(nameof(IsLoginPromptOpen), typeof(bool), typeof(Hero), false);

    public Hero()
    {
        InitializeComponent();
        HasHeroImage = !string.IsNullOrWhiteSpace(HeroImageUrl);
        NavigateCommand = new Command<string>(path =>
        {
            if (!string.IsNullOrWhiteSpace(path))
                NavigationRequested?.Invoke(this, path);
        });
        ContactCommand = new Command(() =>
        {
            if (IsAuthenticated)
                NavigationRequested?.Invoke(this, "/contact");
            else
                IsLoginPromptOpen = true;
        });
        HeroSearch.ProductSelected += (_, product) => ProductSelected?.Invoke(this, product);
        HeroSearch.SearchFailed += (_, exception) => SearchFailed?.Invoke(this, exception);
        PrescriptionCommand = new Command(() => PrescriptionRequested?.Invoke(this, EventArgs.Empty));
        SpecialOrderCommand = new Command(() => SpecialOrderRequested?.Invoke(this, EventArgs.Empty));
        CallCommand = new Command(async () =>
        {
            try
            {
                await Launcher.Default.OpenAsync($"tel:{AppEnvironment.SupportPhoneNumber}");
            }
            catch (Exception exception) when (exception is FeatureNotSupportedException or UriFormatException or InvalidOperationException)
            {
                ActionFailed?.Invoke(this, exception);
            }
        });
        Loaded += (_, _) =>
        {
            StartMessageRotation();
            if (_heroImageCanLoad || _heroImageActivationQueued)
                return;
            _heroImageActivationQueued = true;
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(250), () =>
            {
                _heroImageActivationQueued = false;
                if (!IsLoaded)
                    return;
                _heroImageCanLoad = true;
                if (Width > 0)
                    ApplyResponsiveLayout(Width);
            });
        };
        Unloaded += (_, _) => StopMessageRotation();
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public string UserRole { get => (string)GetValue(UserRoleProperty); set => SetValue(UserRoleProperty, value); }
    public bool IsAuthenticated { get => (bool)GetValue(IsAuthenticatedProperty); set => SetValue(IsAuthenticatedProperty, value); }
    public string HeroImageUrl { get => (string)GetValue(HeroImageUrlProperty); set => SetValue(HeroImageUrlProperty, value); }
    public bool HasHeroImage { get => (bool)GetValue(HasHeroImageProperty); private set => SetValue(HasHeroImageProperty, value); }
    public string RotatingMessage { get => (string)GetValue(RotatingMessageProperty); private set => SetValue(RotatingMessageProperty, value); }
    public bool IsLoginPromptOpen { get => (bool)GetValue(IsLoginPromptOpenProperty); set => SetValue(IsLoginPromptOpenProperty, value); }
    public ICommand NavigateCommand { get; }
    public ICommand ContactCommand { get; }
    public ICommand PrescriptionCommand { get; }
    public ICommand SpecialOrderCommand { get; }
    public ICommand CallCommand { get; }
    public event Action<object?, string>? NavigationRequested;
    public event Action<object?, DiscoveryProduct>? ProductSelected;
    public event Action<object?, Exception>? SearchFailed;
    public event EventHandler? PrescriptionRequested;
    public event EventHandler? SpecialOrderRequested;
    public event Action<object?, Exception>? ActionFailed;

    public void ApplyHomeSearchFilters(IEnumerable<DiscoveryCategory> categories, IEnumerable<DiscoveryBrand> brands) =>
        HeroSearch.ApplyHomeFilters(categories, brands);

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
        var isCompact = width < TailwindScale.BreakpointLg;
        UpdateHeroImageVisibility(width);
        if (_isCompactLayout != isCompact)
        {
            _isCompactLayout = isCompact;
            UpdateHeroImageVisibility(width);
            HeroGrid.ColumnDefinitions.Clear();
            HeroGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            HeroGrid.RowDefinitions.Clear();
            if (isCompact)
            {
                HeroGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                HeroGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Grid.SetRow(HeroCopy, 0);
                Grid.SetColumn(HeroCopy, 0);
                Grid.SetColumn(HeroImagePanel, 0);
                Grid.SetRow(HeroImagePanel, 1);
                HeroImagePanel.SetValue(Grid.RowSpanProperty, 1);
            }
            else
            {
                HeroGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                HeroGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Grid.SetRow(HeroCopy, 0);
                Grid.SetColumn(HeroCopy, 0);
                Grid.SetColumn(HeroImagePanel, 1);
                Grid.SetRow(HeroImagePanel, 0);
                HeroImagePanel.SetValue(Grid.RowSpanProperty, 1);
            }
            HeroActions.Columns = isCompact ? 1 : 2;
        }

        var imageSize = isCompact
            ? Math.Clamp(width * 0.72, 240, 360)
            : Math.Clamp((width - 32 - TailwindScale.Space(12)) / 2, 360, 512);
        if (Math.Abs(HeroImagePanel.HeightRequest - imageSize) > 1)
            HeroImagePanel.HeightRequest = imageSize;
        if (Math.Abs(HeroImageBorder.HeightRequest - imageSize) > 1)
            HeroImageBorder.HeightRequest = imageSize;
    }

    private static void OnHeroImageChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var hero = (Hero)bindable;
        hero.HasHeroImage = !string.IsNullOrWhiteSpace((string?)newValue);
        hero.UpdateHeroImageVisibility();
    }

    private void UpdateHeroImageVisibility(double? width = null)
    {
        var visible = _heroImageCanLoad && HasHeroImage && (width ?? Width) >= TailwindScale.BreakpointLg;
        if (HeroImagePanel.IsVisible != visible) HeroImagePanel.IsVisible = visible;
    }

    private void StartMessageRotation()
    {
        if (_messageRotationRegistration is not null)
            return;
        _messageRotationRegistration = AutoplayScheduler.Register(TimeSpan.FromSeconds(3), RotateMessageAsync);
    }

    private void StopMessageRotation()
    {
        _messageRotationRegistration?.Dispose();
        _messageRotationRegistration = null;
    }

    private async Task RotateMessageAsync()
    {
        await RotatingLabel.FadeToAsync(0, 300);
        _messageIndex = (_messageIndex + 1) % HeroMessages.Length;
        RotatingMessage = HeroMessages[_messageIndex];
        await RotatingLabel.FadeToAsync(1, 300);
    }
}
