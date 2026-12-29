using System.Net.Http;
using System.Text.Json;
using EEE.Components.Utility;
using TailwindScale = EEE.Components.UI.TailwindScale;

namespace EEE.ClientApp.Pages;

public partial class StaffPage : RoutedView
{
    private Entry? _name;
    private Entry? _email;
    private Entry? _contact;
    private Label? _status;
    private Label? _created;

    public StaffPage()
    {
        InitializeComponent();
        ManageInitialLoad();
        Loaded += async (_, _) => await RunInitialLoadAsync(RenderAsync);
    }

    private async Task RenderAsync()
    {
        Workspace.Children.Clear();
        Workspace.Children.Add(CreateHeader());
        var loadingShell = new Border
        {
            Padding = TailwindScale.Space(6),
            Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
            BackgroundColor = TailwindScale.ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(6) },
            Content = new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(3),
                Children =
                {
                    new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 24, WidthRequest = 200 },
                    new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
                    new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46 },
                    new EEE.Components.UI.SkeletonPlaceholder { HeightRequest = 46, WidthRequest = 180 }
                }
            }
        };
        Workspace.Children.Add(loadingShell);
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (!string.Equals(user?.Role, "admin", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(user?.Role, "staff", StringComparison.OrdinalIgnoreCase))
            {
                Workspace.Children.Remove(loadingShell);
                Workspace.Children.Add(new Border
                {
                    Padding = TailwindScale.Space(8),
                    Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                    BackgroundColor = TailwindScale.ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(6) },
                    Content = new VerticalStackLayout
                    {
                        HorizontalOptions = LayoutOptions.Center,
                        Spacing = TailwindScale.Space(2),
                        Children =
                        {
                            new Label { Text = "Staff access required", FontSize = TailwindScale.Text("2xl"), FontAttributes = FontAttributes.Bold },
                            new Label { Text = "Only staff and administrators can create customer accounts here.",
                                TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray) }
                        }
                    }
                });
                return;
            }

            Workspace.Children.Remove(loadingShell);
            _name = new Entry { Placeholder = "Customer full name" };
            _email = new Entry { Placeholder = "Email address (optional)", Keyboard = Keyboard.Email };
            _contact = new Entry { Placeholder = "Phone number (optional)", Keyboard = Keyboard.Telephone };
            _status = new Label
            {
                IsVisible = false,
                TextColor = TailwindScale.ThemeColor("ThemeDestructiveLight", "ThemeDestructiveDark", Colors.Red)
            };
            _created = new Label
            {
                IsVisible = false,
                FontAttributes = FontAttributes.Bold,
                TextColor = TailwindScale.ThemeColor("ThemeSuccessLight", "ThemeSuccessDark", Colors.Green)
            };

            var fields = new EEE.Components.UI.TailwindGrid
            {
                Gap = TailwindScale.Space(4),
                RowGap = TailwindScale.Space(4)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(fields, "grid-cols-1 sm:grid-cols-2 gap-4");
            var nameField = CreateField("Full name", _name);
            EEE.Components.UI.TailwindStyle.SetClasses(nameField, "sm:col-span-2");
            fields.Children.Add(nameField);
            fields.Children.Add(CreateField("Email address (optional)", _email));
            fields.Children.Add(CreateField("Phone number (optional)", _contact));

            var actions = new EEE.Components.UI.TailwindFlexLayout
            {
                Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
                Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                Gap = TailwindScale.Space(3)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(actions, "flex-col-reverse sm:flex-row sm:justify-end gap-3");
            actions.Children.Add(CreateButton("Clear form", () =>
            {
                _name.Text = string.Empty;
                _email.Text = string.Empty;
                _contact.Text = string.Empty;
                _status.IsVisible = false;
                _created.IsVisible = false;
                return Task.CompletedTask;
            }, outline: true));
            actions.Children.Add(CreateButton("Create customer account", CreateAccountAsync));

            var formPanel = new Border
            {
                Padding = TailwindScale.Space(6),
                Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                BackgroundColor = TailwindScale.ThemeColor("ThemeCardLight", "ThemeCardDark", Colors.White),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(6) },
                Content = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(5),
                    Children =
                    {
                        new VerticalStackLayout
                        {
                            Spacing = TailwindScale.Space(1),
                            Children =
                            {
                                new Label { Text = "Customer details", FontSize = TailwindScale.Text("xl"), FontAttributes = FontAttributes.Bold },
                                new Label { Text = "Name is required. Email and phone number are optional.",
                                    TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray) }
                            }
                        },
                        fields,
                        _status,
                        _created,
                        actions
                    }
                }
            };

            var infoPanel = new Border
            {
                Padding = TailwindScale.Space(6),
                MaximumWidthRequest = TailwindScale.Space(85),
                HorizontalOptions = LayoutOptions.End,
                Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                BackgroundColor = TailwindScale.ThemeColor("ThemeMutedLight", "ThemeMutedDark", Colors.White),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(6) },
                Content = new VerticalStackLayout
                {
                    Spacing = TailwindScale.Space(4),
                    Children =
                    {
                        new Label { Text = "Default sign-in details", FontSize = TailwindScale.Text("lg"), FontAttributes = FontAttributes.Bold },
                        new Label { Text = "All accounts created by staff receive the same initial password.",
                            TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray) },
                        new Border
                        {
                            Padding = TailwindScale.Space(4),
                            Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                            BackgroundColor = TailwindScale.ThemeColor("ThemeBackgroundLight", "ThemeBackgroundDark", Colors.White),
                            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(3) },
                            Content = new VerticalStackLayout
                            {
                                Children =
                                {
                                    new Label { Text = "TEMPORARY PASSWORD", FontSize = TailwindScale.Text("xs"),
                                        TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray) },
                                    new Label { Text = "password", FontSize = TailwindScale.Text("xl"), FontAttributes = FontAttributes.Bold,
                                        FontFamily = "monospace" }
                                }
                            }
                        },
                        new Label { Text = "If an email is provided, tell the customer to sign in with that email and change the temporary password after their first login. Customers without an email can be registered now, but need an email added before sign-in. Account access is limited to the customer role.",
                            FontSize = TailwindScale.Text("xs"),
                            TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray) }
                    }
                }
            };

            var contentGrid = new EEE.Components.UI.TailwindGrid
            {
                Gap = TailwindScale.Space(6),
                RowGap = TailwindScale.Space(6)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(contentGrid, "grid-cols-1 lg:grid-cols-2 gap-6");
            contentGrid.Children.Add(formPanel);
            contentGrid.Children.Add(infoPanel);
            Workspace.Children.Add(contentGrid);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            Workspace.Children.Remove(loadingShell);
            AddLabel($"Staff service unavailable: {exception.Message}", error: true);
        }
    }

    private View CreateHeader()
    {
            var title = new Label
            {
                Text = "Register a customer",
                FontSize = TailwindScale.Text("3xl"),
                FontAttributes = FontAttributes.Bold,
                TextColor = TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(title, "text-3xl sm:text-4xl");
            var summary = new VerticalStackLayout
            {
                Spacing = TailwindScale.Space(2),
                Children =
                {
                    new Label { Text = "STAFF TOOLS", FontSize = TailwindScale.Text("xs"), FontAttributes = FontAttributes.Bold,
                        TextColor = TailwindScale.ThemeColor("ThemePrimaryLight", "ThemePrimaryDark", Colors.Blue) },
                    title,
                    new Label
                    {
                        Text = $"Create a customer account directly in {AppEnvironment.Name}. Their saved account name will be available in Sales and Vitals search.",
                        TextColor = TailwindScale.ThemeColor("ThemeMutedForegroundLight", "ThemeMutedForegroundDark", Colors.Gray)
                    }
                }
            };
            var layout = new EEE.Components.UI.TailwindFlexLayout
            {
                Direction = Microsoft.Maui.Layouts.FlexDirection.Row,
                Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                Gap = TailwindScale.Space(5)
            };
            EEE.Components.UI.TailwindStyle.SetClasses(layout, "flex-col sm:flex-row sm:items-center sm:justify-between gap-5");
            layout.Children.Add(summary);
            layout.Children.Add(new Border
            {
                WidthRequest = TailwindScale.Space(16),
                HeightRequest = TailwindScale.Space(16),
                StrokeThickness = 0,
                BackgroundColor = TailwindScale.ThemeColor("ThemePrimaryLight", "ThemePrimaryDark", Colors.Blue),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(4) },
                Content = new Label { Text = "＋", FontSize = TailwindScale.Text("3xl"), TextColor = Colors.White,
                    HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
            });
            return new Border
            {
                Padding = TailwindScale.Space(8),
                Stroke = TailwindScale.ThemeColor("ThemeBorderLight", "ThemeBorderDark", Colors.LightGray),
                BackgroundColor = TailwindScale.ThemeColor("ThemeSurfaceLight", "ThemeSurfaceDark", Colors.White),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = TailwindScale.Space(6) },
                Content = layout
            };
    }

    private static VerticalStackLayout CreateField(string label, Entry entry) => new()
    {
        Spacing = TailwindScale.Space(2),
        Children =
        {
            new Label { Text = label, FontSize = TailwindScale.Text("sm"), FontAttributes = FontAttributes.Bold },
            entry
        }
    };

    private async Task CreateAccountAsync()
    {
        if (_name is null || _email is null || _contact is null || _status is null || _created is null)
            return;
        if (string.IsNullOrWhiteSpace(_name.Text) || _name.Text.Trim().Length < 2 || _name.Text.Trim().Length > 120)
        {
            _status.Text = "Enter a name between 2 and 120 characters.";
            _status.IsVisible = true;
            return;
        }
        if (!string.IsNullOrWhiteSpace(_email.Text)
            && (!System.Net.Mail.MailAddress.TryCreate(_email.Text.Trim(), out var address)
                || !string.Equals(address.Address, _email.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = "Enter a valid email address.";
            _status.IsVisible = true;
            return;
        }
        try
        {
            var result = await InventoryApi.SendAsync<StaffAccountCreateResponse>(
                PageLayout.ApiBaseUrl,
                HttpMethod.Post,
                "api/staff/users",
                new { name = _name.Text.Trim(), email = _email.Text?.Trim(), contact = _contact.Text?.Trim() });
            if (result.User is null)
                throw new JsonException("The staff service did not return the created account.");
            _status.IsVisible = false;
            var emailText = string.IsNullOrWhiteSpace(result.User.Email) ? " · No email provided" : $" · {result.User.Email}";
            _created.Text = $"Account created for {result.User.Name}{emailText}. Temporary password: {result.DefaultPassword}";
            _created.IsVisible = true;
            _name.Text = string.Empty;
            _email.Text = string.Empty;
            _contact.Text = string.Empty;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            _status.Text = exception.Message;
            _status.IsVisible = true;
        }
    }

    private Label AddLabel(string text, double size = 14, bool bold = false, bool error = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            TextColor = error ? TailwindScale.ThemeColor("ThemeDestructiveLight", "ThemeDestructiveDark", Colors.Red) : TailwindScale.ThemeColor("ThemeForegroundLight", "ThemeForegroundDark", Colors.Black)
        };
        Workspace.Children.Add(label);
        return label;
    }

    private static Button CreateButton(string text, Func<Task> onClick, bool outline = false)
    {
        var button = new Button
        {
            Text = text,
            Style = Application.Current?.Resources[outline ? "ThemeButtonOutline" : "ThemeButtonPrimary"] as Style,
            FontSize = TailwindScale.Text("sm")
        };
        button.Clicked += async (_, _) => await onClick();
        return button;
    }
}
