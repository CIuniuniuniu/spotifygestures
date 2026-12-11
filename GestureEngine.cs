namespace SpotifyGestures;

public enum Pose { Neutral, PlayPause, Next, Previous, VolumeUp, VolumeDown }
public enum Command { TogglePlayback, NextTrack, PreviousTrack, Louder, Quieter }

public sealed class GestureEngine
{
    private static readonly TimeSpan GestureHold = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan ReleaseHold = TimeSpan.FromMilliseconds(120);
    private Pose previousPose;
    private TimeSpan poseSince;
    private bool latched;

    public Command? Update(Pose pose, TimeSpan now)
    {
        if (pose != previousPose)
        {
            previousPose = pose;
            poseSince = now;
        }

        TimeSpan held = now - poseSince;
        if (pose == Pose.Neutral)
        {
            if (held >= ReleaseHold)
                latched = false;
            return null;
        }

        if (held < GestureHold || latched)
            return null;

        latched = true;
        return pose switch
        {
            Pose.PlayPause => Command.TogglePlayback,
            Pose.Next => Command.NextTrack,
            Pose.Previous => Command.PreviousTrack,
            Pose.VolumeUp => Command.Louder,
            Pose.VolumeDown => Command.Quieter,
            _ => null,
        };
    }
}
