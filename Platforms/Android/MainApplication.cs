using Microsoft.Maui;
using Microsoft.Maui.Hosting;
using Android.App;
using Android.Runtime;

namespace SpotifyGestures;

[Application]
public sealed class MainApplication(nint handle, JniHandleOwnership ownership)
    : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() =>
        MauiApp.CreateBuilder().UseMauiApp<App>().Build();
}