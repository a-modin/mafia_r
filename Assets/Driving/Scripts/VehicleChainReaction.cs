namespace Driving
{
    // Independent of Unity's scene and the normal smoke/fire progression.
    internal sealed class VehicleChainReaction
    {
        internal const float MaxGap = .5f;
        float explosionAt = float.PositiveInfinity;
        internal bool Pending => !float.IsPositiveInfinity(explosionAt);

        internal bool TrySchedule(float gap, float chanceRoll, float now, float delayRoll)
        {
            if (Pending || !float.IsFinite(gap) || gap < 0f || gap > MaxGap ||
                !float.IsFinite(chanceRoll) || chanceRoll < 0f || chanceRoll >= .9f ||
                !float.IsFinite(now) || !float.IsFinite(delayRoll)) return false;
            float delay = .25f + .5f * System.Math.Max(0f, System.Math.Min(1f, delayRoll));
            explosionAt = now + delay;
            return true;
        }

        internal bool IsDue(float now) => Pending && now >= explosionAt;
        internal void Clear() => explosionAt = float.PositiveInfinity;
    }
}
