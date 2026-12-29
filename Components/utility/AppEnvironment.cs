namespace EEE.Components.Utility;

public static class AppEnvironment
{
    public const string Name = "FutureMed Pharmacy";
#if ANDROID_NORMAL_APP
    public const bool IsNormalAndroidBuild = true;
#else
    public const bool IsNormalAndroidBuild = false;
#endif
    public const string CompanyName = "FutureMed Pharmacy LTD";
    public const string LegalCompanyName = "FutureMed Pharmacy LTD";
    public const string FormerBusinessName = "Feature Stack Pharmacy";
    public const string CompanyDescription = "Professional care, honest advice, and genuine products at fair prices.";
    public const string ContactDescription = "Visit our Awoyaya pharmacy, call or WhatsApp our team, or email us for friendly, professional pharmacy support.";
    public const string PreferredSocialHandle = "@futuremedpharmacy";
    public const string Tagline = "Your neighbourhood pharmacy";
    public const string Country = "Nigeria";
    public static string NamePrimary => Name[..Name.IndexOf("Med", StringComparison.Ordinal)];
    public static string NameSecondary => "Med";
    public static string NameSuffix => Name[Name.IndexOf(' ')..];

    public const string Domain = "futuremed-rouge.vercel.app";
    public const string DisplayDomain = "www." + Domain;
    public const string Origin = "https://" + Domain;
    public const string Url = Origin + "/";
    public const string ApiBaseUrl = Url;
    public const string SupportEmail = "futuremedpharmacy@gmail.com";
    public const string SupportEmailUri = "mailto:" + SupportEmail;
    public const string SupportPhoneDisplay = "0806 957 6788";
    public const string SupportPhoneNumber = "+2348069576788";
    public const string SecondarySupportPhoneDisplay = "0912 291 2923";
    public const string SecondarySupportPhoneNumber = "+2349122912923";
    public const string SecondaryWhatsAppNumber = "2349122912923";
    public const string SecondaryWhatsAppUrl = "https://wa.me/" + SecondaryWhatsAppNumber;
    public const string PharmacyAddress = "122a Hon. Idowu Eletu Street, Awoyaya, Lekki 105101, Lagos";
    public const string PharmacyWeekdayHours = "Monday to Saturday · 8am to 10pm";
    public const string PharmacySundayHours = "Sunday · 2pm to 9pm";
    public static string PharmacyMapUrl => $"https://maps.google.com/?q={Uri.EscapeDataString(PharmacyAddress)}";
    public static string PharmacyMapEmbedUrl => $"https://www.google.com/maps?q={Uri.EscapeDataString(PharmacyAddress)}&output=embed";
    public const string InstagramUrl = "https://www.instagram.com/healthclique_specialties?utm_source=qr";
    public const string LinkedInUrl = "https://www.linkedin.com/in/ololade-adepoju-0501b9284";
    public const string FacebookUrl = "https://www.facebook.com/profile.php?id=100075397718948";
    public const string WhatsAppNumber = "2348069576788";
    public const string WhatsAppLinkUrl = "https://wa.me/" + WhatsAppNumber;
    public const string WhatsAppUrl = "https://wa.me/" + WhatsAppNumber;
    public const string PrivacyUrl = Origin + "/privacy";
    public const string TermsUrl = Origin + "/terms";
    public const string PersonalEmail = "adepojuololade2020@gmail.com";
    public static string PersonalEmailUri => $"mailto:{PersonalEmail}?subject={Uri.EscapeDataString($"Hello from {Name}")}";
    public const string DefaultAvatarUrl = "https://res.cloudinary.com/dc5khnuiu/image/upload/v1752627019/uxokaq0djttd7gsslwj9.png";
    public static string LogoAsset => OperatingSystem.IsWindows()
        ? "futuremed_icon.scale-100.png"
        : "futuremed_icon.png";
    public static string LightLogoAsset => LogoAsset;
    public static string DarkLogoAsset => LogoAsset;
    public static string SymbolLogoAsset => LogoAsset;
    public const string LogoUrl = Origin + "/futuremed-icon.svg";
    public const string SettingsStoragePrefix = "app.settings";
    public const string RegularFontFamily = "OpenSansRegular";
    public const string SemiboldFontFamily = "OpenSansSemibold";
    public const string DefaultFontFamily = RegularFontFamily;
    public const double DefaultTextSize = 14.3;
    public const bool RememberLastLoginByDefault = true;

    public static string NameUpper => Name.ToUpperInvariant();
    public static string NameLower => Name.ToLowerInvariant();
    public static string AppSlug => string.Concat(NameLower.Where(char.IsLetterOrDigit));
    public static string AppKebab => string.Join("-", NameLower.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    public static string StorageDirectoryName => AppSlug;

    public static IReadOnlyList<SocialLink> SocialLinks { get; } = new SocialLink[]
    {
        new() { Name = "LinkedIn", Uri = LinkedInUrl, IconData = SocialIconPaths.LinkedIn },
        new() { Name = "Facebook", Uri = FacebookUrl, IconImage = "contact_facebook_user.webp" },
        new() { Name = "WhatsApp", Uri = WhatsAppLinkUrl, IconImage = "contact_whatsapp_user.webp" },
        new() { Name = "Instagram", Uri = InstagramUrl, IconImage = "contact_instagram_user.webp" },
        new() { Name = "Email", Uri = SupportEmailUri, IconImage = "contact_gmail_user.png" }
    };

    public const bool EnableDesktopDefaultStaffAccount = false;
    public const string DesktopStaffId = "000000000000000000000001";
    public static string DesktopStaffName => $"{Name} Desktop Staff";
    public static string DesktopStaffEmail => $"desktop.staff@{AppSlug}.local";
}
