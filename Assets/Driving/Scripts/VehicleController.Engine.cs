using UnityEngine;

namespace Driving
{
    internal enum EngineFault { None, Worn, RichMixture, CoolantLeak, Critical }

    public sealed partial class VehicleController
    {
        const float StallDelay = 3f;
        internal EngineFault Fault { get; private set; }
        internal float Combustion { get; private set; } = 1f;
        float failingSeconds;

        // Traffic gets age-related faults, never a timed stall or a fire on spawn.
        internal void AssignTrafficWear(float roll)
        {
            if (Fault != EngineFault.None) return;
            Fault = roll < .06f ? EngineFault.RichMixture : roll < .20f ? EngineFault.Worn : EngineFault.None;
        }

        internal void ApplyEngineDamage(float damage)
        {
            // The crash model tracks cumulative crush, not individual engine parts.
            var fault = damage >= .5f ? EngineFault.Critical :
                        damage >= .30f ? EngineFault.CoolantLeak :
                        damage >= .12f ? EngineFault.RichMixture :
                        damage >= .04f ? EngineFault.Worn : EngineFault.None;
            if (fault > Fault) Fault = fault;
        }

        internal void RepairEngine()
        {
            Fault = EngineFault.None;
            ResetMisfire();
        }

        void ResetMisfire()
        {
            failingSeconds = 0f;
            Combustion = 1f;
        }

        // The sound, torque and exhaust all follow the same skipped firing cycles.
        void AdvanceMisfire(float dt)
        {
            if (Fault != EngineFault.Critical || !EngineRunning) return;
            failingSeconds += dt;
            float phase = failingSeconds * 21f + .85f * Mathf.Sin(failingSeconds * 9f);
            Combustion = Mathf.SmoothStep(.06f, 1f, Mathf.Clamp01(.55f + Mathf.Sin(phase)));
            if (failingSeconds >= StallDelay) SetEngineRunning(false);
        }

        float EnginePower => Fault switch
        {
            EngineFault.Worn => .95f,
            EngineFault.RichMixture => .85f,
            EngineFault.CoolantLeak => .65f,
            EngineFault.Critical => .45f * Combustion * Mathf.Clamp01(1f - failingSeconds / StallDelay),
            _ => 1f
        };
    }
}
