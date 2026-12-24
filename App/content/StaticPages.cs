using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;
using TailwindStyle = EEE.Components.UI.TailwindStyle;

namespace EEE.ClientApp.Pages;

public abstract class StaticInfoPage : RoutedView
{
    protected readonly RouteLayout PageLayout;
    private readonly VerticalStackLayout _content;

    protected StaticInfoPage(string title, string path, string intro, params (string Title, string Body)[] sections)
        : this(title, path, intro, false, sections)
    {
    }

    protected StaticInfoPage(string title, string path, string intro, bool responsiveSectionGrid, params (string Title, string Body)[] sections)
    {
        Title = title;
        _content = new VerticalStackLayout
        {
            Padding = 0,
            Spacing = TailwindScale.Space(6),
            HorizontalOptions = LayoutOptions.Center
        };
        TailwindStyle.SetClasses(_content, "w-full max-w-5xl mx-auto px-4 py-12 md:px-8 gap-6");
        _content.Children.Add(new Label
        {
            Text = title,
            FontSize = TailwindScale.Text("3xl"),
            FontAttributes = FontAttributes.Bold,
            TextColor = TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
        });
        _content.Children.Add(new Label
        {
            Text = intro,
            FontSize = TailwindScale.Text("base"),
            TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray)
        });
        var sectionCards = new List<View>();
        foreach (var section in sections)
        {
            sectionCards.Add(new Border
            {
                Padding = TailwindScale.Space(4),
                Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                BackgroundColor = TailwindScale.ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(3) },
                Content = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(2),
                    Children =
                    {
                        new Label
                        {
                            Text = section.Title, FontSize = TailwindScale.Text("lg"), FontAttributes = FontAttributes.Bold,
                            TextColor = TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
                        },
                        new Label
                        {
                            Text = section.Body,
                            TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray)
                        }
                    }
                }
            });
        }
        if (responsiveSectionGrid)
        {
            var sectionGrid = new EEE.Components.UI.TailwindGrid
            {
                Gap = TailwindScale.Space(4),
                RowGap = TailwindScale.Space(4)
            };
            TailwindStyle.SetClasses(sectionGrid, "grid-cols-1 md:grid-cols-2 gap-4");
            foreach (var card in sectionCards)
                sectionGrid.Children.Add(card);
            _content.Children.Add(sectionGrid);
        }
        else
        {
            foreach (var card in sectionCards)
                _content.Children.Add(card);
        }
        PageLayout = new RouteLayout
        {
            CurrentPath = path,
            PageContent = new RouteScrollView { Body = _content }
        };
        Content = PageLayout;
    }

    protected void AddExternalLink(string title, string path)
    {
        var button = new Button
        {
            Text = title,
            FontSize = TailwindScale.Text("sm"),
            Style = Application.Current?.Resources["ThemeButtonOutline"] as Style
        };
        button.Clicked += async (_, _) =>
        {
            var target = path.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? path
                : $"/{path.TrimStart('/')}";
            await PageLayout.NavigateToAsync(target);
        };
        _content.Children.Add(button);
    }

    protected void AddUiSample()
    {
        _content.Children.Add(new EEE.Components.UI.Badge { Text = AppEnvironment.Name });
        _content.Children.Add(new Button { Text = "Continue browsing" });
    }

    protected void AddTermsAgreements(string userId)
    {
        var terms = new EEE.Components.Utility.TermsAgreements
        {
            ApiBaseUrl = PageLayout.ApiBaseUrl,
            UserId = userId
        };
        _content.Children.Add(terms);
    }
}

// AboutPage is now a full rich XAML page — see App/about/AboutPage.xaml

public sealed class HelpPage : StaticInfoPage
{
    public HelpPage() : base("Help and support", "/help",
        $"Find help with orders, prescriptions, delivery, and your {AppEnvironment.Name} account.",
        ("Ordering", "Browse the store, add products to your cart, and complete checkout after signing in and selecting a delivery address."),
        ("Prescriptions", "Prescription-only products require a valid prescription. Use the prescription request options on the home page or contact the pharmacy team."),
        ("Delivery", "Delivery options and fees depend on the delivery address. Check your saved addresses and order details before checkout."),
        ("Account access", "Sign in to review your account, addresses, and saved orders. Contact support if you cannot access your account."),
        ("Need more help?", $"Send a message to the {AppEnvironment.Name} team or start a chat with support."))
    {
        AddExternalLink("Contact support", "contact");
        AddUiSample();
    }
}

public sealed class PrivacyPage : StaticInfoPage
{
    public PrivacyPage() : base("Privacy policy", "/privacy",
        $"{AppEnvironment.LegalCompanyName} is committed to protecting personal data in line with applicable data-protection laws, including the Nigeria Data Protection Act 2023 and, where applicable, the GDPR.",
        ("Information collected", "Information may include contact details, delivery addresses, prescription information, transaction details, device information, and platform usage data."),
        ("How information is used", "Information is used to process orders and prescriptions, coordinate deliveries, communicate with customers, improve services, and meet legal obligations."),
        ("Sharing and retention", "Information may be shared with service providers, healthcare professionals, logistics partners, payment processors, or authorities where necessary. Data is retained only as long as needed for service and legal purposes."),
        ("Security and your choices", $"We use appropriate safeguards, but no system can be guaranteed completely secure. Contact {AppEnvironment.Name} to ask about your personal data or privacy rights."))
    {
        AddExternalLink("View the full privacy policy", AppEnvironment.PrivacyUrl);
        AddExternalLink("Contact privacy support", "contact");
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(async () =>
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (user is not null)
                AddTermsAgreements(user.Id);
        });
    }
}

public sealed class TermsPage : StaticInfoPage
{
    public TermsPage() : base("Terms and conditions", "/terms",
        $"Using {AppEnvironment.Name} means agreeing to use the platform lawfully and provide accurate information. Users must be at least 18 or use the service under the supervision of a guardian.",
        true,
        ("Nature of services", $"{AppEnvironment.LegalCompanyName} facilitates prescription fulfillment, medication sourcing, healthcare product distribution, and delivery coordination. The platform does not replace a healthcare provider."),
        ("Prescriptions and safety", "Prescription-only medicines are dispensed only after a valid prescription is received and validated. Do not misuse or alter prescriptions."),
        ("Orders and payments", "Orders are subject to product availability and regulatory clearance. Prices and estimated delivery timelines may change; payment processing is handled by approved providers."),
        ("Contact", $"Contact {AppEnvironment.Name} for questions about these terms, orders, or account use."))
    {
        AddExternalLink("View the full terms", AppEnvironment.TermsUrl);
        AddExternalLink("Contact support", "contact");
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(async () =>
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (user is not null)
                AddTermsAgreements(user.Id);
        });
    }
}
