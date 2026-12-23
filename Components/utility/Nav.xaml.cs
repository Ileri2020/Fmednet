using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Input;

namespace EEE.Components.Utility;

public partial class Nav : ContentView
{
    private const int PrimaryItemLimit = 6;
    private bool _isOverflowOpen;
    public static readonly BindableProperty ItemsProperty =
        BindableProperty.Create(nameof(Items), typeof(ObservableCollection<UtilityNavigationItem>), typeof(Nav),
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is Nav nav)
                {
                    if (oldValue is ObservableCollection<UtilityNavigationItem> oldItems)
                        oldItems.CollectionChanged -= nav.OnItemsCollectionChanged;
                    if (newValue is ObservableCollection<UtilityNavigationItem> newItems)
                        newItems.CollectionChanged += nav.OnItemsCollectionChanged;
                    nav.UpdateActiveStates();
                    nav.RefreshVisibleItems();
                }
            });

    public static readonly BindableProperty CurrentPathProperty =
        BindableProperty.Create(nameof(CurrentPath), typeof(string), typeof(Nav), string.Empty,
            propertyChanged: (bindable, oldValue, newValue) =>
            {
                if (bindable is Nav nav)
                    nav.UpdateActiveStates();
            });

    public Nav()
    {
        PrimaryItems = [];
        OverflowItems = [];
        Items = [];
        NavigateCommand = new Command<UtilityNavigationItem>(async item => await NavigateAsync(item));
        ToggleOverflowCommand = new Command(() => IsOverflowOpen = !IsOverflowOpen);
        InitializeComponent();
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RefreshVisibleItems();
    }

    private void RefreshVisibleItems()
    {
        var items = Items?.ToArray() ?? [];
        SyncItems(PrimaryItems, items.Take(PrimaryItemLimit).ToArray());
        SyncItems(OverflowItems, items.Skip(PrimaryItemLimit).ToArray());
        OnPropertyChanged(nameof(HasOverflowItems));
        OnPropertyChanged(nameof(HasActiveOverflowItem));
        IsOverflowOpen = false;
    }

    private static void SyncItems(ObservableCollection<UtilityNavigationItem> target, UtilityNavigationItem[] source)
    {
        for (var i = 0; i < source.Length; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], source[i])) continue;
            var existing = target.IndexOf(source[i]);
            if (existing >= 0) target.Move(existing, i);
            else target.Insert(i, source[i]);
        }
        while (target.Count > source.Length) target.RemoveAt(target.Count - 1);
    }

    public void UpdateActiveStates()
    {
        if (Items is null)
            return;

        foreach (var item in Items)
        {
            item.IsActive = NavigationUtility.IsActiveRoute(CurrentPath, item.Route);
        }
        OnPropertyChanged(nameof(HasActiveOverflowItem));
    }

    public ObservableCollection<UtilityNavigationItem> Items { get => (ObservableCollection<UtilityNavigationItem>)GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }
    public ObservableCollection<UtilityNavigationItem> PrimaryItems { get; }
    public ObservableCollection<UtilityNavigationItem> OverflowItems { get; }
    public string CurrentPath { get => (string)GetValue(CurrentPathProperty); set => SetValue(CurrentPathProperty, value); }
    public ICommand NavigateCommand { get; }
    public ICommand ToggleOverflowCommand { get; }
    public ImageSource MoreIcon => NavigationIconSource.Get(IsDarkTheme ? "nav_more_dark" : "nav_more");
    public bool IsOverflowOpen { get => _isOverflowOpen; set { if (_isOverflowOpen == value) return; _isOverflowOpen = value; OnPropertyChanged(); } }
    public bool HasOverflowItems => OverflowItems?.Count > 0;
    public bool HasActiveOverflowItem => OverflowItems?.Any(item => item.IsActive) == true;
    public event Action<object?, Exception>? NavigationFailed;

    public void UpdateThemeIcons() => OnPropertyChanged(nameof(MoreIcon));

    private static bool IsDarkTheme => Application.Current is { } app
        && (app.UserAppTheme == AppTheme.Dark
            || (app.UserAppTheme == AppTheme.Unspecified && app.RequestedTheme == AppTheme.Dark));

    private async Task NavigateAsync(UtilityNavigationItem? item)
    {
        if (item is null)
            return;
        IsOverflowOpen = false;

        try
        {
            await NavigationUtility.NavigateAsync(item);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            NavigationFailed?.Invoke(this, exception);
        }
    }
}
