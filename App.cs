using Android.App;
using Android.Content;
using AppModel = Microsoft.Maui.ApplicationModel;
using Colors = Microsoft.Maui.Graphics.Colors;

namespace SpotifyGestures;

public sealed class App : Microsoft.Maui.Controls.Application
{
    protected override Microsoft.Maui.Controls.Window CreateWindow(IActivationState? state)
        => new(new ControlPage());
}

internal sealed class ControlPage : ContentPage
{
    private static readonly Color Ink=Color.FromArgb("#F1F5F2"), Muted=Color.FromArgb("#B1BDB8"), Green=Color.FromArgb("#85E7AC");
    private readonly Label status=new() {FontSize=17,TextColor=Green};
    private readonly Label last=new() {FontSize=14,TextColor=Muted};
    private readonly Button toggle=new() {CornerRadius=14,HeightRequest=54,FontSize=17,FontAttributes=FontAttributes.Bold};
    private IDispatcherTimer? timer;
    private bool requesting;
    public ControlPage() {
        BackgroundColor=Color.FromArgb("#101815");
        var layout=new VerticalStackLayout {Padding=new Thickness(24,32),Spacing=14};
        layout.Add(new Label {Text="Spotify Gestures",FontSize=32,FontAttributes=FontAttributes.Bold,TextColor=Ink});
        layout.Add(new Label {Text="Włącz muzykę w Spotify lub YouTube Music, a potem pokaż gest przedniej kamerze.",TextColor=Muted,FontSize=16});
        layout.Add(status);layout.Add(toggle);layout.Add(last);
        layout.Add(new Label {Text="Gesty jednej dłoni",FontSize=21,TextColor=Ink,FontAttributes=FontAttributes.Bold,Margin=new Thickness(0,12,0,0)});
        foreach(var (title,body) in new[] {
            ("Odtwórz / pauza","Wyprostuj cztery palce i schowaj kciuk w stronę środka dłoni."),
            ("Następny / poprzedni","Pokaż L (wskazujący w górę, kciuk w bok) prawą lub lewą dłonią, by przejść dalej. Wskaż w swoje lewo, by wrócić."),
            ("Głośność","Skieruj wyprostowany wskazujący i środkowy razem w górę, by podgłośnić, lub w dół, by ściszyć.") }) {
            layout.Add(new Label {Text=title,TextColor=Ink,FontSize=16,FontAttributes=FontAttributes.Bold});
            layout.Add(new Label {Text=body,TextColor=Muted,FontSize=15});
        }
        layout.Add(new Label {Text="Przytrzymaj gest przez chwilę. Przed kolejnym poleceniem rozluźnij dłoń.",TextColor=Muted,FontSize=14});
        Content=new ScrollView {Content=layout};
        toggle.Clicked+=async (_,_)=>{
            if(GestureService.Running) {
                var ctx=Android.App.Application.Context;
                ctx.StartService(new Intent(ctx,typeof(GestureService)).SetAction(GestureService.Disable));
            } else await StartCamera();
        };
        Refresh();
    }
    protected override void OnAppearing() {
        base.OnAppearing();
        timer??=Dispatcher.CreateTimer();
        timer.Interval=TimeSpan.FromMilliseconds(350);timer.Tick+=Tick;timer.Start();Refresh();
    }
    protected override void OnDisappearing() {
        if(timer!=null){timer.Stop();timer.Tick-=Tick;}
        base.OnDisappearing();
    }
    private void Tick(object? sender,EventArgs e) {
        Refresh();
        if(MainActivity.ResumeRequested) {
            MainActivity.ResumeRequested=false;
            if(!GestureService.Running) _=StartCamera();
        }
    }
    private void Refresh() {
        status.Text=GestureService.Status;last.Text=GestureService.Last.Length==0?"":"Ostatni gest · "+GestureService.Last;
        last.IsVisible=last.Text.Length>0;
        toggle.Text=GestureService.Running?"Wyłącz sterowanie":"Włącz sterowanie";
        toggle.BackgroundColor=GestureService.Running?Color.FromArgb("#34483E"):Green;
        toggle.TextColor=GestureService.Running?Ink:Color.FromArgb("#102017");
    }
    private async Task StartCamera() {
        if(requesting || GestureService.Running)return;
        requesting=true;toggle.IsEnabled=false;
        try {
            if(await AppModel.Permissions.RequestAsync<AppModel.Permissions.Camera>()!=AppModel.PermissionStatus.Granted) {
                GestureService.Status="Włącz dostęp do kamery w ustawieniach aplikacji.";return;
            }
            if(OperatingSystem.IsAndroidVersionAtLeast(33) &&
               await AppModel.Permissions.RequestAsync<AppModel.Permissions.PostNotifications>()!=AppModel.PermissionStatus.Granted) {
                GestureService.Status="Zezwól na powiadomienia, aby sterować kamerą w tle.";return;
            }
            var activity=AppModel.Platform.CurrentActivity ?? throw new InvalidOperationException("Otwórz aplikację ponownie.");
            activity.StartForegroundService(new Intent(activity,typeof(GestureService)).SetAction(GestureService.Enable));
        } catch(Exception ex){GestureService.Status=ex.Message;}
        finally{requesting=false;toggle.IsEnabled=true;Refresh();}
    }
}