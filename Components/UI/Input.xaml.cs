namespace EEE.Components.UI;

public partial class Input : ContentView
{
    public static readonly BindableProperty ClassesProperty = BindableProperty.Create(nameof(Classes), typeof(string), typeof(Input), string.Empty, propertyChanged: OnClassesChanged);
    public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(Input), string.Empty, BindingMode.TwoWay);
    public static readonly BindableProperty PlaceholderProperty = BindableProperty.Create(nameof(Placeholder), typeof(string), typeof(Input), string.Empty);
    public static readonly BindableProperty KeyboardProperty = BindableProperty.Create(nameof(Keyboard), typeof(Keyboard), typeof(Input), Keyboard.Default);
    public static readonly BindableProperty IsPasswordProperty = BindableProperty.Create(nameof(IsPassword), typeof(bool), typeof(Input), false);
    public static readonly BindableProperty MaxLengthProperty = BindableProperty.Create(nameof(MaxLength), typeof(int), typeof(Input), int.MaxValue);
    public static readonly BindableProperty AllowClearProperty = BindableProperty.Create(nameof(AllowClear), typeof(bool), typeof(Input), false);
    public static readonly BindableProperty ReturnTypeProperty = BindableProperty.Create(nameof(ReturnType), typeof(ReturnType), typeof(Input), ReturnType.Default);
    public static readonly BindableProperty LabelTextProperty = BindableProperty.Create(nameof(LabelText), typeof(string), typeof(Input), string.Empty, propertyChanged: OnMetadataChanged);
    public static readonly BindableProperty HelperTextProperty = BindableProperty.Create(nameof(HelperText), typeof(string), typeof(Input), string.Empty, propertyChanged: OnMetadataChanged);
    public static readonly BindableProperty ErrorTextProperty = BindableProperty.Create(nameof(ErrorText), typeof(string), typeof(Input), string.Empty, propertyChanged: OnMetadataChanged);
    public static readonly BindableProperty IsInvalidProperty = BindableProperty.Create(nameof(IsInvalid), typeof(bool), typeof(Input), false, propertyChanged: OnMetadataChanged);
    public static readonly BindableProperty IsRequiredProperty = BindableProperty.Create(nameof(IsRequired), typeof(bool), typeof(Input), false, propertyChanged: OnMetadataChanged);
    public static readonly BindableProperty FieldStyleProperty = BindableProperty.Create(nameof(FieldStyle), typeof(Style), typeof(Input));

    public Input() => InitializeComponent();

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    /// <summary>Tailwind-style utility classes forwarded to the input container and native field.</summary>
    public string Classes { get => (string)GetValue(ClassesProperty); set => SetValue(ClassesProperty, value); }
    public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public Keyboard Keyboard { get => (Keyboard)GetValue(KeyboardProperty); set => SetValue(KeyboardProperty, value); }
    public bool IsPassword { get => (bool)GetValue(IsPasswordProperty); set => SetValue(IsPasswordProperty, value); }
    public int MaxLength { get => (int)GetValue(MaxLengthProperty); set => SetValue(MaxLengthProperty, value); }
    public bool AllowClear { get => (bool)GetValue(AllowClearProperty); set => SetValue(AllowClearProperty, value); }
    public ReturnType ReturnType { get => (ReturnType)GetValue(ReturnTypeProperty); set => SetValue(ReturnTypeProperty, value); }
    public string LabelText { get => (string)GetValue(LabelTextProperty); set => SetValue(LabelTextProperty, value); }
    public string HelperText { get => (string)GetValue(HelperTextProperty); set => SetValue(HelperTextProperty, value); }
    public string ErrorText { get => (string)GetValue(ErrorTextProperty); set => SetValue(ErrorTextProperty, value); }
    public bool IsInvalid { get => (bool)GetValue(IsInvalidProperty); set => SetValue(IsInvalidProperty, value); }
    public bool IsRequired { get => (bool)GetValue(IsRequiredProperty); set => SetValue(IsRequiredProperty, value); }
    /// <summary>Optional native Uranium TextField style for app-specific visual overrides.</summary>
    public Style? FieldStyle { get => (Style?)GetValue(FieldStyleProperty); set => SetValue(FieldStyleProperty, value); }
    public string DisplayLabel => string.IsNullOrWhiteSpace(LabelText) ? string.Empty : IsRequired ? $"{LabelText} *" : LabelText;
    public bool HasLabel => !string.IsNullOrWhiteSpace(LabelText);
    public bool HasHelper => !string.IsNullOrWhiteSpace(HelperText);
    public bool HasError => IsInvalid && !string.IsNullOrWhiteSpace(ErrorText);

    private static void OnMetadataChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var input = (Input)bindable;
        input.OnPropertyChanged(nameof(DisplayLabel));
        input.OnPropertyChanged(nameof(HasLabel));
        input.OnPropertyChanged(nameof(HasHelper));
        input.OnPropertyChanged(nameof(HasError));
    }

    private static void OnClassesChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var input = (Input)bindable;
        var classes = (string?)newValue ?? string.Empty;
        TailwindStyle.SetClasses(input, classes);
        if (input.InputLayout is not null) TailwindStyle.SetClasses(input.InputLayout, classes);
        if (input.NativeInput is not null) TailwindStyle.SetClasses(input.NativeInput, classes);
    }
}
