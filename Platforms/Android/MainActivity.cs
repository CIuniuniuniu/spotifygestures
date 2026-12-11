using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Microsoft.Maui;

namespace SpotifyGestures;

[Activity(Theme="@style/Maui.MainTheme",MainLauncher=true,Exported=true,LaunchMode=LaunchMode.SingleTop,ConfigurationChanges=
    ConfigChanges.ScreenSize|ConfigChanges.Orientation|ConfigChanges.UiMode|ConfigChanges.ScreenLayout|ConfigChanges.SmallestScreenSize|ConfigChanges.Density)]
public sealed class MainActivity : MauiAppCompatActivity
{
    internal static bool ResumeRequested;
    protected override void OnCreate(Bundle? state) {
        base.OnCreate(state);if(Intent?.Action==GestureService.Resume)ResumeRequested=true;
    }
    protected override void OnNewIntent(Intent? intent) {
        base.OnNewIntent(intent);if(intent?.Action==GestureService.Resume)ResumeRequested=true;
    }
}