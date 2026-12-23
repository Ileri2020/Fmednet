namespace EEE.Components.UI;

public class CachedImage : Image
{
    public static readonly TimeSpan RemoteCacheValidity = TimeSpan.FromDays(36500);

    public CachedImage()
    {
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(Source) && Source is UriImageSource uriSource)
                EnableCache(uriSource);
        };
    }

    public static UriImageSource CreateUriSource(Uri uri)
    {
        var source = new UriImageSource { Uri = uri };
        EnableCache(source);
        return source;
    }

    private static void EnableCache(UriImageSource source)
    {
        source.CachingEnabled = true;
        source.CacheValidity = RemoteCacheValidity;
    }
}
