using Android.App;
using Android.Content.PM;
using Android.OS;

namespace ListBench;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode
                           | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
    }

    /// <summary>While the in-app runner works, only the touches it sends itself reach the app.</summary>
    public override bool DispatchTouchEvent(Android.Views.MotionEvent? e)
    {
        if (Benchmarks.BenchRunner.Running && !Benchmarks.BenchRunner.Injecting)
            return true;
        return base.DispatchTouchEvent(e);
    }
}
