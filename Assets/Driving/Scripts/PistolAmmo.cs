using System;

namespace Driving
{
    internal sealed class PistolAmmo
    {
        internal const int Capacity = 8;
        // A magazine keeps its slot even while inserted. No separate reserve counter.
        readonly int[] magazines;
        int inserted = 0, replacement = -1;
        enum Phase { Ready, Remove, Insert, Seat, WaitForSlide, Release, Finish }
        Phase phase;
        float remaining, duration;

        internal bool Chambered { get; private set; } = true;
        internal bool HasMagazine => inserted >= 0;
        internal int InMagazine => HasMagazine ? magazines[inserted] : 0;
        internal int InWeapon => InMagazine + (Chambered ? 1 : 0);
        internal int Total
        {
            get
            {
                int count = Chambered ? 1 : 0;
                foreach (int rounds in magazines) count += rounds;
                return count;
            }
        }
        internal bool Reloading => phase != Phase.Ready;
        internal float Progress => Reloading ? 1f - remaining / duration : 0f;
        internal event Action MagazineSound, ReleaseSound, Removed;
        internal const float RemoveAt = .42f, InsertAt = 1.54f, ReleaseAt = 2.22f;
        internal const float FeedAt = ReleaseAt + .055f;
        internal const float FullDuration = 2.84f, PartialDuration = 2.10f;
        internal float Duration => duration;
        internal float ReloadTime => Reloading ? duration - remaining : 0f;
        internal bool RackSlide { get; private set; }
        internal bool SlideOnly { get; private set; }
        internal float TimeOffset => SlideOnly ? InsertAt : 0f;

        internal PistolAmmo(int spareCount)
        {
            magazines = new int[spareCount + 1];
            Array.Fill(magazines, Capacity);
            magazines[inserted]--; // First round is already in the chamber.
        }

        internal bool TryFire()
        {
            if (Reloading || !Chambered) return false;
            Chambered = false;
            if (InMagazine > 0) Feed();
            else BeginReload();
            return true;
        }

        void Feed()
        {
            magazines[inserted]--;
            Chambered = true;
        }

        internal bool BeginReload()
        {
            if (Reloading) return false;
            RackSlide = !Chambered;
            SlideOnly = RackSlide && InMagazine > 0;
            // Interrupted after insertion: only the slide still needs to close.
            if (SlideOnly)
            {
                phase = Phase.WaitForSlide;
                remaining = duration = FullDuration - InsertAt;
                return true;
            }

            replacement = -1;
            int best = InMagazine;
            for (int i = 0; i < magazines.Length; i++)
            {
                if (i == inserted || magazines[i] <= best) continue;
                replacement = i;
                best = magazines[i];
            }
            if (replacement < 0) return false;
            remaining = duration = Chambered ? PartialDuration : FullDuration;
            phase = Phase.Remove;
            return true;
        }

        internal void Interrupt()
        {
            phase = Phase.Ready;
            replacement = -1;
        }

        // Timed animation markers. Commit only the steps actually reached, even
        // when a slow frame crosses more than one marker.
        internal void Advance(float dt)
        {
            if (!Reloading || dt <= 0f) return;
            remaining -= dt;
            float afterInsert = duration - InsertAt;
            if (phase == Phase.Remove && remaining <= duration - RemoveAt)
            {
                if (HasMagazine) Removed?.Invoke();
                inserted = -1;
                phase = Phase.Insert;
            }
            // The seating click is .28 seconds into the insertion recording.
            if (phase == Phase.Insert && remaining <= afterInsert + .28f)
            {
                MagazineSound?.Invoke();
                phase = Phase.Seat;
            }
            if (phase == Phase.Seat && remaining <= afterInsert)
            {
                inserted = replacement;
                replacement = -1;
                phase = Chambered ? Phase.Finish : Phase.WaitForSlide;
            }
            if (phase == Phase.WaitForSlide && remaining <= FullDuration - ReleaseAt)
            {
                phase = Phase.Release;
                ReleaseSound?.Invoke();
            }
            if (phase == Phase.Release && remaining <= FullDuration - FeedAt)
            {
                Feed();
                phase = Phase.Finish;
            }
            if (remaining <= 0f) phase = Phase.Ready;
        }
    }
}
