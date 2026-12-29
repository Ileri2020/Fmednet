using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows.Input;

namespace EEE.Components.Utility;

public partial class AdminUserManager : ContentView
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static readonly BindableProperty ApiBaseUrlProperty = BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(AdminUserManager), string.Empty);
    public static readonly BindableProperty IsAdminProperty = BindableProperty.Create(nameof(IsAdmin), typeof(bool), typeof(AdminUserManager), false, propertyChanged: OnAdminChanged);
    public static readonly BindableProperty SearchTextProperty = BindableProperty.Create(nameof(SearchText), typeof(string), typeof(AdminUserManager), string.Empty, propertyChanged: OnSearchChanged);
    public static readonly BindableProperty SelectedUserProperty = BindableProperty.Create(nameof(SelectedUser), typeof(AdminUserRecord), typeof(AdminUserManager), null, BindingMode.TwoWay, propertyChanged: OnSelectedUserChanged);
    public static readonly BindableProperty EditRoleProperty = BindableProperty.Create(nameof(EditRole), typeof(string), typeof(AdminUserManager), string.Empty, propertyChanged: OnEditRoleChanged);
    public static readonly BindableProperty EditVerificationStatusProperty = BindableProperty.Create(nameof(EditVerificationStatus), typeof(string), typeof(AdminUserManager), string.Empty);
    public static readonly BindableProperty IsLoadingProperty = BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(AdminUserManager), false, propertyChanged: OnLoadingChanged);
    public static readonly BindableProperty HasLoadedProperty = BindableProperty.Create(nameof(HasLoaded), typeof(bool), typeof(AdminUserManager), false);
    public static readonly BindableProperty CanRefreshProperty = BindableProperty.Create(nameof(CanRefresh), typeof(bool), typeof(AdminUserManager), true);
    public static readonly BindableProperty CanSaveProperty = BindableProperty.Create(nameof(CanSave), typeof(bool), typeof(AdminUserManager), false);
    public static readonly BindableProperty HasSelectedUserProperty = BindableProperty.Create(nameof(HasSelectedUser), typeof(bool), typeof(AdminUserManager), false);
    public static readonly BindableProperty HasStatusProperty = BindableProperty.Create(nameof(HasStatus), typeof(bool), typeof(AdminUserManager), false);
    public static readonly BindableProperty StatusMessageProperty = BindableProperty.Create(nameof(StatusMessage), typeof(string), typeof(AdminUserManager), string.Empty);

    public AdminUserManager()
    {
        InitializeComponent();
        Users = [];
        FilteredUsers = [];
        Roles = ["customer", "wholesaler", "staff", "admin"];
        VerificationStatuses = ["unverified", "pending", "verified", "rejected"];
        PermissionOptions = CreatePermissionOptions([]);
        RefreshCommand = new Command(async () => await LoadUsersAsync(), () => CanRefresh);
        SaveCommand = new Command(async () => await SaveUserAsync(), () => CanSave);
        OpenCreateCommand = new Command(OpenCreateAccount);
        CloseCreateCommand = new Command(() => IsCreateDialogOpen = false);
        CloseEditCommand = new Command(() => SelectedUser = null);
        CreateAccountCommand = new Command(async () => await CreateAccountAsync(), () => !IsLoading);
        DeleteAccountCommand = new Command<AdminUserRecord>(async user =>
        {
            if (user is not null)
                await DeleteAccountAsync(user);
        });
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public bool IsAdmin { get => (bool)GetValue(IsAdminProperty); set => SetValue(IsAdminProperty, value); }
    public string SearchText { get => (string)GetValue(SearchTextProperty); set => SetValue(SearchTextProperty, value); }
    public AdminUserRecord? SelectedUser { get => (AdminUserRecord?)GetValue(SelectedUserProperty); set => SetValue(SelectedUserProperty, value); }
    public string EditRole { get => (string)GetValue(EditRoleProperty); set => SetValue(EditRoleProperty, value); }
    public string EditVerificationStatus { get => (string)GetValue(EditVerificationStatusProperty); set => SetValue(EditVerificationStatusProperty, value); }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); private set => SetValue(IsLoadingProperty, value); }
    public bool HasLoaded { get => (bool)GetValue(HasLoadedProperty); private set => SetValue(HasLoadedProperty, value); }
    public bool CanRefresh { get => (bool)GetValue(CanRefreshProperty); private set => SetValue(CanRefreshProperty, value); }
    public bool CanSave { get => (bool)GetValue(CanSaveProperty); private set => SetValue(CanSaveProperty, value); }
    public bool HasSelectedUser { get => (bool)GetValue(HasSelectedUserProperty); private set => SetValue(HasSelectedUserProperty, value); }
    public bool HasStatus { get => (bool)GetValue(HasStatusProperty); private set => SetValue(HasStatusProperty, value); }
    public string StatusMessage { get => (string)GetValue(StatusMessageProperty); private set => SetValue(StatusMessageProperty, value); }
    private bool _isCreateDialogOpen;
    private string _createName = string.Empty;
    private string _createEmail = string.Empty;
    private string _createPhone = string.Empty;
    private string _createPassword = string.Empty;
    private string _createRole = "staff";
    public bool IsCreateDialogOpen
    {
        get => _isCreateDialogOpen;
        private set { _isCreateDialogOpen = value; OnPropertyChanged(); }
    }
    public string CreateName
    {
        get => _createName;
        set { _createName = value; OnPropertyChanged(); }
    }
    public string CreateEmail
    {
        get => _createEmail;
        set { _createEmail = value; OnPropertyChanged(); }
    }
    public string CreatePhone
    {
        get => _createPhone;
        set { _createPhone = value; OnPropertyChanged(); }
    }
    public string CreatePassword
    {
        get => _createPassword;
        set { _createPassword = value; OnPropertyChanged(); }
    }
    public string CreateRole
    {
        get => _createRole;
        set { _createRole = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsCreateStaff)); }
    }
    public bool IsCreateStaff => CreateRole == "staff";
    public bool IsSelectedStaff => SelectedUser?.Role == "staff" || EditRole == "staff";
    public ObservableCollection<AdminUserRecord> Users { get; }
    public ObservableCollection<AdminUserRecord> FilteredUsers { get; }
    public ObservableCollection<string> Roles { get; }
    public ObservableCollection<string> VerificationStatuses { get; }
    public ObservableCollection<StaffPermissionOption> PermissionOptions { get; private set; }
    public ICommand RefreshCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand OpenCreateCommand { get; }
    public ICommand CloseCreateCommand { get; }
    public ICommand CloseEditCommand { get; }
    public ICommand CreateAccountCommand { get; }
    public ICommand DeleteAccountCommand { get; }
    public event Action<object?, Exception>? OperationFailed;

    private static void OnSearchChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((AdminUserManager)bindable).ApplyFilter();

    private static void OnAdminChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (AdminUserManager)bindable;
        if ((bool)newValue && !string.IsNullOrWhiteSpace(control.ApiBaseUrl))
            _ = control.LoadUsersAsync();
    }

    private static void OnSelectedUserChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (AdminUserManager)bindable;
        var user = (AdminUserRecord?)newValue;
        control.HasSelectedUser = user is not null;
        control.EditRole = user?.Role == "professional" ? "customer" : user?.Role ?? string.Empty;
        control.EditVerificationStatus = user?.VerificationStatus ?? string.Empty;
        control.PermissionOptions = CreatePermissionOptions(user?.StaffPermissions ?? []);
        control.OnPropertyChanged(nameof(PermissionOptions));
        control.OnPropertyChanged(nameof(IsSelectedStaff));
        control.CanSave = user is not null && !control.IsLoading;
        (control.SaveCommand as Command)?.ChangeCanExecute();
    }

    private static void OnEditRoleChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((AdminUserManager)bindable).OnPropertyChanged(nameof(IsSelectedStaff));

    private static void OnLoadingChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (AdminUserManager)bindable;
        control.CanRefresh = !(bool)newValue;
        control.CanSave = !(bool)newValue && control.SelectedUser is not null;
        (control.RefreshCommand as Command)?.ChangeCanExecute();
        (control.SaveCommand as Command)?.ChangeCanExecute();
        (control.CreateAccountCommand as Command)?.ChangeCanExecute();
    }

    private async Task LoadUsersAsync()
    {
        if (!IsAdmin)
        {
            SetStatus("Administrator access is required.");
            return;
        }
        IsLoading = true;
        HasStatus = false;
        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/admin/accounts");
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null);
            var users = await UtilityApi.ReadJsonAsync<List<AdminUserRecord>>(response.Content, JsonOptions);
            Users.Clear();
            foreach (var user in users ?? [])
                Users.Add(user);
            ApplyFilter();
            SetStatus($"Loaded {Users.Count} users.");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus(exception.Message);
            OperationFailed?.Invoke(this, exception);
        }
        finally
        {
            HasLoaded = true;
            IsLoading = false;
        }
    }

    private async Task SaveUserAsync()
    {
        if (!IsAdmin)
        {
            SetStatus("Administrator access is required.");
            return;
        }
        if (SelectedUser is null || string.IsNullOrWhiteSpace(SelectedUser.Id))
        {
            SetStatus("Select a user with a valid ID.");
            return;
        }

        var user = SelectedUser;
        var payload = new
        {
            id = user.Id,
            role = EditRole,
            verificationStatus = EditVerificationStatus,
            staffPermissions = EditRole == "staff" ? GetSelectedPermissions() : []
        };
        IsLoading = true;
        HasStatus = false;
        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/admin/accounts");
            using var response = await UtilityApi.SendAsync(HttpMethod.Patch, uri, payload);
            var updated = await UtilityApi.ReadJsonAsync<AdminUserRecord>(response.Content, JsonOptions);
            user.StaffPermissions = updated.StaffPermissions;
            user.Role = EditRole;
            user.VerificationStatus = EditVerificationStatus;
            PermissionOptions = CreatePermissionOptions(user.StaffPermissions);
            OnPropertyChanged(nameof(PermissionOptions));
            SelectedUser = null;
            ApplyFilter();
            SetStatus($"Updated {user.Name}.");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException)
        {
            SetStatus(exception.Message);
            OperationFailed?.Invoke(this, exception);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyFilter()
    {
        var query = SearchText?.Trim() ?? string.Empty;
        var matches = string.IsNullOrEmpty(query)
            ? Users
            : Users.Where(user => (user.Name ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase)
                || (user.Email ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase)
                || (user.Phone ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase));
        FilteredUsers.Clear();
        foreach (var user in matches)
            FilteredUsers.Add(user);
    }

    private void SetStatus(string message)
    {
        StatusMessage = message;
        HasStatus = true;
    }

    private void OpenCreateAccount()
    {
        SelectedUser = null;
        CreateName = string.Empty;
        CreateEmail = string.Empty;
        CreatePhone = string.Empty;
        CreatePassword = string.Empty;
        CreateRole = "staff";
        PermissionOptions = CreatePermissionOptions([]);
        OnPropertyChanged(nameof(CreateName));
        OnPropertyChanged(nameof(CreateEmail));
        OnPropertyChanged(nameof(CreatePhone));
        OnPropertyChanged(nameof(CreatePassword));
        OnPropertyChanged(nameof(CreateRole));
        OnPropertyChanged(nameof(IsCreateStaff));
        OnPropertyChanged(nameof(PermissionOptions));
        IsCreateDialogOpen = true;
    }

    private async Task CreateAccountAsync()
    {
        if (!IsAdmin)
        {
            SetStatus("Administrator access is required.");
            return;
        }
        if (CreateName.Trim().Length < 2 || CreateName.Trim().Length > 120)
        {
            SetStatus("Enter a name between 2 and 120 characters.");
            return;
        }
        if (string.IsNullOrWhiteSpace(CreateEmail) && string.IsNullOrWhiteSpace(CreatePhone))
        {
            SetStatus("Enter an email address or phone number.");
            return;
        }
        if (CreatePassword.Length < 8 || CreatePassword.Length > 128)
        {
            SetStatus("Password must be between 8 and 128 characters.");
            return;
        }

        IsLoading = true;
        HasStatus = false;
        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/admin/accounts");
            var payload = new
            {
                name = CreateName.Trim(),
                email = CreateEmail.Trim(),
                phone = CreatePhone.Trim(),
                password = CreatePassword,
                role = CreateRole,
                staffPermissions = CreateRole == "staff" ? GetSelectedPermissions() : []
            };
            using var response = await UtilityApi.SendAsync(HttpMethod.Post, uri, payload);
            var account = await UtilityApi.ReadJsonAsync<AdminUserRecord>(response.Content, JsonOptions);
            if (string.IsNullOrWhiteSpace(account.Id))
                throw new JsonException("The account service did not return the new account.");
            Users.Insert(0, account);
            ApplyFilter();
            CreatePassword = string.Empty;
            OnPropertyChanged(nameof(CreatePassword));
            IsCreateDialogOpen = false;
            SetStatus($"{account.Role} account created.");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus(exception.Message);
            OperationFailed?.Invoke(this, exception);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task DeleteAccountAsync(AdminUserRecord user)
    {
        if (!IsAdmin)
        {
            SetStatus("Administrator access is required.");
            return;
        }

        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is null)
        {
            SetStatus("Unable to confirm account deletion because no page is available.");
            return;
        }
        var confirmed = await page.DisplayAlertAsync(
            "Delete account",
            $"Delete {user.Name}? This action cannot be undone.",
            "Delete",
            "Cancel");
        if (!confirmed) return;

        IsLoading = true;
        HasStatus = false;
        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, "api/admin/accounts");
            using var response = await UtilityApi.SendAsync(HttpMethod.Delete, uri, new { id = user.Id });
            _ = await UtilityApi.ReadJsonAsync<JsonElement>(response.Content, JsonOptions);
            Users.Remove(user);
            if (SelectedUser?.Id == user.Id)
                SelectedUser = null;
            ApplyFilter();
            SetStatus("Account deleted.");
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or JsonException or TaskCanceledException)
        {
            SetStatus(exception.Message);
            OperationFailed?.Invoke(this, exception);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private List<string> GetSelectedPermissions() =>
        PermissionOptions.Where(option => option.IsChecked).Select(option => option.Key).ToList();

    private static ObservableCollection<StaffPermissionOption> CreatePermissionOptions(IEnumerable<string> selected)
    {
        var selectedSet = selected.ToHashSet(StringComparer.Ordinal);
        return new ObservableCollection<StaffPermissionOption>(
        [
            new("editSales", "Edit sales", selectedSet.Contains("editSales")),
            new("inputStock", "Input stock", selectedSet.Contains("inputStock")),
            new("editStock", "Edit stock", selectedSet.Contains("editStock")),
            new("enterExpenses", "Enter expenses", selectedSet.Contains("enterExpenses")),
            new("editExpenses", "Edit expenses", selectedSet.Contains("editExpenses")),
        ]);
    }
}

public sealed class StaffPermissionOption
{
    public StaffPermissionOption(string key, string label, bool isChecked)
    {
        Key = key;
        Label = label;
        IsChecked = isChecked;
    }

    public string Key { get; }
    public string Label { get; }
    public bool IsChecked { get; set; }
}
