namespace EEE.Components.Utility;

public partial class Features : ContentView
{
    public Features()
    {
        InitializeComponent();
        SupportDetails.Text =
            $"{AppEnvironment.PharmacyWeekdayHours}{Environment.NewLine}" +
            $"{AppEnvironment.PharmacySundayHours}{Environment.NewLine}" +
            $"{AppEnvironment.SupportPhoneDisplay} · {AppEnvironment.SecondarySupportPhoneDisplay}{Environment.NewLine}" +
            AppEnvironment.SupportEmail;
    }
}
