using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Media;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Camera = Android.Hardware.Camera;
using StreamType = Android.Media.Stream;

namespace SpotifyGestures;

[Service(Exported=false, ForegroundServiceType=ForegroundService.TypeCamera)]
public sealed class GestureService : Service
{
    internal const string Enable="pl.kamil.spotifygestures.ENABLE", Disable="pl.kamil.spotifygestures.DISABLE";
    internal const string Resume="pl.kamil.spotifygestures.RESUME";
    const int NotificationId=147;
    const string Channel="gesture_camera";
    internal static volatile bool Running;
    internal static volatile string Status="Gotowe do uruchomienia";
    internal static volatile string Last="";
    private static readonly SemaphoreSlim CameraAccess=new(1,1);
    private bool ownsCamera;
    private HandlerThread? thread;
    private Handler? worker;
    private Camera? camera;
    private SurfaceTexture? texture;
    private Preview? callback;
    private HandTracker? tracker;
    private int generation, width, height, sensorRotation;
    private volatile bool enabled;
    private GestureEngine engine=new();
    private long lastFrame;
    private NotificationManager Manager=>(NotificationManager)GetSystemService(NotificationService)!;
    public override IBinder? OnBind(Intent? intent)=>null;
    public override StartCommandResult OnStartCommand(Intent? intent,StartCommandFlags flags,int startId) {
        if(intent?.Action==Disable) { Pause("Wstrzymano · kamera wyłączona");return StartCommandResult.NotSticky; }
        if(enabled) return StartCommandResult.NotSticky;
        using var channel=new NotificationChannel(Channel,"Sterowanie gestami",NotificationImportance.Low);
        Manager.CreateNotificationChannel(channel);
        Status="Uruchamianie kamery…";
        StartForeground(NotificationId,Notice(Status,true),ForegroundService.TypeCamera);
        enabled=Running=true;Last="";int id=++generation;
        thread=new HandlerThread("GestureCamera");thread.Start();worker=new Handler(thread.Looper!);
        worker.Post(()=>Open(id));
        return StartCommandResult.NotSticky;
    }
    private Notification Notice(string message,bool active) {
        var open=new Intent(this,typeof(MainActivity)).AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var resume=new Intent(open).SetAction(Resume);
        var stop=new Intent(this,typeof(GestureService)).SetAction(Disable);
        const PendingIntentFlags flags=PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent;
        return new Notification.Builder(this,Channel)
            .SetSmallIcon(Android.Resource.Drawable.IcMediaPlay)
            .SetContentTitle("Spotify Gestures").SetContentText(message)
            .SetOnlyAlertOnce(true).SetOngoing(active).SetShowWhen(false)
            .SetContentIntent(PendingIntent.GetActivity(this,1,open,flags))
            .AddAction(new Notification.Action.Builder(null,"Włącz",PendingIntent.GetActivity(this,2,resume,flags)).Build())
            .AddAction(new Notification.Action.Builder(null,"Wyłącz",PendingIntent.GetService(this,3,stop,flags)).Build()).Build();
    }
    private void Open(int id) {
        try {
            if(!enabled) return;
            CameraAccess.Wait();ownsCamera=true;
            if(!enabled)return;
            tracker=new HandTracker(Assets!);
            if(!enabled) return;
            using var info=new Camera.CameraInfo();
            int front=-1;
            for(int i=0;i<Camera.NumberOfCameras;i++) {
                Camera.GetCameraInfo(i,info);
                if(info.Facing==Android.Hardware.CameraFacing.Front) {front=i;break;}
            }
            if(front<0) throw new InvalidOperationException("Brak przedniej kamery.");
            sensorRotation=info.Orientation;
            camera=Camera.Open(front) ?? throw new InvalidOperationException("Kamera jest zajęta.");
            using var p=camera.GetParameters()!;
            var size=p.SupportedPreviewSizes!.OrderBy(s=>Math.Abs(s.Width-640)+Math.Abs(s.Height-480)).First();
            width=size.Width;height=size.Height;
            p.SetPreviewSize(width,height);p.PreviewFormat=ImageFormatType.Nv21;
            camera.SetParameters(p);
            texture=new SurfaceTexture(0);camera.SetPreviewTexture(texture);
            callback=new Preview(this,id);camera.SetErrorCallback(callback);
            camera.SetPreviewCallbackWithBuffer(callback);camera.AddCallbackBuffer(new byte[width*height*3/2]);
            camera.StartPreview();
            MainThread.BeginInvokeOnMainThread(()=>{
                if(enabled && id==generation) {Status="Nasłuchuję gestów";Manager.Notify(NotificationId,Notice(Status,true));}
            });
        } catch(Exception e) { Fail(e,id); }
    }
    private sealed class Preview(GestureService service,int id) : Java.Lang.Object,Camera.IPreviewCallback,Camera.IErrorCallback {
        public void OnPreviewFrame(byte[]? data,Camera? source) {
            if(data is null || source is null || !service.enabled) return;
            try { service.Frame(data,id); if(service.enabled)source.AddCallbackBuffer(data); }
            catch(Exception e) { service.Fail(e,id); }
        }
        public void OnError(Android.Hardware.CameraError error,Camera? camera)=>service.Fail(new InvalidOperationException($"Przerwano obraz z kamery ({error})."),id);
    }
    private void Frame(byte[] bytes,int id) {
        long now=SystemClock.ElapsedRealtime();
        if(now-lastFrame<90 || tracker is null) return;
        lastFrame=now;
        var window=GetSystemService(WindowService)!.JavaCast<IWindowManager>();
        int rotation=(sensorRotation+90*(int)(window.DefaultDisplay?.Rotation ?? SurfaceOrientation.Rotation0))%360;
        var points=tracker.Detect(bytes,width,height,rotation);
        var pose=points is null ? Pose.Neutral : HandPoseClassifier.Classify(points);
        var command=engine.Update(pose,TimeSpan.FromMilliseconds(now));
        if(command is not null) MainThread.BeginInvokeOnMainThread(()=>{
            if(enabled && id==generation) {
                try { Last=SendMedia(this,command.Value); }
                catch(Exception e) { Fail(e,id); }
            }
        });
    }
    internal static string SendMedia(Context context,Command command) {
        var audio=(AudioManager)context.GetSystemService(AudioService)!;
        if(command is Command.Louder or Command.Quieter)
            audio.AdjustStreamVolume(StreamType.Music,command==Command.Louder ? Adjust.Raise:Adjust.Lower,VolumeNotificationFlags.ShowUi);
        else {
            Keycode key=command switch {Command.NextTrack=>Keycode.MediaNext,Command.PreviousTrack=>Keycode.MediaPrevious,_=>Keycode.MediaPlayPause};
            long t=SystemClock.UptimeMillis();
            using var down=new KeyEvent(t,t,KeyEventActions.Down,key,0);
            using var up=new KeyEvent(t,t,KeyEventActions.Up,key,0);
            audio.DispatchMediaKeyEvent(down);audio.DispatchMediaKeyEvent(up);
        }
        return command switch {Command.Louder=>"Głośniej",Command.Quieter=>"Ciszej",Command.NextTrack=>"Następny utwór",Command.PreviousTrack=>"Poprzedni utwór",_=>"Odtwórz / pauza"};
    }
    private void Fail(Exception e,int id) {
        Android.Util.Log.Error("SpotifyGestures",e.ToString());
        MainThread.BeginInvokeOnMainThread(()=>{ if(enabled && id==generation) Pause("Błąd: "+e.Message); });
    }
    private void Pause(string message) {
        enabled=Running=false;++generation;Status=message;
        StopForeground(StopForegroundFlags.Remove);
        Manager.Notify(NotificationId,Notice(message,false));StopSelf();
    }
    public override void OnDestroy() {
        enabled=Running=false;
        var handler=worker;var loop=thread;
        handler?.Post(()=>{
            try { camera?.SetPreviewCallbackWithBuffer(null);camera?.StopPreview(); }
            catch(Java.Lang.RuntimeException) { }
            finally {
                camera?.Release();camera?.Dispose();camera=null;
                texture?.Release();texture?.Dispose();callback?.Dispose();tracker?.Dispose();tracker=null;
                if(ownsCamera){CameraAccess.Release();ownsCamera=false;}
                loop?.QuitSafely();
            }
        });
        base.OnDestroy();
    }
}
