namespace EEE.Components.Forms;

using EEE.Components.Utility;

public partial class FeaturedProductsForm : ContentView
{
    public static readonly BindableProperty CommonMedicationsProperty =
        BindableProperty.Create(nameof(CommonMedications), typeof(CommonMedications), typeof(FeaturedProductsForm));
    public static readonly BindableProperty IsOpenProperty =
        BindableProperty.Create(nameof(IsOpen), typeof(bool), typeof(FeaturedProductsForm), false, BindingMode.TwoWay);

    public FeaturedProductsForm() => InitializeComponent();

    public CommonMedications? CommonMedications
    {
        get => (CommonMedications?)GetValue(CommonMedicationsProperty);
        set => SetValue(CommonMedicationsProperty, value);
    }

    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }
}
