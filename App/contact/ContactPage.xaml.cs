using EEE.Components.Utility;
using Microsoft.Maui.Layouts;
using TailwindStyle = EEE.Components.UI.TailwindStyle;

namespace EEE.ClientApp.Pages;

public partial class ContactPage : RoutedView
{
    private readonly ContactTopic[] _topics =
    [
        new("Order enquiry", "Check an existing order, payment confirmation, or saved cart.",
            $"Hello {AppEnvironment.Name} team, I have an enquiry about an order."),
        new("Delivery enquiry", "Ask about delivery timing, Lagos dispatch, or nationwide shipping.",
            $"Hello {AppEnvironment.Name} team, I would like to enquire about delivery options and timing."),
        new("Product availability", "Confirm stock availability or ask our team to source an item.",
            $"Hello {AppEnvironment.Name} team, I would like to check product availability."),
        new("Prescription enquiry", "Routed directly to qualified pharmacy personnel for verification and guidance.",
            $"Hello {AppEnvironment.Name} Pharmacist, I have a prescription-related enquiry and need qualified guidance.")
    ];
    private Label? _topicDescription;
    private readonly List<Button> _topicButtons = [];
    private int _selectedTopic;
    private bool _mapSourceInitialized;

    public ContactPage()
    {
        InitializeComponent();
        foreach (var link in AppEnvironment.SocialLinks)
            ContactSocialLinks.Items.Add(link);
        ContactSocialLinks.NavigationRequested += async (_, path) => await PageLayout.NavigateToAsync(path);
        ContactSocialLinks.OpenFailed += async (_, exception) =>
            await DisplayAlertAsync("Link unavailable", exception.Message, "OK");
        ContactMessageForm.EndpointUrl = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/data/notification").ToString();
        ContactMessageForm.EmailTo = AppEnvironment.SupportEmail;
        ContactMessageForm.SubmissionFailed += async (_, exception) =>
            await DisplayAlertAsync("Message could not be sent", exception.Message, "OK");
        ContactAssistanceHost.Content = BuildAssistancePanel();
    }

    protected override void OnRouteActivated()
    {
        if (_mapSourceInitialized)
            return;

        PharmacyMap.Source = new UrlWebViewSource { Url = AppEnvironment.PharmacyMapEmbedUrl };
        _mapSourceInitialized = true;
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        var isMobile = width < EEE.Components.UI.TailwindScale.BreakpointMd;
        PageHeading.HorizontalTextAlignment = isMobile ? TextAlignment.Center : TextAlignment.Start;
        ContactSocialLinks.HorizontalOptions = isMobile ? LayoutOptions.Center : LayoutOptions.Start;
        var mapHeight = isMobile ? 320 : 400;
        PharmacyMapFrame.HeightRequest = mapHeight;
        PharmacyMap.HeightRequest = mapHeight;
    }

