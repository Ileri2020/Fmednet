using Android.App;
using Android.Content.PM;
using Android.OS;

namespace EEE;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    public override bool DispatchTouchEvent(Android.Views.MotionEvent? e)
    {
        UiIdle.Touch();
        return base.DispatchTouchEvent(e);
    }
}
