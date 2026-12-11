using System.Numerics;

namespace SpotifyGestures;

public static class HandPoseClassifier
{
    // Landmarks use MediaPipe order, with right/down in the user's preview.
    // Both axes must use the same scale (for example, upright preview pixels).
    public static Pose Classify(IReadOnlyList<Vector2> first, IReadOnlyList<Vector2>? second = null)
    {
        Pose firstPose = ClassifyHand(first);
        Pose secondPose = second is null ? Pose.Neutral : ClassifyHand(second);

        if (firstPose == Pose.Neutral)
            return secondPose;
        if (secondPose == Pose.Neutral || firstPose == secondPose)
            return firstPose;
        return Pose.Neutral;
    }

    private static Pose ClassifyHand(IReadOnlyList<Vector2> hand)
    {
        if (hand.Count != 21 || hand.Any(p => !float.IsFinite(p.X) || !float.IsFinite(p.Y)))
            return Pose.Neutral;

        float scale = Vector2.Distance(hand[0], hand[9]);
        if (scale <= 0.0001f || !Extended(hand, 8, scale))
            return Pose.Neutral;

        bool middleExtended = Extended(hand, 12, scale);
        bool ringExtended = Extended(hand, 16, scale);
        bool littleExtended = Extended(hand, 20, scale);
        if (ringExtended || littleExtended)
            return middleExtended && ringExtended && littleExtended && ThumbTucked(hand, scale)
                ? Pose.PlayPause
                : Pose.Neutral;

        Vector2 indexDirection = hand[8] - hand[5];
        if (middleExtended)
        {
            Vector2 middleDirection = hand[12] - hand[9];
            if (Vector2.Distance(hand[8], hand[12]) > scale * 0.45f
                || !IsVertical(indexDirection, scale) || !IsVertical(middleDirection, scale)
                || Math.Sign(indexDirection.Y) != Math.Sign(middleDirection.Y))
                return Pose.Neutral;
            return indexDirection.Y < 0 ? Pose.VolumeUp : Pose.VolumeDown;
        }

        if (IsVertical(indexDirection, scale) && indexDirection.Y < 0 && ThumbPointsSideways(hand, scale))
            return Pose.Next;

        return indexDirection.X <= -scale * 0.35f && -indexDirection.X >= 1.5f * Math.Abs(indexDirection.Y)
            ? Pose.Previous
            : Pose.Neutral;
    }

    private static bool IsVertical(Vector2 direction, float scale) =>
        Math.Abs(direction.Y) >= scale * 0.35f && Math.Abs(direction.Y) >= 1.5f * Math.Abs(direction.X);

    private static bool Extended(IReadOnlyList<Vector2> hand, int tip, float scale)
    {
        Vector2 baseToJoint = hand[tip - 2] - hand[tip - 3];
        Vector2 jointToTip = hand[tip] - hand[tip - 2];
        float lengthProduct = baseToJoint.Length() * jointToTip.Length();
        return lengthProduct > 0 && Vector2.Dot(baseToJoint, jointToTip) > 0.78f * lengthProduct
            && jointToTip.Length() > scale * 0.20f;
    }

    private static bool ThumbTucked(IReadOnlyList<Vector2> hand, float scale) =>
        Vector2.Distance(hand[4], hand[9]) < scale * 0.7f
        && Vector2.Dot(hand[4] - hand[5], hand[17] - hand[5]) >= -.06f * Vector2.DistanceSquared(hand[17], hand[5]);

    private static bool ThumbPointsSideways(IReadOnlyList<Vector2> hand, float scale)
    {
        Vector2 thumbDirection = hand[4] - hand[2];
        float tipOffset = hand[4].X - hand[5].X;
        float palmDirection = hand[17].X - hand[5].X;
        return Math.Abs(thumbDirection.X) >= scale * 0.30f
            && Math.Abs(thumbDirection.X) >= Math.Abs(thumbDirection.Y)
            && Math.Abs(tipOffset) >= scale * 0.20f
            && Math.Sign(tipOffset) == Math.Sign(thumbDirection.X)
            && tipOffset * palmDirection <= 0;
    }
}