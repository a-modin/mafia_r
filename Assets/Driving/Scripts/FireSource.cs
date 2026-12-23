using UnityEngine;

namespace Driving
{
    // Each volume owns one source. Positions and lengths are in world metres.
    internal abstract class FireSource
    {
        internal abstract Vector3 Source { get; }
        internal virtual float Cell => .0625f;
        internal virtual float Strength(float clock) => 1f;
        internal virtual float Level(float clock) => -1f;
        internal virtual float Smoke => 1f;
        internal virtual float EmberSmoke => 0f;
        internal virtual float Visibility => 1f;
        internal virtual float Dissipation => 0f;
        internal virtual bool Stationary => false;
        internal virtual bool LocalLight => true;
        internal virtual float LightScale => .5f;
        internal virtual float LightRange => 5.4f;
        internal virtual bool Ignore(Collider col) => false;
        internal virtual bool IsHull(Collider col) => false;
        internal virtual int OpenWindows() => 0;
        internal virtual void Configure(ComputeShader solver) { }
        internal virtual Vector3 Transport(ComputeShader solver, Vector3 shift, Vector3 size) => shift;
        internal virtual void Follow(Transform grid, Light glow, Vector3 size, float level)
        {
            grid.SetPositionAndRotation(Source + Vector3.up*(size.y*.5f-.25f), Quaternion.identity);
        }
    }

    internal sealed class ParkingFireSource : FireSource
    {
        readonly Transform owner;
        readonly Vector3 top;
        internal ParkingFireSource(BoxCollider box)
        {
            owner = box.transform;
            top = box.center + Vector3.up * (box.size.y * .5f);
        }
        internal override Vector3 Source => owner.TransformPoint(top);
        internal override bool Stationary => true;
        internal override float LightScale => 1f;
        internal override Vector3 Transport(ComputeShader solver, Vector3 shift, Vector3 size) => Vector3.zero;
    }

    internal sealed class WheelFireSource : FireSource
    {
        readonly Rigidbody wheel;
        readonly float start = Time.time;
        internal WheelFireSource(Rigidbody wheel) => this.wheel = wheel;
        internal override Vector3 Source => wheel.worldCenterOfMass + Vector3.up*.14f;
        internal override void Configure(ComputeShader solver) => solver.SetFloat("WheelFire", 1f);
        internal override float Strength(float clock) => .75f * (1f - Mathf.InverseLerp(
            EngineFire.WheelBurnSeconds - 2.5f, EngineFire.WheelBurnSeconds - .7f, Time.time - start));
    }
}
