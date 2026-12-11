using System.Numerics;
using Android.Content.Res;

namespace SpotifyGestures;

internal readonly record struct Crop(Vector2 Center, float Side, float Angle)
{
    public Vector2 Right => new(MathF.Cos(Angle), MathF.Sin(Angle));
    public Vector2 Down => new(-MathF.Sin(Angle), MathF.Cos(Angle));
    public Vector2 Map(Vector2 uv) => Center + Side * ((uv.X - .5f) * Right + (uv.Y - .5f) * Down);
}

internal sealed class HandTracker : IDisposable
{
    private readonly NeuralModel palm, joints;
    private static readonly int[] PalmJoints=[0,1,2,3,5,6,9,10,13,14,17,18];
    private Crop? tracking;
    private int searchPass;
    internal float PalmLogit { get; private set; }
    internal float HandPresence { get; private set; }
    public HandTracker(AssetManager assets) {
        palm=new NeuralModel(assets.Open("hand_detector.gnn"));
        try { joints=new NeuralModel(assets.Open("hand_landmarks_detector.gnn")); }
        catch { palm.Dispose(); throw; }
    }
    // Camera1 exposes unmirrored NV21. The network runs in sensor pixels. Only
    // display-space landmarks are rotated and reflected, once, before classification.
    public Vector2[]? Detect(byte[] nv21, int w, int h, int rotation) {
        Crop? crop=tracking;
        if (crop is null) {
            float side=Math.Max(w,h);
            int searchOffset=(searchPass++%3) switch {1=>90,2=>-90,_=>0};
            float angle=(searchOffset-rotation)*MathF.PI/180;
            var letterbox=new Crop(new(w/2f,h/2f),side,angle);
            Sample(nv21,w,h,letterbox,palm.Input,192);
            palm.Run();
            float[] scores=palm.Outputs[1], boxes=palm.Outputs[0];
            int best=0;
            for(int i=1;i<scores.Length;i++) if(scores[i]>scores[best]) best=i;
            PalmLogit=scores[best];
            const float candidateLogit=-.75f;
            if(PalmLogit<candidateLogit) return null;
            Vector2 Anchor(int i) {
                int grid=i<1152?24:12,cell=i<1152?i/2:(i-1152)/6;
                return new Vector2((cell%grid+.5f)*192/grid,(cell/grid+.5f)*192/grid);
            }
            Vector2 Pair(int i,int field)=>new(boxes[18*i+field],boxes[18*i+field+1]);
            Vector2 center=Anchor(best)+Pair(best,0), size=Pair(best,2);
            Vector2 meanCenter=default,meanSize=default,meanWrist=default,meanMiddle=default;
            float sum=0;
            for(int i=0;i<scores.Length;i++) {
                if(scores[i]<candidateLogit) continue;
                Vector2 anchor=Anchor(i), c=anchor+Pair(i,0), s=Pair(i,2);
                Vector2 overlap=Vector2.Max(Vector2.Zero,Vector2.Min(center+size/2,c+s/2)-Vector2.Max(center-size/2,c-s/2));
                float area=overlap.X*overlap.Y;
                if(area<.3f*(size.X*size.Y+s.X*s.Y-area)) continue;
                float weight=1/(1+MathF.Exp(-scores[i]));sum+=weight;
                meanCenter+=weight*c;meanSize+=weight*s;
                meanWrist+=weight*(anchor+Pair(i,4));meanMiddle+=weight*(anchor+Pair(i,8));
            }
            if(sum<=0)return null;
            Vector2 ToImage(Vector2 p)=>letterbox.Map(p/(sum*192));
            Vector2 wrist=ToImage(meanWrist),middle=ToImage(meanMiddle);
            float direction=MathF.Atan2(middle.Y-wrist.Y,middle.X-wrist.X)+MathF.PI/2;
            float boxWidth=side*meanSize.X/(sum*192),boxHeight=side*meanSize.Y/(sum*192);
            if(Math.Min(boxWidth,boxHeight)<5) return null;
            var palmBox=new Crop(ToImage(meanCenter),Math.Max(boxWidth,boxHeight)*2.6f,direction);
            crop=palmBox with { Center=palmBox.Center-.5f*boxHeight*palmBox.Down };
        }
        var roi=crop.Value;
        Sample(nv21,w,h,roi,joints.Input,224);
        joints.Run();
        HandPresence=joints.Outputs[1][0];
        if(HandPresence<.5f) { tracking=null;return null; }
        searchPass=0;
        float[] xyz=joints.Outputs[0];
        var points=new Vector2[21];
        for(int i=0;i<21;i++) points[i]=roi.Map(new Vector2(xyz[3*i],xyz[3*i+1])/224f);
        Vector2 axis=(points[5]+2*points[9]+points[13])/4-points[0];
        var next=new Crop(Vector2.Zero,1,MathF.Atan2(axis.Y,axis.X)+MathF.PI/2);
        Vector2 right=next.Right,down=next.Down;
        float x0=float.MaxValue,x1=float.MinValue,y0=x0,y1=x1;
        foreach(int index in PalmJoints) {
            var point=points[index];
            float x=Vector2.Dot(point,right),y=Vector2.Dot(point,down);
            x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);
        }
        tracking=next with { Center=(x0+x1)*.5f*right+((y0+y1)*.5f-.1f*(y1-y0))*down, Side=2*Math.Max(x1-x0,y1-y0) };
        for(int i=0;i<points.Length;i++) {
            var p=points[i];
            points[i]=rotation switch {90=>new(p.Y,p.X),180=>new(p.X,h-p.Y),270=>new(h-p.Y,w-p.X),_=>new(w-p.X,p.Y)};
        }
        return points;
    }
    private static void Sample(byte[] data,int w,int h,Crop roi,float[] rgb,int size) {
        Vector2 dx=roi.Right*(roi.Side/size),dy=roi.Down*(roi.Side/size);
        Vector2 start=roi.Center-(size-1)*.5f*(dx+dy);
        int n=0;
        for(int y=0;y<size;y++) {
            Vector2 point=start+y*dy;
            for(int x=0;x<size;x++,point+=dx) {
                int px=(int)MathF.Floor(point.X),py=(int)MathF.Floor(point.Y);
                if((uint)px>=(uint)w || (uint)py>=(uint)h) { rgb[n++]=0;rgb[n++]=0;rgb[n++]=0;continue; }
                int chroma=w*h+(py/2)*w+(px&~1);
                int lum=298*Math.Max(0,data[py*w+px]-16),v=data[chroma]-128,u=data[chroma+1]-128;
                rgb[n++]=Math.Clamp((lum+409*v+128)>>8,0,255)/255f;
                rgb[n++]=Math.Clamp((lum-100*u-208*v+128)>>8,0,255)/255f;
                rgb[n++]=Math.Clamp((lum+516*u+128)>>8,0,255)/255f;
            }
        }
    }
    public void Dispose() { joints.Dispose();palm.Dispose(); }
}
