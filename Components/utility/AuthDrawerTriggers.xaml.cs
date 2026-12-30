using System.Windows.Input;

namespace EEE.Components.Utility;

public partial class AuthDrawerTriggers : ContentView
{
    public static readonly BindableProperty LoginCommandProperty =
        BindableProperty.Create(nameof(LoginCommand), typeof(ICommand), typeof(AuthDrawerTriggers));
    public static readonly BindableProperty SignupCommandProperty =
        BindableProperty.Create(nameof(SignupCommand), typeof(ICommand), typeof(AuthDrawerTriggers));

    public AuthDrawerTriggers()
    {
        InitializeComponent();
    }

    public ICommand? LoginCommand
    {
        get => (ICommand?)GetValue(LoginCommandProperty);
        set => SetValue(LoginCommandProperty, value);
    }

    public ICommand? SignupCommand
    {
        get => (ICommand?)GetValue(SignupCommandProperty);
        set => SetValue(SignupCommandProperty, value);
    }
}
