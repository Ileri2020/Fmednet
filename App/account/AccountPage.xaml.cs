using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Input;
using System.Collections.ObjectModel;
using EEE.Components.Utility;

namespace EEE.ClientApp.Pages;

public partial class AccountPage : RoutedView, IQueryAttributable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private bool _isSignedIn;
    private bool _isLoading;
    private bool _hasStatus;
    private string _statusMessage = string.Empty;
    private CommerceChatUser? _currentUser;
    private bool _isAffiliateHistoryLoading;
    private int _totalAffiliateReferrals;
    private double _totalAffiliatePayouts;
    private AccountAuthMode _authMode;
    private string? _returnToRoute;

    public AccountPage()
    {
        InitializeComponent();
        BindingContext = this;
        SignOutCommand = new Command(async () => await SignOutAsync(), () => !IsLoading);
        OpenSalesCommand = new Command(async () => await PageLayout.NavigateToAsync("/sales"));
        OpenStockCommand = new Command(async () => await PageLayout.NavigateToAsync("/stock"));
        CopyAffiliateLinkCommand = new Command(async () => await CopyAffiliateLinkAsync());
        CopyAffiliateIdCommand = new Command(async () => await CopyAffiliateIdAsync());
        ExportCsvCommand = new Command(async () => await ExportAccountCsvAsync());
        OpenOrdersCommand = new Command(async () => await PageLayout.NavigateToAsync("/orders"));
        OpenCartCommand = new Command(async () => await PageLayout.NavigateToAsync("/cart"));
        OpenSupportCommand = new Command(async () => await PageLayout.NavigateToAsync("/contact"));
        OpenPharmacistCommand = new Command(async () => await PageLayout.NavigateToAsync("/pharmacist"));
        OpenSettingsCommand = new Command(async () => await PageLayout.NavigateToAsync("/settings"));
        OpenLoginCommand = new Command(() => SetAuthMode(AccountAuthMode.Login));
        OpenSignupCommand = new Command(() => SetAuthMode(AccountAuthMode.Signup));
        CloseAuthFormCommand = new Command(() => SetAuthMode(AccountAuthMode.Choice));
        AccountLogin.SignUpRequested += (_, _) => SetAuthMode(AccountAuthMode.Signup);
        AccountLogin.RequestFailed += (_, exception) => SetStatus(exception.Message);
        AccountLogin.LoginSucceeded += async (_, user) =>
        {
            SetCurrentUser(user);
            SetAuthMode(AccountAuthMode.Choice);
            var returnTo = _returnToRoute;
            _returnToRoute = null;
            if (!string.IsNullOrWhiteSpace(returnTo))
                await PageLayout.NavigateToAsync(returnTo);
        };
        AccountSignup.LoginRequested += (_, _) => SetAuthMode(AccountAuthMode.Login);
        AccountSignup.RequestFailed += (_, exception) => SetStatus(exception.Message);
        AccountSignup.SignupSucceeded += (_, user) =>
        {
            AccountLogin.Email = user.Email ?? AccountSignup.Email;
            SetStatus("Your account is ready. Sign in to continue.");
            SetAuthMode(AccountAuthMode.Login);
        };
        EditProfile.ProfileSaved += (_, profile) =>
        {
            if (CurrentUser is not null)
            {
                CurrentUser.Name = profile.Name;
                CurrentUser.Email = profile.Email;
                CurrentUser.Contact = profile.Contact;
                CurrentUser.Role = profile.Role;
                CurrentUser.AvatarUrl = profile.AvatarUrl;
                CurrentUser.FacilityName = profile.FacilityName;
                CurrentUser.FacilityAddress = profile.FacilityAddress;
                CurrentUser.FacilityRegNumber = profile.FacilityRegNumber;
                if (!string.IsNullOrWhiteSpace(EditProfile.Address)
                    || !string.IsNullOrWhiteSpace(EditProfile.City)
                    || !string.IsNullOrWhiteSpace(EditProfile.State))
                {
                    var address = CurrentUser.Addresses.FirstOrDefault();
                    if (address is null)
                    {
                        address = new CommerceShippingAddress();
                        CurrentUser.Addresses.Add(address);
                    }
                    address.Address = EditProfile.Address;
                    address.City = EditProfile.City;
                    address.State = EditProfile.State;
                    address.Country = EditProfile.Country;
                    address.Zip = EditProfile.Zip;
                    address.Phone = EditProfile.AddressPhone;
                }
                OnPropertyChanged(nameof(CurrentUser));
                OnPropertyChanged(nameof(RoleText));
                OnPropertyChanged(nameof(AccountType));
                OnPropertyChanged(nameof(HasVerificationStatus));
                OnPropertyChanged(nameof(VerificationText));
                OnPropertyChanged(nameof(IsWholesaler));
                OnPropertyChanged(nameof(HasShippingAddress));
                OnPropertyChanged(nameof(HasNoShippingAddress));
                OnPropertyChanged(nameof(HasAdditionalAddresses));
                OnPropertyChanged(nameof(AdditionalAddresses));
                OnPropertyChanged(nameof(PrimaryAddressText));
                OnPropertyChanged(nameof(PrimaryAddressDetails));
                OnPropertyChanged(nameof(CurrentAvatarUrl));
                OnPropertyChanged(nameof(HasInventoryAccess));
                OnPropertyChanged(nameof(ShowInventoryWorkspace));
                OnPropertyChanged(nameof(IsCustomer));
                OnPropertyChanged(nameof(IsAdmin));
                OnPropertyChanged(nameof(IsAffiliate));
                OnPropertyChanged(nameof(IsNotAffiliate));
                OnPropertyChanged(nameof(AffiliateId));
                OnPropertyChanged(nameof(AffiliateLink));
                CommerceSessionState.CurrentUser = CurrentUser;
            }
        };
        ProfilePhoto.ImageUploaded += (_, imageUrl) =>
        {
            if (CurrentUser is null)
                return;
            CurrentUser.AvatarUrl = imageUrl;
            EditProfile.UserProfile.AvatarUrl = imageUrl;
            EditProfile.AvatarUrl = imageUrl;
            OnPropertyChanged(nameof(CurrentUser));
            OnPropertyChanged(nameof(CurrentAvatarUrl));
            CommerceSessionState.CurrentUser = CurrentUser;
        };
        ProfilePhoto.UploadFailed += (_, exception) => SetStatus(exception.Message);
        AffiliateProgram.ApplicationSubmitted += async (_, _) => await RefreshAffiliateStatusAsync();
        AffiliateProgram.SubmissionFailed += (_, exception) => SetStatus(exception.Message);
        EditProfile.RequestFailed += (_, exception) => SetStatus(exception.Message);
        UserManager.OperationFailed += (_, exception) => SetStatus(exception.Message);
        BulkManager.OperationFailed += (_, exception) => SetStatus(exception.Message);
        UpgradeAccount.UpgradeSubmitted += (_, request) =>
        {
            if (CurrentUser is null)
                return;
            CurrentUser.Role = request.Role;
            OnPropertyChanged(nameof(CurrentUser));
            OnPropertyChanged(nameof(RoleText));
            OnPropertyChanged(nameof(AccountType));
            OnPropertyChanged(nameof(HasInventoryAccess));
            OnPropertyChanged(nameof(ShowInventoryWorkspace));
            OnPropertyChanged(nameof(IsCustomer));
            OnPropertyChanged(nameof(IsAdmin));
            OnPropertyChanged(nameof(IsWholesaler));
            CommerceSessionState.CurrentUser = CurrentUser;
        };
        UpgradeAccount.SubmissionFailed += (_, exception) => SetStatus(exception.Message);
        if (CommerceSessionState.CurrentUser is { } activeUser)
            SetCurrentUser(activeUser);
        PageLayout.NavigationFailed += async (_, exception) =>
            await DisplayAlertAsync("Navigation unavailable", exception.Message, "OK");
        ManageInitialLoad();
        Loaded += OnAccountLoaded;
        Unloaded += OnAccountUnloaded;
        Loaded += async (_, _) => await RunInitialLoadAsync(LoadSessionAsync);
    }

    public CommerceChatUser? CurrentUser
    {
        get => _currentUser;
        private set
        {
            if (_currentUser == value)
                return;
            _currentUser = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WalletBalanceText));
            OnPropertyChanged(nameof(WalletTitle));
            OnPropertyChanged(nameof(AffiliateEarningsText));
            OnPropertyChanged(nameof(AffiliatePerformanceSummary));
            OnPropertyChanged(nameof(IsAffiliate));
            OnPropertyChanged(nameof(HasNoAffiliateReferrals));
            OnPropertyChanged(nameof(HasNoAffiliatePayouts));
            OnPropertyChanged(nameof(RoleText));
            OnPropertyChanged(nameof(AccountType));
            OnPropertyChanged(nameof(HasVerificationStatus));
            OnPropertyChanged(nameof(VerificationText));
            OnPropertyChanged(nameof(IsWholesaler));
            OnPropertyChanged(nameof(HasShippingAddress));
            OnPropertyChanged(nameof(HasNoShippingAddress));
            OnPropertyChanged(nameof(HasAdditionalAddresses));
            OnPropertyChanged(nameof(AdditionalAddresses));
            OnPropertyChanged(nameof(PrimaryAddressText));
            OnPropertyChanged(nameof(PrimaryAddressDetails));
            OnPropertyChanged(nameof(CurrentAvatarUrl));
            OnPropertyChanged(nameof(HasInventoryAccess));
            OnPropertyChanged(nameof(ShowInventoryWorkspace));
            OnPropertyChanged(nameof(IsCustomer));
            OnPropertyChanged(nameof(IsAdmin));
            OnPropertyChanged(nameof(IsAffiliate));
            OnPropertyChanged(nameof(IsNotAffiliate));
            OnPropertyChanged(nameof(AffiliateId));
            OnPropertyChanged(nameof(AffiliateLink));
        }
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        var authMode = query.TryGetValue("auth", out var authValue)
            ? Convert.ToString(authValue)
            : null;
        SetAuthMode(string.Equals(authMode, "signup", StringComparison.OrdinalIgnoreCase)
            ? AccountAuthMode.Signup
            : string.Equals(authMode, "login", StringComparison.OrdinalIgnoreCase)
                ? AccountAuthMode.Login
                : AccountAuthMode.Choice);

        _returnToRoute = query.TryGetValue("returnTo", out var returnToValue)
            ? NormalizeReturnTo(Convert.ToString(returnToValue))
            : null;
    }

    private static string? NormalizeReturnTo(string? route)
    {
        if (string.IsNullOrWhiteSpace(route)
            || !route.StartsWith("/", StringComparison.Ordinal)
            || route.StartsWith("//", StringComparison.Ordinal))
            return null;

        var routeName = route.Split('?', 2)[0].Trim('/');
        return EEE.AppShell.IsNativeRoute(routeName) ? route : null;
    }

    private void SetAuthMode(AccountAuthMode mode)
    {
        _authMode = mode;
        if (mode == AccountAuthMode.Login)
            AccountLogin.Step = LoginStep.Login;
        OnPropertyChanged(nameof(IsAuthChoiceVisible));
        OnPropertyChanged(nameof(IsAuthFormVisible));
        OnPropertyChanged(nameof(IsLoginFormVisible));
        OnPropertyChanged(nameof(IsSignupFormVisible));
    }

    private enum AccountAuthMode
    {
        Choice,
        Login,
        Signup
    }

    private async Task CopyAffiliateLinkAsync()
    {
        if (string.IsNullOrWhiteSpace(AffiliateLink))
        {
            SetStatus("The affiliate link is unavailable.");
            return;
        }

        await Clipboard.Default.SetTextAsync(AffiliateLink);
        SetStatus("Affiliate link copied.");
    }

    private async Task CopyAffiliateIdAsync()
    {
        if (string.IsNullOrWhiteSpace(AffiliateId))
        {
            SetStatus("The affiliate ID is unavailable.");
            return;
        }

        await Clipboard.Default.SetTextAsync(AffiliateId);
        SetStatus("Affiliate ID copied.");
    }

    private async Task LoadAffiliateHistoryAsync()
    {
        var affiliateUser = CurrentUser;
        if (_isAffiliateHistoryLoading || affiliateUser?.IsAffiliate != true)
            return;

        var userId = affiliateUser.Id;
        _isAffiliateHistoryLoading = true;
        OnPropertyChanged(nameof(HasNoAffiliateReferrals));
        OnPropertyChanged(nameof(HasNoAffiliatePayouts));
        try
        {
            var referralsUri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/affiliate/referrals");
            var payoutsUri = UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/affiliate/payouts");
            using var referralsResponse = await UtilityApi.SendAsync(HttpMethod.Get, referralsUri, (object?)null);
            using var payoutsResponse = await UtilityApi.SendAsync(HttpMethod.Get, payoutsUri, (object?)null);
            var referralsResult = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<AffiliateReferralsResponse>(referralsResponse.Content, JsonOptions)
                ?? throw new JsonException("The affiliate referrals endpoint returned an empty response.");
            var payoutsResult = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<AffiliatePayoutsResponse>(payoutsResponse.Content, JsonOptions)
                ?? throw new JsonException("The affiliate payouts endpoint returned an empty response.");
            if (!string.Equals(CurrentUser?.Id, userId, StringComparison.Ordinal)
                || CurrentUser?.IsAffiliate != true)
                return;

            _totalAffiliateReferrals = referralsResult.Referrals.Count;
            AffiliateReferrals.Clear();
            foreach (var referral in referralsResult.Referrals.Take(8))
                AffiliateReferrals.Add(referral);

            AffiliatePayouts.Clear();
            foreach (var payout in payoutsResult.Payouts.Take(8))
                AffiliatePayouts.Add(payout);
            _totalAffiliatePayouts = payoutsResult.Payouts.Sum(payout => payout.Amount);
            OnPropertyChanged(nameof(AffiliatePerformanceSummary));
            OnPropertyChanged(nameof(HasNoAffiliateReferrals));
            OnPropertyChanged(nameof(HasNoAffiliatePayouts));
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus(exception.Message);
        }
        finally
        {
            _isAffiliateHistoryLoading = false;
        }
    }

    private async Task ExportAccountCsvAsync()
    {
        if (CurrentUser is null)
        {
            SetStatus("Sign in before exporting account data.");
            return;
        }

        var escape = (string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        var csv = string.Join(Environment.NewLine,
            "Name,Email,Phone,Role,AffiliateId",
            string.Join(",", escape(CurrentUser.Name), escape(CurrentUser.Email), escape(CurrentUser.Contact),
                escape(CurrentUser.Role), escape(CurrentUser.Affiliate?.AffiliateId)));
        var path = Path.Combine(FileSystem.CacheDirectory, $"{AppEnvironment.AppSlug}-account.csv");
        await File.WriteAllTextAsync(path, csv);
        await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = $"Export {AppEnvironment.Name} account",
            File = new ShareFile(path)
        });
        SetStatus("Account CSV is ready to share.");
    }

    public bool IsSignedIn
    {
        get => _isSignedIn;
        private set
        {
            if (_isSignedIn == value)
                return;
            _isSignedIn = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSignedOut));
            OnPropertyChanged(nameof(IsAuthenticatedAccountVisible));
            OnPropertyChanged(nameof(IsAuthEntryVisible));
            OnPropertyChanged(nameof(IsAuthChoiceVisible));
            OnPropertyChanged(nameof(IsAuthFormVisible));
            OnPropertyChanged(nameof(IsLoginFormVisible));
            OnPropertyChanged(nameof(IsSignupFormVisible));
            OnPropertyChanged(nameof(IsNotAffiliate));
            OnPropertyChanged(nameof(HasNoShippingAddress));
        }
    }

    private async Task RefreshAffiliateStatusAsync()
    {
        if (CurrentUser is null)
            return;

        try
        {
            using var response = await UtilityApi.SendAsync(HttpMethod.Get,
                UtilityApi.CreateUri(PageLayout.ApiBaseUrl, "api/affiliate"), (object?)null);
            var status = await EEE.Components.Utility.UtilityApi.ReadJsonAsync<AffiliateStatusResponse>(response.Content, JsonOptions)
                ?? throw new JsonException("The affiliate endpoint returned an empty response.");

            CurrentUser.IsAffiliate = status.IsAffiliate;
            CurrentUser.Affiliate = status.Affiliate;
            OnPropertyChanged(nameof(CurrentUser));
            OnPropertyChanged(nameof(IsAffiliate));
            OnPropertyChanged(nameof(IsNotAffiliate));
            OnPropertyChanged(nameof(AffiliateId));
            OnPropertyChanged(nameof(AffiliateLink));
            CommerceSessionState.CurrentUser = CurrentUser;
            SetStatus(status.IsAffiliate ? "Affiliate account activated." : "Affiliate status could not be confirmed.");
            if (status.IsAffiliate)
                await LoadAffiliateHistoryAsync();
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus(exception.Message);
        }
    }

    public bool IsSignedOut => !IsAuthenticatedAccountVisible && !IsLoading;
    public bool IsDesktopDefaultStaffAccount => OperatingSystem.IsWindows()
        && string.Equals(CurrentUser?.Id, AppEnvironment.DesktopStaffId, StringComparison.Ordinal);
    public string AuthPromptText => IsDesktopDefaultStaffAccount
        ? "You are using the desktop staff session. Sign in or create an account to switch to your personal account."
        : "Sign in or create an account to access your personal profile.";
    public bool IsAuthenticatedAccountVisible => IsSignedIn && !IsDesktopDefaultStaffAccount;
    public bool IsAuthEntryVisible => !IsSignedIn || IsDesktopDefaultStaffAccount;
    public bool IsAuthChoiceVisible => IsAuthEntryVisible && !IsLoading && _authMode == AccountAuthMode.Choice;
    public bool IsAuthFormVisible => IsLoginFormVisible || IsSignupFormVisible;
    public bool IsLoginFormVisible => IsAuthEntryVisible && _authMode == AccountAuthMode.Login;
    public bool IsSignupFormVisible => IsAuthEntryVisible && _authMode == AccountAuthMode.Signup;
    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (_isLoading == value)
                return;
            _isLoading = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSignedOut));
            OnPropertyChanged(nameof(IsAuthChoiceVisible));
            OnPropertyChanged(nameof(IsAuthFormVisible));
            OnPropertyChanged(nameof(IsLoginFormVisible));
            OnPropertyChanged(nameof(IsSignupFormVisible));
            (SignOutCommand as Command)?.ChangeCanExecute();
        }
    }
    public bool HasStatus { get => _hasStatus; private set { _hasStatus = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public string RoleText => $"Account type: {AccountType}";
    public string AccountType => string.Equals(CurrentUser?.Role, "professional", StringComparison.OrdinalIgnoreCase)
        ? "customer"
        : CurrentUser?.Role ?? "customer";
    public bool HasVerificationStatus => string.Equals(CurrentUser?.VerificationStatus, "verified", StringComparison.OrdinalIgnoreCase)
        || string.Equals(CurrentUser?.VerificationStatus, "pending", StringComparison.OrdinalIgnoreCase);
    public string VerificationText => string.IsNullOrWhiteSpace(CurrentUser?.VerificationStatus)
        ? "Unverified"
        : char.ToUpperInvariant(CurrentUser.VerificationStatus[0]) + CurrentUser.VerificationStatus[1..];
    public bool IsWholesaler => string.Equals(CurrentUser?.Role, "wholesaler", StringComparison.OrdinalIgnoreCase);
    public bool HasShippingAddress => CurrentUser?.Addresses.Count > 0;
    public bool HasNoShippingAddress => IsAuthenticatedAccountVisible && !HasShippingAddress;
    public bool HasAdditionalAddresses => CurrentUser?.Addresses.Count > 1;
    public IReadOnlyList<CommerceShippingAddress> AdditionalAddresses =>
        CurrentUser?.Addresses.Skip(1).ToArray() ?? [];
    public string PrimaryAddressText => CurrentUser?.Addresses.FirstOrDefault()?.DisplayText ?? string.Empty;
    public string PrimaryAddressDetails
    {
        get
        {
            var address = CurrentUser?.Addresses.FirstOrDefault();
            if (address is null)
                return string.Empty;

            var details = new List<string>();
            if (!string.IsNullOrWhiteSpace(address.Zip))
                details.Add($"ZIP: {address.Zip}");
            if (!string.IsNullOrWhiteSpace(address.Phone))
                details.Add($"Phone: {address.Phone}");
            return string.Join(" · ", details);
        }
    }
    public string CurrentAvatarUrl => string.IsNullOrWhiteSpace(CurrentUser?.AvatarUrl)
        ? AppEnvironment.DefaultAvatarUrl
        : CurrentUser.AvatarUrl;
    public string WalletTitle => $"{AppEnvironment.Name} Wallet";
    public string AffiliateEarningsText => $"Affiliate earnings: {CurrentUser?.WalletCurrency ?? "₦"}{CurrentUser?.Affiliate?.Earnings ?? 0:N2}";
    public string AffiliatePerformanceSummary => $"Referrals: {_totalAffiliateReferrals} · Total payouts: {_totalAffiliatePayouts:N2}";
    public ObservableCollection<CommerceAffiliateReferral> AffiliateReferrals { get; } = [];
    public ObservableCollection<CommerceAffiliatePayout> AffiliatePayouts { get; } = [];
    public bool HasNoAffiliateReferrals => IsAffiliate && !_isAffiliateHistoryLoading && AffiliateReferrals.Count == 0;
    public bool HasNoAffiliatePayouts => IsAffiliate && !_isAffiliateHistoryLoading && AffiliatePayouts.Count == 0;
    public string WalletBalanceText => $"{CurrentUser?.WalletCurrency ?? "₦"}{CurrentUser?.WalletBalance ?? 0:N2}";
    public bool IsAdmin => string.Equals(CurrentUser?.Role, "admin", StringComparison.OrdinalIgnoreCase);
    public bool ShowInventoryWorkspace => HasInventoryAccess && !AppEnvironment.IsNormalAndroidBuild;
    public bool IsAffiliate => CurrentUser?.IsAffiliate == true;
    public bool IsNotAffiliate => IsSignedIn && !IsAffiliate;
    public string AffiliateId => CurrentUser?.Affiliate?.AffiliateId ?? string.Empty;
    public string AffiliateLink => string.IsNullOrWhiteSpace(AffiliateId)
        ? string.Empty
        : $"{PageLayout.ApiBaseUrl.TrimEnd('/')}/?affiliate={Uri.EscapeDataString(AffiliateId)}";
    public ICommand CopyAffiliateLinkCommand { get; }
    public ICommand CopyAffiliateIdCommand { get; }
    public ICommand ExportCsvCommand { get; }
    public ICommand OpenOrdersCommand { get; }
    public ICommand OpenCartCommand { get; }
    public ICommand OpenSupportCommand { get; }
    public ICommand OpenPharmacistCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand OpenLoginCommand { get; }
    public ICommand OpenSignupCommand { get; }
    public ICommand CloseAuthFormCommand { get; }
    public bool HasInventoryAccess => IsAdmin || string.Equals(CurrentUser?.Role, "staff", StringComparison.OrdinalIgnoreCase);
    public bool IsCustomer => CurrentUser is not null && !HasInventoryAccess
        && !CurrentUser.Role.Equals("professional", StringComparison.OrdinalIgnoreCase)
        && !CurrentUser.Role.Equals("wholesaler", StringComparison.OrdinalIgnoreCase);
    public ICommand SignOutCommand { get; }
    public ICommand OpenSalesCommand { get; }
    public ICommand OpenStockCommand { get; }

    private async Task LoadSessionAsync()
    {
        if (IsLoading)
            return;
        IsLoading = true;
        HasStatus = false;
        try
        {
            var user = await CommerceSessionState.GetOrLoadCurrentUserAsync(PageLayout.ApiBaseUrl);
            if (user is not null)
                SetCurrentUser(user);
            else if (!OperatingSystem.IsWindows())
                SetCurrentUser(null);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus(exception.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task SignOutAsync()
    {
        if (IsLoading)
            return;
        IsLoading = true;
        HasStatus = false;
        try
        {
            await UtilityApi.SignOutAsync(PageLayout.ApiBaseUrl);
            SetCurrentUser(null);
            StatusMessage = "You have signed out.";
            HasStatus = true;
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
#if INVENTORY_LOCAL_DB
            await UtilityApi.ClearDesktopLoginAsync();
            SetCurrentUser(null);
#endif
            SetStatus(exception.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void SetCurrentUser(CommerceChatUser? user)
    {
        CommerceSessionState.CurrentUser = user;
        ApplyCurrentUser(user);
    }

    private void ApplyCurrentUser(CommerceChatUser? user)
    {
        CurrentUser = user;
        IsSignedIn = user is not null;
        OnPropertyChanged(nameof(IsDesktopDefaultStaffAccount));
        OnPropertyChanged(nameof(AuthPromptText));
        OnPropertyChanged(nameof(IsAuthenticatedAccountVisible));
        OnPropertyChanged(nameof(IsAuthEntryVisible));
        OnPropertyChanged(nameof(IsAuthChoiceVisible));
        OnPropertyChanged(nameof(IsAuthFormVisible));
        OnPropertyChanged(nameof(IsLoginFormVisible));
        OnPropertyChanged(nameof(IsSignupFormVisible));
        OnPropertyChanged(nameof(HasNoAffiliateReferrals));
        OnPropertyChanged(nameof(HasNoAffiliatePayouts));
        if (user is null)
        {
            AffiliateReferrals.Clear();
            AffiliatePayouts.Clear();
            _totalAffiliateReferrals = 0;
            _totalAffiliatePayouts = 0;
            OnPropertyChanged(nameof(AffiliatePerformanceSummary));
            OnPropertyChanged(nameof(HasNoAffiliateReferrals));
            OnPropertyChanged(nameof(HasNoAffiliatePayouts));
            EditProfile.UserProfile = new UserEditProfile();
            UpgradeAccount.UserId = string.Empty;
            UpgradeAccount.UserRole = string.Empty;
            return;
        }

        EditProfile.UserProfile = new UserEditProfile
        {
            Id = user.Id,
            Name = user.Name,
            Email = user.Email,
            Contact = user.Contact,
            Role = user.Role,
            AvatarUrl = user.AvatarUrl
        };
        UpgradeAccount.UserId = user.Id;
        UpgradeAccount.UserRole = user.Role;
        if (user.IsAffiliate)
            _ = LoadAffiliateHistoryAsync();
    }

    private void OnAccountLoaded(object? sender, EventArgs args)
    {
        CommerceSessionState.CurrentUserChanged -= OnSessionUserChanged;
        CommerceSessionState.CurrentUserChanged += OnSessionUserChanged;
        ApplyCurrentUser(CommerceSessionState.CurrentUser);
    }

    private void OnAccountUnloaded(object? sender, EventArgs args) =>
        CommerceSessionState.CurrentUserChanged -= OnSessionUserChanged;

    private void OnSessionUserChanged() =>
        Dispatcher.Dispatch(() => ApplyCurrentUser(CommerceSessionState.CurrentUser));

    private void OnLoginChoiceClicked(object? sender, EventArgs args) =>
        OpenLoginCommand.Execute(null);

    private void OnSignupChoiceClicked(object? sender, EventArgs args) =>
        OpenSignupCommand.Execute(null);

    private void SetStatus(string message)
    {
        StatusMessage = message;
        HasStatus = true;
    }

    private sealed class AffiliateStatusResponse
    {
        public bool IsAffiliate { get; set; }
        public CommerceAffiliate? Affiliate { get; set; }
    }

    private sealed class AffiliateReferralsResponse
    {
        public List<CommerceAffiliateReferral> Referrals { get; set; } = [];
    }

    private sealed class AffiliatePayoutsResponse
    {
        public List<CommerceAffiliatePayout> Payouts { get; set; } = [];
    }
}