    private View BuildAssistancePanel()
    {
        var heading = new VerticalStackLayout
        {
            Spacing = 6,
            HorizontalOptions = LayoutOptions.Center,
            Children =
            {
                CreatePill("✚  Human Pharmacy Support"),
                ThemedLabel("Need Help Choosing the Right Product?", 24, true, "ThemeForegroundLight", "ThemeForegroundDark"),
                ThemedLabel("Contact our pharmacy support team for help with products, orders, and prescriptions.", 14, false,
                    "ThemeMutedForegroundLight", "ThemeMutedForegroundDark")
            }
        };
        var topicButtons = new FlexLayout
        {
            Wrap = FlexWrap.Wrap,
            JustifyContent = FlexJustify.Center,
            AlignItems = FlexAlignItems.Center,
            Margin = new Thickness(0, 16, 0, 0)
        };
        for (var index = 0; index < _topics.Length; index++)
        {
            var topicIndex = index;
            var button = new Button
            {
                Text = _topics[index].Label,
                FontSize = 12,
                Padding = new Thickness(14, 8),
                Margin = new Thickness(4),
                CornerRadius = 6,
                Style = (Style)Application.Current!.Resources[index == _selectedTopic ? "ThemeButtonPrimary" : "ThemeButtonOutline"]
            };
            button.Clicked += (_, _) => SelectTopic(topicIndex);
            _topicButtons.Add(button);
            topicButtons.Children.Add(button);
        }

        _topicDescription = ThemedLabel(_topics[_selectedTopic].Description, 13, false,
            "ThemeMutedForegroundLight", "ThemeMutedForegroundDark");
        _topicDescription.HorizontalTextAlignment = TextAlignment.Center;
        _topicDescription.Margin = new Thickness(0, 4, 0, 14);

        var options = new FlexLayout
        {
            Wrap = FlexWrap.Wrap,
            JustifyContent = FlexJustify.SpaceBetween,
            AlignItems = FlexAlignItems.Stretch
        };
        options.Children.Add(CreateAssistanceOption("WhatsApp", "Chat with us", AppEnvironment.SupportPhoneDisplay, "whatsapp",
            OpenWhatsAppAsync));
        options.Children.Add(CreateAssistanceOption("Call Us", "Speak to support", AppEnvironment.SupportPhoneDisplay, "☎",
            OpenPhoneAsync));
        options.Children.Add(CreateAssistanceOption("Email", "Send an enquiry", AppEnvironment.SupportEmail, "✉",
            OpenEmailAsync));

        var prescription = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            ColumnSpacing = 12,
            Margin = new Thickness(0, 16, 0, 0),
            Padding = 12
        };
        prescription.Add(new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                ThemedLabel("Prescription-related enquiries", 14, true, "ThemeForegroundLight", "ThemeForegroundDark"),
                ThemedLabel("Questions are routed to qualified pharmacy personnel for verification and guidance.", 12, false,
                    "ThemeMutedForegroundLight", "ThemeMutedForegroundDark")
            }
        });
        var actions = new FlexLayout { Wrap = FlexWrap.Wrap, JustifyContent = FlexJustify.End };
        var snapPrescriptionButton = new Button
        {
            Text = "Snap Prescription",
            Style = (Style)Application.Current!.Resources["ThemeButtonAccent"],
            Margin = new Thickness(4)
        };
        snapPrescriptionButton.Clicked += (_, _) => SnapPrescription.RequestOpen();
        actions.Children.Add(snapPrescriptionButton);
        var pharmacistButton = new Button
        {
            Text = "Ask a Pharmacist",
            Style = (Style)Application.Current!.Resources["ThemeButtonPrimary"],
            Margin = new Thickness(4)
        };
        pharmacistButton.Clicked += async (_, _) => await NavigateToPharmacistAsync();
        actions.Children.Add(pharmacistButton);
        prescription.Add(actions, 1);
        var prescriptionCard = CreateSurfaceBorder(prescription, "ThemeBorderLight", "ThemeBorderDark");
        prescriptionCard.Margin = new Thickness(0, 8, 0, 0);
        TailwindStyle.SetClasses(prescriptionCard,
            "rounded-xl border border-accent/25 bg-gradient-to-br from-background/5 via-accent/10 to-accent/25 p-4 shadow-sm shadow-accent/20");

        var content = new VerticalStackLayout
        {
            Spacing = 8,
            Padding = 20,
            Children = { heading, topicButtons, _topicDescription, options, prescriptionCard }
        };
        var panel = CreateSurfaceBorder(content, "ThemeAccentLight", "ThemeAccentDark");
        panel.StrokeThickness = 1;
        panel.Padding = 0;
        TailwindStyle.SetClasses(panel,
            "rounded-2xl border border-accent/30 bg-gradient-to-br from-background/5 via-accent/15 to-accent/35 p-5 md:p-8 shadow-md shadow-accent/40");
        return panel;
    }

    private void SelectTopic(int index)
    {
        _selectedTopic = index;
        if (_topicDescription is not null)
            _topicDescription.Text = _topics[index].Description;
        for (var buttonIndex = 0; buttonIndex < _topicButtons.Count; buttonIndex++)
        {
            _topicButtons[buttonIndex].Style = (Style)Application.Current!.Resources[
                buttonIndex == index ? "ThemeButtonPrimary" : "ThemeButtonOutline"];
        }
    }

    private Border CreateAssistanceOption(string title, string subtitle, string detail, string icon, Func<Task> onTap)
    {
        var iconView = icon == "whatsapp"
            ? (View)new SocialIcon { PathData = SocialIconPaths.WhatsApp, WidthRequest = 22, HeightRequest = 22 }
            : ThemedLabel(icon, 21, false, "ThemePrimaryLight", "ThemePrimaryDark");
        var iconContainer = new Border
        {
            WidthRequest = 44,
            HeightRequest = 44,
            Padding = 8,
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            BackgroundColor = (Color)Application.Current!.Resources["ThemePrimaryTintLight"],
            Content = iconView
        };
        SetThemeColor(iconContainer, Border.BackgroundColorProperty, "ThemePrimaryTintLight", "ThemePrimaryTintDark");
        var details = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)],
            RowDefinitions = [new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto)],
            ColumnSpacing = 8,
            RowSpacing = 8,
            Margin = new Thickness(0, 16, 0, 0),
            Padding = new Thickness(0, 10, 0, 0)
        };
        details.Add(ThemedLabel(detail, 12, true, "ThemePrimaryLight", "ThemePrimaryDark"), 0);
        details.Add(ThemedLabel("→", 16, true, "ThemePrimaryLight", "ThemePrimaryDark"), 1);
        var divider = new BoxView
        {
            HeightRequest = 1,
            Margin = new Thickness(0, 0, 0, 3)
        };
        SetThemeColor(divider, BoxView.ColorProperty, "ThemeBorderLight", "ThemeBorderDark");
        details.Add(divider, 0, 1);
        Grid.SetColumnSpan(divider, 2);

        var body = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                new HorizontalStackLayout
                {
                    Spacing = 12,
                    Children =
                    {
                        iconContainer,
                        new VerticalStackLayout
                        {
                            Spacing = 2,
                            VerticalOptions = LayoutOptions.Center,
                            Children =
                            {
                                ThemedLabel(title, 16, true, "ThemeForegroundLight", "ThemeForegroundDark"),
                                ThemedLabel(subtitle, 13, false, "ThemeMutedForegroundLight", "ThemeMutedForegroundDark")
                            }
                        }
                    }
                },
                details
            }
        };
        var card = CreateSurfaceBorder(body, "ThemeAccentLight", "ThemeAccentDark");
        card.WidthRequest = 300;
        card.Margin = new Thickness(4);
        card.Padding = 16;
        TailwindStyle.SetClasses(card,
            "rounded-2xl border border-accent/30 bg-gradient-to-br from-background/5 via-accent/15 to-accent/30 p-5 shadow-md shadow-accent/35");
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await onTap();
        card.GestureRecognizers.Add(tap);
        return card;
    }

    private static Border CreatePill(string text)
    {
        var label = ThemedLabel(text, 12, true, "ThemePrimaryLight", "ThemePrimaryDark");
        var pill = new Border
        {
            Padding = new Thickness(12, 6),
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
            Content = label,
            HorizontalOptions = LayoutOptions.Center
        };
        SetThemeColor(pill, Border.BackgroundColorProperty, "ThemeSurfaceLight", "ThemeSurfaceDark");
        SetThemeStroke(pill, "ThemeBorderLight", "ThemeBorderDark");
        return pill;
    }

    private static Border CreateSurfaceBorder(View content, string lightStrokeKey, string darkStrokeKey)
    {
        var border = new Border
        {
            Content = content,
            StrokeThickness = 1,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 }
        };
        SetThemeColor(border, Border.BackgroundColorProperty, "ThemeSurfaceLight", "ThemeSurfaceDark");
        SetThemeStroke(border, lightStrokeKey, darkStrokeKey);
        return border;
    }

    private static void SetThemeStroke(Border border, string lightKey, string darkKey)
    {
        var stroke = new SolidColorBrush();
        stroke.SetAppThemeColor(SolidColorBrush.ColorProperty,
            (Color)Application.Current!.Resources[lightKey],
            (Color)Application.Current.Resources[darkKey]);
        border.Stroke = stroke;
    }

    private static void SetThemeColor(BindableObject target, BindableProperty property, string lightKey, string darkKey) =>
        target.SetAppThemeColor(property,
            (Color)Application.Current!.Resources[lightKey],
            (Color)Application.Current.Resources[darkKey]);

    private static Label ThemedLabel(string text, double size, bool bold, string lightKey, string darkKey)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None
        };
        SetThemeColor(label, Label.TextColorProperty, lightKey, darkKey);
        return label;
    }

    private Task OpenWhatsAppAsync()
    {
        var message = Uri.EscapeDataString(_topics[_selectedTopic].Prefill);
        return OpenUriAsync($"https://wa.me/{AppEnvironment.WhatsAppNumber}?text={message}");
    }

    private Task OpenPhoneAsync() => OpenUriAsync($"tel:{AppEnvironment.SupportPhoneNumber}");

    private Task OpenEmailAsync()
    {
        var subject = Uri.EscapeDataString($"{AppEnvironment.Name} — {_topics[_selectedTopic].Label}");
        var body = Uri.EscapeDataString(_topics[_selectedTopic].Prefill);
        return OpenUriAsync($"mailto:{AppEnvironment.SupportEmail}?subject={subject}&body={body}");
    }

    private async Task OpenUriAsync(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            throw new InvalidOperationException("The contact link is invalid.");
        try
        {
            await Launcher.Default.OpenAsync(uri);
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or UriFormatException or InvalidOperationException)
        {
            await DisplayAlertAsync("Link unavailable", exception.Message, "OK");
        }
    }

    private async Task NavigateToPharmacistAsync() =>
        await PageLayout.NavigateToAsync("/pharmacist");

    private void OnOpenPharmacistChat(object? sender, TappedEventArgs args) =>
        _ = NavigateToPharmacistAsync();

    private async void OnFloatingWhatsApp(object? sender, TappedEventArgs args) =>
        await OpenWhatsAppAsync();

    private async void OnOpenMap(object? sender, EventArgs args) =>
        await OpenUriAsync(AppEnvironment.PharmacyMapUrl);

    private sealed record ContactTopic(string Label, string Description, string Prefill);
}
