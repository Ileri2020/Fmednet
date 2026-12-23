namespace EEE.Components.Utility;

public partial class SignupPopup : ContentView
{
    public static readonly BindableProperty ApiBaseUrlProperty =
        BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(SignupPopup), string.Empty);
    public static readonly BindableProperty IsOpenProperty =
        BindableProperty.Create(nameof(IsOpen), typeof(bool), typeof(SignupPopup), false, BindingMode.TwoWay,
            propertyChanged: (bindable, _, _) => ((SignupPopup)bindable).OnPropertyChanged(nameof(IsClosed)));
    public static readonly BindableProperty IsDesktopProperty =
        BindableProperty.Create(nameof(IsDesktop), typeof(bool), typeof(SignupPopup), Microsoft.Maui.Devices.DeviceInfo.Current.Idiom == Microsoft.Maui.Devices.DeviceIdiom.Desktop);
    public static readonly BindableProperty IsMobileProperty =
        BindableProperty.Create(nameof(IsMobile), typeof(bool), typeof(SignupPopup), Microsoft.Maui.Devices.DeviceInfo.Current.Idiom != Microsoft.Maui.Devices.DeviceIdiom.Desktop);

    public SignupPopup()
    {
        InitializeComponent();
        DesktopSignup.LoginRequested += OnLoginRequested;
        MobileSignup.LoginRequested += OnLoginRequested;
        DesktopSignup.SignupSucceeded += OnSignupSucceeded;
        MobileSignup.SignupSucceeded += OnSignupSucceeded;
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }
    public bool IsClosed => !IsOpen;
    public bool IsDesktop { get => (bool)GetValue(IsDesktopProperty); set => SetValue(IsDesktopProperty, value); }
    public bool IsMobile { get => (bool)GetValue(IsMobileProperty); set => SetValue(IsMobileProperty, value); }

    public event EventHandler? LoginRequested;
    public event Action<object?, CommerceChatUser>? SignupSucceeded;

    private void OnLoginRequested(object? sender, EventArgs args) =>
        LoginRequested?.Invoke(this, EventArgs.Empty);

    private void OnSignupSucceeded(object? sender, CommerceChatUser user) =>
        SignupSucceeded?.Invoke(this, user);
}
