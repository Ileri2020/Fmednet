using EEE.Components.Utility;

namespace EEE.ClientApp.Pages;

public partial class AboutPage : RoutedView
{
    public AboutPage()
    {
        InitializeComponent();
    }

    private async void OnMapClicked(object? sender, EventArgs e) =>
        await Launcher.Default.OpenAsync(AppEnvironment.PharmacyMapUrl);

    private async void OnEmailClicked(object? sender, EventArgs e) =>
        await Launcher.Default.OpenAsync(AppEnvironment.SupportEmailUri);

    private async void OnPrimaryPhoneClicked(object? sender, EventArgs e) =>
        await Launcher.Default.OpenAsync($"tel:{AppEnvironment.SupportPhoneNumber}");

    private async void OnSecondaryPhoneClicked(object? sender, EventArgs e) =>
        await Launcher.Default.OpenAsync($"tel:{AppEnvironment.SecondarySupportPhoneNumber}");

    private async void OnPrimaryWhatsAppClicked(object? sender, EventArgs e) =>
        await Launcher.Default.OpenAsync(AppEnvironment.WhatsAppUrl);

    private async void OnSecondaryWhatsAppClicked(object? sender, EventArgs e) =>
        await Launcher.Default.OpenAsync(AppEnvironment.SecondaryWhatsAppUrl);
}
