using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace EEE.Components.Utility;

public sealed class UtilityNavigationItem : INotifyPropertyChanged
{
    private bool _isActive;
    private string _notificationBadgeText = string.Empty;
    private ImageSource? _navIcon;

    public string Name { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Route { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public ImageSource? NavIcon
    {
        get => _navIcon;
        set
        {
            if (Equals(_navIcon, value))
                return;
            _navIcon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NavIcon)));
        }
    }
    public ICommand? Command { get; set; }
    public string NotificationBadgeText
    {
        get => _notificationBadgeText;
        set
        {
            if (string.Equals(_notificationBadgeText, value, StringComparison.Ordinal))
                return;
            _notificationBadgeText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NotificationBadgeText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNotificationBadge)));
        }
    }
    public bool HasNotificationBadge => !string.IsNullOrEmpty(NotificationBadgeText);

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive != value)
            {
                _isActive = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class BatchObservableCollection<T> : ObservableCollection<T>
{
    private int _updateDepth;
    private bool _hasChanges;

    public void BeginUpdate() => _updateDepth++;

    public void EndUpdate()
    {
        if (_updateDepth == 0)
            throw new InvalidOperationException("EndUpdate must match a preceding BeginUpdate.");
        if (--_updateDepth != 0 || !_hasChanges)
            return;

        _hasChanges = false;
        base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        base.OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        base.OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }

    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        if (_updateDepth > 0)
        {
            _hasChanges = true;
            return;
        }
        base.OnCollectionChanged(e);
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (_updateDepth > 0)
        {
            _hasChanges = true;
            return;
        }
        base.OnPropertyChanged(e);
    }
}

public static class NavigationIconSource
{
    private static readonly ConcurrentDictionary<string, ImageSource> Cache = new(StringComparer.Ordinal);

    public static ImageSource Get(string assetName) =>
        Cache.GetOrAdd(assetName, static name => ImageSource.FromFile(GetFileName(name)));

    private static string GetFileName(string assetName)
    {
#if WINDOWS
        return $"{assetName}.scale-100.png";
#else
        return $"{assetName}.png";
#endif
    }
}

public sealed class SocialLink
{
    public string Name { get; set; } = string.Empty;
    public string Uri { get; set; } = string.Empty;
    public string IconText { get; set; } = string.Empty;
    public string IconData { get; set; } = string.Empty;
    public string IconImage { get; set; } = string.Empty;
    public bool HasImageIcon => !string.IsNullOrWhiteSpace(IconImage);
    public bool HasVectorIcon => !string.IsNullOrWhiteSpace(IconData);
}

public sealed class ContactMessage
{
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Category { get; set; } = "suggestion";
    public string Message { get; set; } = string.Empty;
    [JsonPropertyName("emailto")]
    public string EmailTo { get; set; } = string.Empty;
}

