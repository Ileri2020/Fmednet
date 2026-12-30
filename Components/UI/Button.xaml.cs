using System.Windows.Input;
using EEE.Components.Utility;

namespace EEE.Components.UI;

public enum ButtonVariant
{
    Primary,
    Secondary,
    Outline,
    Ghost,
    Destructive,
    Link
}

public enum ButtonSize { Default, Small, Large, Icon }

public static class ButtonVariants
{
    public const ButtonVariant Primary = ButtonVariant.Primary;
    public const ButtonVariant Secondary = ButtonVariant.Secondary;
    public const ButtonVariant Outline = ButtonVariant.Outline;
    public const ButtonVariant Ghost = ButtonVariant.Ghost;
    public const ButtonVariant Destructive = ButtonVariant.Destructive;
    public const ButtonVariant Link = ButtonVariant.Link;
}

public partial class Button : ContentView
{
    private Color? _unpressedBackgroundColor;
    public static readonly BindableProperty TextProperty =
        BindableProperty.Create(nameof(Text), typeof(string), typeof(Button), string.Empty);
    public static readonly BindableProperty ClassesProperty =
        BindableProperty.Create(nameof(Classes), typeof(string), typeof(Button), string.Empty, propertyChanged: OnClassesChanged);
    public static readonly BindableProperty CommandProperty =
        BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(Button));
    public static readonly BindableProperty CommandParameterProperty =
        BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(Button));
    public static readonly BindableProperty LeadingContentProperty =
        BindableProperty.Create(nameof(LeadingContent), typeof(View), typeof(Button));
    public static readonly BindableProperty TrailingContentProperty =
        BindableProperty.Create(nameof(TrailingContent), typeof(View), typeof(Button));
    public static readonly BindableProperty VariantProperty =
        BindableProperty.Create(nameof(Variant), typeof(ButtonVariant), typeof(Button), ButtonVariant.Primary, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty SizeProperty =
        BindableProperty.Create(nameof(Size), typeof(ButtonSize), typeof(Button), ButtonSize.Default, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty CornerRadiusProperty =
        BindableProperty.Create(nameof(CornerRadius), typeof(double), typeof(Button), 4d, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty ButtonPaddingProperty =
        BindableProperty.Create(nameof(ButtonPadding), typeof(Thickness), typeof(Button), new Thickness(16, 10), propertyChanged: OnVariantChanged);
    public static readonly BindableProperty FontSizeProperty =
        BindableProperty.Create(nameof(FontSize), typeof(double), typeof(Button), 0d, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty FontAttributesProperty =
        BindableProperty.Create(nameof(FontAttributes), typeof(Microsoft.Maui.Controls.FontAttributes), typeof(Button),
            Microsoft.Maui.Controls.FontAttributes.None, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty TextColorProperty =
        BindableProperty.Create(nameof(TextColor), typeof(Color), typeof(Button), null, propertyChanged: OnVariantChanged);
    public static readonly BindableProperty NativeStyleProperty =
        BindableProperty.Create(nameof(NativeStyle), typeof(Style), typeof(Button), propertyChanged: OnVariantChanged);
    public static readonly BindableProperty IsLoadingProperty =
        BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(Button), false, propertyChanged: OnVariantChanged);

    public Button()
    {
        InitializeComponent();
        NativeButton.Clicked += OnNativeButtonClicked;
        NativeButton.Pressed += OnNativeButtonPressed;
        NativeButton.Released += OnNativeButtonReleased;
        ApplyVariant();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    /// <summary>Tailwind-style utility classes applied to the button shell and native button.</summary>
    public string Classes { get => (string)GetValue(ClassesProperty); set => SetValue(ClassesProperty, value); }
    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }
    public View? LeadingContent { get => (View?)GetValue(LeadingContentProperty); set => SetValue(LeadingContentProperty, value); }
    public View? TrailingContent { get => (View?)GetValue(TrailingContentProperty); set => SetValue(TrailingContentProperty, value); }
    public ButtonVariant Variant { get => (ButtonVariant)GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public ButtonSize Size { get => (ButtonSize)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public double CornerRadius { get => (double)GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    public Thickness ButtonPadding { get => (Thickness)GetValue(ButtonPaddingProperty); set => SetValue(ButtonPaddingProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public Microsoft.Maui.Controls.FontAttributes FontAttributes
    {
        get => (Microsoft.Maui.Controls.FontAttributes)GetValue(FontAttributesProperty);
        set => SetValue(FontAttributesProperty, value);
    }
    public Color? TextColor { get => (Color?)GetValue(TextColorProperty); set => SetValue(TextColorProperty, value); }
    /// <summary>Optional native Button style. Define it with BasedOn to extend a ThemeButton* style.</summary>
    public Style? NativeStyle { get => (Style?)GetValue(NativeStyleProperty); set => SetValue(NativeStyleProperty, value); }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public string DisplayText => IsLoading ? "Please wait..." : Text;
    public bool CanClick => IsEnabled && !IsLoading;
    public event EventHandler? Clicked;

    private static void OnVariantChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((Button)bindable).ApplyVariant();

    private static void OnClassesChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var button = (Button)bindable;
        var classes = (string?)newValue ?? string.Empty;
        TailwindStyle.SetClasses(button, classes);
        if (button.NativeButton is not null)
            TailwindStyle.SetClasses(button.NativeButton, GetButtonShellClasses(classes));
        if (button.ButtonTextLabel is not null)
            TailwindStyle.SetClasses(button.ButtonTextLabel, GetTextClasses(classes));
    }

    private static string GetButtonShellClasses(string classes) =>
        string.Join(' ', classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(token =>
            {
                var utility = token[(token.LastIndexOf(':') + 1)..];
                return !utility.StartsWith("font-", StringComparison.Ordinal)
                    && !utility.StartsWith("text-", StringComparison.Ordinal);
            }));

    private static string GetTextClasses(string classes) =>
        string.Join(' ', classes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(token =>
            {
                var utility = token[(token.LastIndexOf(':') + 1)..];
                return utility.StartsWith("font-", StringComparison.Ordinal)
                    || utility.StartsWith("text-", StringComparison.Ordinal);
            }));

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName is nameof(Text) or nameof(IsLoading))
            OnPropertyChanged(nameof(DisplayText));
        if (propertyName == nameof(IsEnabled))
        {
            OnPropertyChanged(nameof(CanClick));
            ApplyVariant();
        }
    }

    private void ApplyVariant()
    {
        if (NativeButton is null)
            return;

        NativeButton.Style = NativeStyle ?? (Style)Application.Current!.Resources[$"ThemeButton{Variant}"];
        NativeButton.BorderWidth = Math.Max(2, NativeButton.BorderWidth);
        if (NativeStyle is null)
        {
            NativeButton.SetAppThemeColor(
                Microsoft.Maui.Controls.Button.BorderColorProperty,
                (Color)Application.Current!.Resources["ThemeAccentLight"],
                (Color)Application.Current.Resources["ThemeAccentDark"]);
        }
        var defaultFontSize = FontSize > 0 ? FontSize : AppSettings.DefaultTextSize;
        var (padding, height, width, fontSize) = Size switch
        {
            ButtonSize.Small => (new Thickness(12, 6), 36d, -1d, Math.Min(defaultFontSize, 14)),
            ButtonSize.Large => (new Thickness(24, 12), 52d, -1d, Math.Max(defaultFontSize, 16)),
            ButtonSize.Icon => (Thickness.Zero, 44d, 44d, Math.Max(defaultFontSize, 18)),
            _ => (ButtonPadding, -1d, -1d, defaultFontSize)
        };
        NativeButton.CornerRadius = Math.Clamp((int)Math.Round(CornerRadius), 4, 6);
        NativeButton.Padding = padding;
        NativeButton.FontSize = fontSize;
        ButtonTextLabel.FontSize = fontSize;
        if (TextColor is { } textColor)
            NativeButton.TextColor = textColor;
        ButtonTextLabel.TextColor = TextColor ?? NativeButton.TextColor;
        NativeButton.HeightRequest = height;
        NativeButton.WidthRequest = width;
        NativeButton.MinimumWidthRequest = 44;
        OnPropertyChanged(nameof(CanClick));
        OnPropertyChanged(nameof(DisplayText));
    }

    private void OnNativeButtonClicked(object? sender, EventArgs args) =>
        Clicked?.Invoke(this, args);

    private void OnNativeButtonPressed(object? sender, EventArgs args)
    {
        _unpressedBackgroundColor = NativeButton.BackgroundColor;
        var background = _unpressedBackgroundColor;
        if (background is { Alpha: 0 })
            background = NativeButton.BorderColor;
        if (background is { } color)
            NativeButton.BackgroundColor = color.WithAlpha(0.8f);
    }

    private void OnNativeButtonReleased(object? sender, EventArgs args)
    {
        if (_unpressedBackgroundColor is { } background)
            NativeButton.BackgroundColor = background;
        _unpressedBackgroundColor = null;
    }

    private void OnLoaded(object? sender, EventArgs args) =>
        AppSettings.Changed += OnAppSettingsChanged;

    private void OnUnloaded(object? sender, EventArgs args) =>
        AppSettings.Changed -= OnAppSettingsChanged;

    private void OnAppSettingsChanged(object? sender, EventArgs args) => ApplyVariant();
}
