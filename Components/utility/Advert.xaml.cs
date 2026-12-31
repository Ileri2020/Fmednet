using System.Collections.ObjectModel;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Input;
using EEE.Components.UI;

namespace EEE.Components.Utility;

public partial class Advert : ContentView
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public static readonly BindableProperty ApiBaseUrlProperty = BindableProperty.Create(nameof(ApiBaseUrl), typeof(string), typeof(Advert), string.Empty);
    public static readonly BindableProperty EndpointUrlProperty = BindableProperty.Create(nameof(EndpointUrl), typeof(string), typeof(Advert), "api/advertexts");
    public static readonly BindableProperty IsAdminProperty = BindableProperty.Create(nameof(IsAdmin), typeof(bool), typeof(Advert), false, propertyChanged: OnAdminChanged);
    public static readonly BindableProperty IsEditingProperty = BindableProperty.Create(nameof(IsEditing), typeof(bool), typeof(Advert), false, propertyChanged: OnEditorStateChanged);
    public static readonly BindableProperty NewTextProperty = BindableProperty.Create(nameof(NewText), typeof(string), typeof(Advert), string.Empty);
    public static readonly BindableProperty IsLoadingProperty = BindableProperty.Create(nameof(IsLoading), typeof(bool), typeof(Advert), false, propertyChanged: OnLoadingChanged);
    public static readonly BindableProperty CanModifyProperty = BindableProperty.Create(nameof(CanModify), typeof(bool), typeof(Advert), true);
    public static readonly BindableProperty HasActiveAdvertsProperty = BindableProperty.Create(nameof(HasActiveAdverts), typeof(bool), typeof(Advert), false);
    public static readonly BindableProperty HasStatusProperty = BindableProperty.Create(nameof(HasStatus), typeof(bool), typeof(Advert), false);
    public static readonly BindableProperty StatusMessageProperty = BindableProperty.Create(nameof(StatusMessage), typeof(string), typeof(Advert), string.Empty);

    private IDisposable? _rotationRegistration;
    private bool _startupLoadPending;

    public Advert()
    {
        InitializeComponent();
        Adverts = [];
        ActiveAdverts = [];
        OpenEditorCommand = new Command(() => IsEditing = true, () => IsAdmin && !IsLoading);
        CloseEditorCommand = new Command(() => IsEditing = false);
        AddCommand = new Command(async () => await AddAsync(), () => CanModify);
        RefreshCommand = new Command(async () => await LoadAsync(), () => CanModify);
        SaveCommand = new Command<AdvertText>(async advert => await SaveAsync(advert), advert => CanModify && advert is not null);
        DeleteCommand = new Command<AdvertText>(async advert => await DeleteAsync(advert), advert => CanModify && advert is not null);
        Loaded += async (_, _) =>
        {
            if (AppShell.Current?.SharedLayout.IsStartupPreparing == true)
            {
                _startupLoadPending = true;
                return;
            }
            await LoadAsync();
        };
        Unloaded += (_, _) => StopRotation();
    }

    public string ApiBaseUrl { get => (string)GetValue(ApiBaseUrlProperty); set => SetValue(ApiBaseUrlProperty, value); }
    public string EndpointUrl { get => (string)GetValue(EndpointUrlProperty); set => SetValue(EndpointUrlProperty, value); }
    public bool IsAdmin { get => (bool)GetValue(IsAdminProperty); set => SetValue(IsAdminProperty, value); }
    public bool IsEditing { get => (bool)GetValue(IsEditingProperty); private set => SetValue(IsEditingProperty, value); }
    public string NewText { get => (string)GetValue(NewTextProperty); set => SetValue(NewTextProperty, value); }
    public bool IsLoading { get => (bool)GetValue(IsLoadingProperty); private set => SetValue(IsLoadingProperty, value); }
    public bool CanModify { get => (bool)GetValue(CanModifyProperty); private set => SetValue(CanModifyProperty, value); }
    public bool HasActiveAdverts { get => (bool)GetValue(HasActiveAdvertsProperty); private set => SetValue(HasActiveAdvertsProperty, value); }
    public bool HasNoActiveAdverts => !HasActiveAdverts;
    public bool CanShowEditButton => IsAdmin && !IsEditing;
    public bool CanShowEditor => IsAdmin && IsEditing;
    public bool HasStatus { get => (bool)GetValue(HasStatusProperty); private set => SetValue(HasStatusProperty, value); }
    public string StatusMessage { get => (string)GetValue(StatusMessageProperty); private set => SetValue(StatusMessageProperty, value); }
    public ObservableCollection<AdvertText> Adverts { get; }
    public ObservableCollection<AdvertText> ActiveAdverts { get; }
    public ICommand OpenEditorCommand { get; }
    public ICommand CloseEditorCommand { get; }
    public ICommand AddCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public event Action<object?, Exception>? OperationFailed;

    internal void LoadAfterStartup()
    {
        if (!_startupLoadPending)
            return;

        _startupLoadPending = false;
        _ = LoadAsync();
    }

    private static void OnLoadingChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (Advert)bindable;
        control.CanModify = !(bool)newValue;
        control.OnPropertyChanged(nameof(CanShowEditButton));
        (control.OpenEditorCommand as Command)?.ChangeCanExecute();
        (control.AddCommand as Command)?.ChangeCanExecute();
        (control.RefreshCommand as Command)?.ChangeCanExecute();
        (control.SaveCommand as Command<AdvertText>)?.ChangeCanExecute();
        (control.DeleteCommand as Command<AdvertText>)?.ChangeCanExecute();
    }

    private static void OnAdminChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (Advert)bindable;
        if (!(bool)newValue)
            control.IsEditing = false;
        control.OnPropertyChanged(nameof(CanShowEditButton));
        control.OnPropertyChanged(nameof(CanShowEditor));
        (control.OpenEditorCommand as Command)?.ChangeCanExecute();
    }

    private static void OnEditorStateChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var control = (Advert)bindable;
        control.OnPropertyChanged(nameof(CanShowEditButton));
        control.OnPropertyChanged(nameof(CanShowEditor));
        control.UpdateRotation();
    }

    private async Task LoadAsync()
    {
        if (IsLoading)
            return;
        IsLoading = true;
        HasStatus = false;
        try
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, EndpointUrl);
            using var response = await UtilityApi.SendAsync(HttpMethod.Get, uri, (object?)null);
            var values = await UtilityApi.ReadJsonAsync<List<AdvertText>>(response.Content, JsonOptions);
            if (values is null)
                throw new JsonException("The advertisement endpoint returned an empty or invalid response.");
            Adverts.Clear();
            foreach (var advert in values.OrderBy(item => item.Order))
                Adverts.Add(advert);
            RefreshActiveAdverts();
            HasStatus = false;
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

    private async Task AddAsync()
    {
        if (string.IsNullOrWhiteSpace(NewText))
        {
            SetStatus("Enter advertisement text before adding.");
            return;
        }
        await RunAdminOperationAsync(async () =>
        {
            var advert = new AdvertText { Text = NewText.Trim(), Order = Adverts.Count, Active = true };
            using var response = await UtilityApi.SendAsync(HttpMethod.Post, UtilityApi.CreateUri(ApiBaseUrl, EndpointUrl), advert);
            var created = await UtilityApi.ReadJsonAsync<AdvertText>(response.Content, JsonOptions);
            if (created is null || string.IsNullOrWhiteSpace(created.Id))
                throw new JsonException("The advertisement API did not return the created record.");
            Adverts.Add(created);
            NewText = string.Empty;
            RefreshActiveAdverts();
            SetStatus("Advertisement added.");
        });
    }

    private async Task SaveAsync(AdvertText? advert)
    {
        if (advert is null || string.IsNullOrWhiteSpace(advert.Id))
        {
            SetStatus("The selected advertisement has no valid ID.");
            return;
        }
        await RunAdminOperationAsync(async () =>
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, $"{EndpointUrl.TrimEnd('/')}/{Uri.EscapeDataString(advert.Id)}");
            using var response = await UtilityApi.SendAsync(HttpMethod.Put, uri, advert);
            RefreshActiveAdverts();
            SetStatus("Advertisement updated.");
        });
    }

    private async Task DeleteAsync(AdvertText? advert)
    {
        if (advert is null || string.IsNullOrWhiteSpace(advert.Id))
        {
            SetStatus("The selected advertisement has no valid ID.");
            return;
        }
        await RunAdminOperationAsync(async () =>
        {
            var uri = UtilityApi.CreateUri(ApiBaseUrl, $"{EndpointUrl.TrimEnd('/')}/{Uri.EscapeDataString(advert.Id)}");
            using var response = await UtilityApi.SendAsync(HttpMethod.Delete, uri, (object?)null);
            Adverts.Remove(advert);
            RefreshActiveAdverts();
            SetStatus("Advertisement deleted.");
        });
    }

    private async Task RunAdminOperationAsync(Func<Task> operation)
    {
        if (!IsAdmin)
        {
            SetStatus("Administrator access is required.");
            return;
        }
        if (IsLoading)
            return;
        IsLoading = true;
        HasStatus = false;
        try
        {
            await operation();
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

    private void RefreshActiveAdverts()
    {
        ActiveAdverts.Clear();
        foreach (var advert in Adverts.Where(item => item.Active).OrderBy(item => item.Order))
            ActiveAdverts.Add(advert);
        HasActiveAdverts = ActiveAdverts.Count > 0;
        OnPropertyChanged(nameof(HasNoActiveAdverts));
        AdvertCarousel.Position = 0;
        UpdateRotation();
    }

    private void UpdateRotation()
    {
        if (IsEditing || ActiveAdverts.Count < 2)
        {
            StopRotation();
            return;
        }

        _rotationRegistration ??= AutoplayScheduler.Register(
            TimeSpan.FromSeconds(5),
            () =>
            {
                if (ActiveAdverts.Count > 1)
                    AdvertCarousel.Position = (AdvertCarousel.Position + 1) % ActiveAdverts.Count;
                return Task.CompletedTask;
            });
    }

    private void StopRotation()
    {
        _rotationRegistration?.Dispose();
        _rotationRegistration = null;
    }

    private void SetStatus(string message)
    {
        StatusMessage = message;
        HasStatus = true;
    }
}
