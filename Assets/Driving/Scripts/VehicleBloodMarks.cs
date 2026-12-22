using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    public sealed class VehicleBloodMarks : MonoBehaviour
    {
        // Keep the drawing cost proportional to marked panels, rather than physics callbacks.
        const int BatchSize = 16;
        readonly Dictionary<WalkingPlayer, Impact> impactsInContact = new();
        readonly List<WalkingPlayer> finished = new();
        readonly List<Batch> batches = new();
        MeshFilter[] panels;
        Material material;
        int impacts;

        sealed class Impact
        {
            public WalkerRagdoll ragdoll;
            public float lastContact;
            public float remaining;
            public Vector3 last, normal, sample, sampleNormal;
            public float sampledAt;
            public bool pending, started;
        }

        sealed class Batch
        {
            public MeshFilter panel;
            public MeshRenderer renderer;
            public int slot, count;
            public readonly Vector4[] along = new Vector4[BatchSize];
            public readonly Vector4[] across = new Vector4[BatchSize];
            public readonly Vector4[] depth = new Vector4[BatchSize];
            public readonly MaterialPropertyBlock properties = new();
        }

        internal int Count => impacts;
        internal BoxingBlood Splash { get; private set; }

        internal void TrySplash(WalkingPlayer pedestrian, Vector3 point, Vector3 outward)
        {
            if (!FightSettings.ShowBlood || Random.value >= .25f) return;
            if (!Splash)
            {
                // Keep landed drops fixed in world space as the car drives away.
                var pool = new GameObject("Наезд · капли и пятна");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pool, gameObject.scene);
                Splash = pool.AddComponent<BoxingBlood>();
            }
            Splash.Footprints = pedestrian.GetComponent<SnowFootprints>();
            Splash.EmitVehicleSplash(point, Vector3.ProjectOnPlane(outward, Vector3.up).normalized);
        }

        internal void AddMark(WalkingPlayer pedestrian, Vector3 point, Vector3 outward, float maxLength)
        {
            if (!FightSettings.ShowBlood) return;
            if (!material) material = new Material(Resources.Load<Shader>("VehicleBloodMark"));
            panels ??= GetComponentsInChildren<MeshFilter>(true);
            impactsInContact[pedestrian] = new Impact
            {
                ragdoll = pedestrian.CurrentRagdoll,
                remaining = maxLength,
                lastContact = Time.fixedTime,
                last = transform.InverseTransformPoint(point),
                normal = transform.InverseTransformDirection(outward)
            };
            Stamp(point, point, outward);
            impacts++;
        }

        void OnCollisionEnter(Collision collision) => Sample(collision);
        void OnCollisionStay(Collision collision) => Sample(collision);

        void Sample(Collision collision)
        {
            if (impactsInContact.Count == 0 || !collision.rigidbody) return;
            var pedestrian = collision.rigidbody.GetComponentInParent<WalkingPlayer>();
            if (!pedestrian || !impactsInContact.TryGetValue(pedestrian, out var impact) ||
                pedestrian.CurrentRagdoll != impact.ragdoll) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                var point = transform.InverseTransformPoint(contact.point);
                // All limbs share one short trace. Follow the closest continuation on the car.
                if (impact.pending && (point - impact.last).sqrMagnitude >= (impact.sample - impact.last).sqrMagnitude) continue;
                impact.sample = point;
                impact.sampleNormal = transform.InverseTransformDirection(-contact.normal);
                impact.sampledAt = Time.fixedTime;
                impact.pending = true;
            }
        }

        void FixedUpdate()
        {
            if (!FightSettings.ShowBlood) { Clear(); return; }
            foreach (var pair in impactsInContact)
            {
                var impact = pair.Value;
                if (!pair.Key || pair.Key.CurrentRagdoll != impact.ragdoll ||
                    Time.fixedTime - impact.lastContact > (impact.started ? 2.5f * Time.fixedDeltaTime : .25f))
                {
                    finished.Add(pair.Key);
                    continue;
                }
                if (!impact.pending) continue;
                impact.pending = false;
                impact.started = true;
                impact.lastContact = impact.sampledAt;
                var delta = impact.sample - impact.last;
                float length = delta.magnitude;
                if (length < .025f) continue;
                float used = Mathf.Min(length, impact.remaining);
                var end = impact.last + delta * (used / length);
                // Do not bridge a jump to another contact patch or restart on a distant panel.
                if (length <= .40f && Vector3.Dot(impact.normal, impact.sampleNormal) > .25f)
                    Stamp(transform.TransformPoint(impact.last), transform.TransformPoint(end),
                        transform.TransformDirection(impact.sampleNormal));
                impact.last = end;
                impact.normal = impact.sampleNormal;
                impact.remaining -= used;
                if (impact.remaining <= .0001f) finished.Add(pair.Key);
            }
            foreach (var pedestrian in finished) impactsInContact.Remove(pedestrian);
            finished.Clear();
        }

        void Stamp(Vector3 start, Vector3 end, Vector3 normal)
        {
            var middle = (start + end) * .5f;
            var motion = Vector3.ProjectOnPlane(end - start, normal);
            var direction = motion.sqrMagnitude > .0001f ? motion : Vector3.ProjectOnPlane(-transform.forward, normal);
            if (direction.sqrMagnitude < .0001f) direction = transform.up;
            var rotation = Quaternion.LookRotation(normal, direction.normalized);
            var projection = Matrix4x4.TRS(middle, rotation, Vector3.one).inverse;
            float halfLength = motion.magnitude * .5f + .025f;
            foreach (var panel in panels)
            {
                if (!panel || !panel.sharedMesh || !panel.gameObject.activeInHierarchy ||
                    !panel.transform.IsChildOf(transform) || !panel.TryGetComponent<MeshRenderer>(out var renderer) ||
                    !renderer.enabled || renderer.bounds.SqrDistance(middle) > Mathf.Pow(halfLength + .42f, 2)) continue;
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length && i < panel.sharedMesh.subMeshCount; i++)
                {
                    if (!IsBodywork(panel, slots[i])) continue;
                    var batch = batches.FindLast(b => b.panel == panel && b.slot == i && b.count < BatchSize);
                    if (batch == null)
                    {
                        batch = new Batch { panel = panel, renderer = renderer, slot = i };
                        batches.Add(batch);
                    }
                    var panelToMark = projection * panel.transform.localToWorldMatrix;
                    batch.along[batch.count] = panelToMark.GetRow(1) / halfLength;
                    batch.across[batch.count] = panelToMark.GetRow(0) / .075f;
                    batch.depth[batch.count++] = panelToMark.GetRow(2);
                    batch.properties.SetInt("_StrokeCount", batch.count);
                    batch.properties.SetVectorArray("_Along", batch.along);
                    batch.properties.SetVectorArray("_Across", batch.across);
                    batch.properties.SetVectorArray("_Depth", batch.depth);
                }
            }
        }

        static bool IsBodywork(MeshFilter panel, Material slot)
        {
            if (!slot) return false;
            if (slot.shader.name == "Driving/Vehicle enamel") return true;
            // The VAZ model combines the bumper and its trim with the body and grille meshes.
            if (panel.name == "Body" || panel.name == "Grille")
                return slot.name == "Body Rubber" || slot.name == "Wheel Steel";
            return panel.name.Contains("bumper", System.StringComparison.OrdinalIgnoreCase) &&
                !panel.name.Contains("snow", System.StringComparison.OrdinalIgnoreCase);
        }

        void LateUpdate()
        {
            if (!FightSettings.ShowBlood) { Clear(); return; }
            foreach (var batch in batches)
            {
                if (!batch.panel || !batch.renderer || !batch.renderer.enabled || !batch.panel.gameObject.activeInHierarchy) continue;
                var mesh = batch.panel.sharedMesh;
                if (mesh && batch.slot < mesh.subMeshCount)
                    Graphics.DrawMesh(mesh, batch.panel.transform.localToWorldMatrix, material, batch.panel.gameObject.layer,
                        null, batch.slot, batch.properties, ShadowCastingMode.Off, false);
            }
        }

        internal void Clear()
        {
            impactsInContact.Clear();
            batches.Clear();
            impacts = 0;
            if (!Splash) return;
            if (Application.isPlaying) Destroy(Splash.gameObject);
            else DestroyImmediate(Splash.gameObject);
            Splash = null;
        }

        void OnDestroy()
        {
            Clear();
            if (!material) return;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
    }
}
