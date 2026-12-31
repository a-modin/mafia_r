using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // One slot per selected city lamp. Unity still renders the normal spot shadow
    // map every frame, with its native bias, filtering and dynamic casters.
    internal sealed class LampShadowCache
    {
        internal const int Layer = 30;
        const int Mask = 1 << Layer;
        const LightEvent MergeEvent = LightEvent.AfterShadowMapPass;
        static readonly int Depth = Shader.PropertyToID("_LampDepth");
        readonly List<LampShadowCaster> casters = new();
        readonly List<MeshRenderer> candidates = new();
        readonly Dictionary<Mesh, Hash128> geometry = new();
        readonly List<Hash128> keys = new();
        readonly List<Slot> slots = new();
        readonly RecentDepths recent = new();
        readonly Material material;
        readonly string device;
        float snow;
        Slot baking;
        Task<bool> writing;
        internal int Active { get; private set; }

        internal LampShadowCache()
        {
            if (LayerMask.LayerToName(Layer) != "Lamp shadow casters" || !SystemInfo.supportsAsyncGPUReadback || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat) ||
                !SystemInfo.SupportsTextureFormat(TextureFormat.RFloat) || SystemInfo.graphicsShaderLevel < 45) return;
            var shader = Resources.Load<Shader>("LampShadowDepth");
            if (!shader || !shader.isSupported) return;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            device = SystemInfo.graphicsDeviceType + "|" + SystemInfo.usesReversedZBuffer;
        }

        static bool Eligible(Light light) => light && light.isActiveAndEnabled && light.type == LightType.Spot &&
            light.shadows == LightShadows.Soft && light.shadowCustomResolution is 512 or 1024 &&
            !light.useShadowMatrixOverride && (light.cullingMask | Mask) == -1;

        // Read each native light only once per pass. A single block can
        // contain hundreds of mesh renderers inside the same three volumes.
        readonly List<(Vector3 centre, float radiusSquared)> volumes = new(3);

        internal void SampleVolumes(Light[] lamps)
        {
            volumes.Clear();
            foreach (var lamp in lamps)
            {
                if (!Eligible(lamp)) continue;
                float range = lamp.range;
                volumes.Add((lamp.transform.position, range * range));
            }
        }

        internal bool Near(Bounds bounds)
        {
            foreach (var volume in volumes)
                if (bounds.SqrDistance(volume.centre) <= volume.radiusSquared) return true;
            return false;
        }

        internal static Hash128 LightKey(Light light, float snow)
        {
            var key = new Hash128();
            var pose = light.transform.localToWorldMatrix;
            key.Append(ref pose);
            key.Append(light.spotAngle);
            key.Append(light.range);
            key.Append(light.shadowNearPlane);
            key.Append(light.shadowBias);
            key.Append(light.shadowNormalBias);
            key.Append(light.shadowCustomResolution);
            key.Append(snow);
            return key;
        }

        void Gather(CourtyardObjectEditor city)
        {
            if (volumes.Count == 0) return;
            city.GatherLampCasters(this, candidates);
            geometry.Clear();
            foreach (var r in candidates)
            {
                if (r.shadowCastingMode is not (ShadowCastingMode.On or ShadowCastingMode.ShadowsOnly) ||
                    !r.sharedMaterial || !r.TryGetComponent<MeshFilter>(out var filter)) continue;
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable || mesh.vertexCount == 0) continue;
                if (!geometry.TryGetValue(mesh, out var hash))
                    geometry.Add(mesh, hash = LampShadowCaster.Geometry(mesh));
                casters.Add(new LampShadowCaster(r, filter, hash));
            }
            geometry.Clear();
            candidates.Clear();
        }

        // Sorting makes the persistent key independent of district load order.
        Hash128 Key(Light light)
        {
            keys.Clear();
            Vector3 position = light.transform.position;
            float radius = light.range;
            foreach (var caster in casters)
                if (caster.bounds.SqrDistance(position) <= radius * radius)
                    keys.Add(caster.fingerprint);
            if (keys.Count == 0) return default;
            keys.Sort();
            var key = LightKey(light, snow);
            key.Append(keys);
            return key;
        }

        internal void Tick(CourtyardObjectEditor city, Light[] lamps, bool refresh)
        {
#if UNITY_EDITOR
            using var measureLampCache = DriveMarkers.Measure(DrivePart.LampCache);
#elif UNITY_STANDALONE_WIN
            using var measureLampCache = CityDriveBenchmark.Measure(CityDriveBenchmark.Part.LampCache);
#endif
            if (!material) return;
            if (!city.CanCacheShadows || QualitySettings.shadows == ShadowQuality.Disable)
            {
                Clear();
                return;
            }
            bool weather = snow != city.ShadowSnow;
            refresh |= weather;
            if (refresh) SampleVolumes(lamps);
            snow = city.ShadowSnow;
            for (int i = casters.Count - 1; i >= 0; i--)
            {
                var caster = casters[i];
                if (!weather && caster.Valid && (!refresh || Near(caster.bounds))) continue;
                caster.Release();
                casters.RemoveAt(i);
                if (!refresh) SampleVolumes(lamps);
                refresh = true;
            }
            if (refresh) Gather(city);

            for (int i = slots.Count - 1; i >= 0; i--)
            {
                var slot = slots[i];
                if (Eligible(slot.light) && System.Array.IndexOf(lamps, slot.light) >= 0 &&
                    slot.projection == LightKey(slot.light, snow) &&
                    (!refresh || slot.key == Key(slot.light))) continue;
                Release(slot, retain: !weather);
                slots.RemoveAt(i);
            }
            foreach (var light in lamps)
            {
                if (!Eligible(light) || light.cullingMask != -1) continue;
                bool known = false;
                foreach (var slot in slots) if (slot.light == light) { known = true; break; }
                if (known) continue;
                var key = Key(light);
                if (key.isValid) slots.Add(new Slot(light, key, LightKey(light, snow), CityBake.PathFor("lamp1", device + "|" + key)));
            }

            Active = 0;
            // Keep existing shadows live. Wait a frame to install a new
            // static map if physics is already deforming a vehicle.
            bool uploaded = VehicleDamage.ImpactThisFrame;
            foreach (var slot in slots)
            {
                if (slot.merge != null) { Active++; continue; }
                if (slot == baking)
                {
                    if (!slot.finished && Time.frameCount - slot.started < 30) continue;
                    StopCapture(slot);
                    if (slot.data != null)
                    {
                        slot.writer = writing = LampShadowStorage.Save(slot.path, slot.size, slot.data);
                        slot.PrepareCoverage();
                    }
                    else
                    {
                        slot.failed = true;
                        Object.Destroy(slot.texture);
                    }
                    continue;
                }
                if (slot.failed) continue;
                if (slot.read == null && slot.coverage == null && recent.Take(slot.key, out var textureHit, out var tileHit))
                {
                    slot.texture = textureHit;
                    slot.tiles = tileHit;
                    Connect(slot);
                    continue;
                }
                if (Time.unscaledTime < slot.readyAt || uploaded) continue;
                if (slot.coverage == null)
                {
                    slot.read ??= LampShadowStorage.Load(slot.path, slot.size);
                    if (!slot.read.IsCompleted) continue;
                    if (slot.read.Result != null)
                    {
                        slot.data = slot.read.Result;
                        slot.PrepareCoverage();
                    }
                    else if (baking == null && (writing == null || writing.IsCompleted)) Capture(slot);
                    continue;
                }
                if (!slot.coverage.IsCompleted) continue;
                if (!slot.texture)
                {
                    var texture = new Texture2D(slot.size, slot.size, TextureFormat.RFloat, false, true);
                    texture.LoadRawTextureData(slot.data);
                    texture.Apply(false, true);
                    slot.texture = texture;
                }
                slot.Recycle();
                Connect(slot);
                uploaded = true;
            }
        }

        void Capture(Slot slot)
        {
#if UNITY_EDITOR
            using var measureLampCapture = DriveMarkers.Measure(DrivePart.LampCapture);
#endif
            // A depth-only copy of this spot sees exclusively ShadowsOnly meshes.
            // Expand their culling bounds for the capture so a different camera
            // position cannot reveal holes in a persisted shadow.
            var lamp = slot.light;
            var pose = lamp.transform;
            var volume = new Bounds(pose.position, Vector3.one * (2 * lamp.range));
            foreach (var caster in casters)
                if (caster.bounds.SqrDistance(pose.position) <= lamp.range * lamp.range) caster.proxy.bounds = volume;

            baking = slot;
            slot.started = Time.frameCount;
            var obj = new GameObject("Capture static lamp depth") { hideFlags = HideFlags.HideAndDontSave };
            obj.transform.SetPositionAndRotation(pose.position, pose.rotation);
            var copy = slot.copy = obj.AddComponent<Light>();
            copy.type = LightType.Spot;
            copy.range = lamp.range;
            copy.spotAngle = lamp.spotAngle;
            copy.shadowCustomResolution = slot.size;
            copy.shadows = lamp.shadows;
            copy.shadowBias = lamp.shadowBias;
            copy.shadowNormalBias = lamp.shadowNormalBias;
            copy.shadowNearPlane = lamp.shadowNearPlane;
            copy.cullingMask = Mask;

            var depth = new RenderTexture(slot.size, slot.size, 0, RenderTextureFormat.RFloat);
            slot.texture = depth;
            var cb = slot.capture = new CommandBuffer { name = "Capture static lamp depth" };
            cb.SetShadowSamplingMode(BuiltinRenderTextureType.CurrentActive, ShadowSamplingMode.RawDepth);
            cb.Blit(BuiltinRenderTextureType.CurrentActive, depth, material, 0);
            cb.RequestAsyncReadback(depth, request =>
            {
                if (slot != baking || slot.finished) return;
                slot.finished = true;
                if (request.hasError) return;
                var source = request.GetData<byte>();
                if (source.Length != slot.size * slot.size * sizeof(float)) return;
                slot.data = LampShadowStorage.RentDepth(slot.size);
                source.CopyTo(slot.data);
            });
            copy.AddCommandBuffer(LightEvent.AfterShadowMap, cb);
        }

        void Connect(Slot slot)
        {
            var cb = slot.merge = new CommandBuffer { name = "Restore static lamp depth" };
            var runs = slot.coverage?.Result;
            slot.coverage = null;
            if (runs != null && runs.vertices.Length > 0)
            {
                slot.tiles = new Mesh { name = "Occupied lamp shadow tiles", vertices = runs.vertices, triangles = runs.triangles };
                slot.tiles.UploadMeshData(true);
            }
            if (slot.tiles)
            {
                cb.SetGlobalTexture(Depth, slot.texture);
                cb.DrawMesh(slot.tiles, Matrix4x4.identity, material, 0, 1);
            }
            slot.light.AddCommandBuffer(MergeEvent, cb);
            slot.light.cullingMask &= ~Mask;
            Active++;
        }

        void StopCapture(Slot slot)
        {
            baking = null;
            foreach (var caster in casters) if (caster.proxy) caster.proxy.ResetBounds();
            if (slot.copy)
            {
                slot.copy.enabled = false;
                slot.copy.RemoveCommandBuffer(LightEvent.AfterShadowMap, slot.capture);
                Object.Destroy(slot.copy.gameObject);
            }
            slot.capture.Release();
        }

        void Release(Slot slot, bool retain = false)
        {
            if (slot == baking) StopCapture(slot);
            // An abandoned task may still read its array. Let it finish and
            // drop the reference instead of racing it for a pooled buffer.
            if (slot.coverage == null || slot.coverage.IsCompleted) slot.Recycle();
            if (slot.merge != null)
            {
                if (slot.light)
                {
                    slot.light.cullingMask |= Mask;
                    slot.light.RemoveCommandBuffer(MergeEvent, slot.merge);
                }
                slot.merge.Release();
                if (retain && slot.texture)
                {
                    recent.Store(slot.key, slot.texture, slot.tiles);
                    return;
                }
            }
            if (slot.texture) Object.Destroy(slot.texture);
            if (slot.tiles) Object.Destroy(slot.tiles);
        }

        internal void Clear()
        {
            foreach (var slot in slots) Release(slot);
            slots.Clear();
            recent.Clear();
            foreach (var caster in casters) caster.Release();
            casters.Clear();
            Active = 0;
        }

        internal void Dispose()
        {
            Clear();
            if (material)
            {
                if (Application.isPlaying) Object.Destroy(material);
                else Object.DestroyImmediate(material);
            }
        }

        // Keep only the last few completed projections. Crossing the lamp
        // selection boundary twice should not inflate another 4 MiB texture.
        // No lights, scene objects or command buffers are retained here.
        internal sealed class RecentDepths
        {
            readonly List<(Hash128 key, Texture texture, Mesh tiles)> entries = new(StreetLightShadows.CityBudget);

            internal void Store(Hash128 key, Texture texture, Mesh tiles)
            {
                if (entries.Count == StreetLightShadows.CityBudget) Discard(0);
                entries.Add((key, texture, tiles));
            }

            internal bool Take(Hash128 key, out Texture texture, out Mesh tiles)
            {
                for (int i = entries.Count - 1; i >= 0; i--)
                {
                    var item = entries[i];
                    if (item.key != key) continue;
                    if (!item.texture || (item.texture is RenderTexture rt && !rt.IsCreated()))
                    {
                        Discard(i);
                        continue;
                    }
                    texture = item.texture;
                    tiles = item.tiles;
                    entries.RemoveAt(i);
                    return true;
                }
                texture = null;
                tiles = null;
                return false;
            }

            void Discard(int index)
            {
                var item = entries[index];
                entries.RemoveAt(index);
                ReleaseResource(item.texture);
                ReleaseResource(item.tiles);
            }

            static void ReleaseResource(Object resource)
            {
                if (!resource) return;
                if (Application.isPlaying) Object.Destroy(resource);
                else Object.DestroyImmediate(resource);
            }

            internal void Clear()
            {
                while (entries.Count > 0) Discard(entries.Count - 1);
            }
        }

        sealed class Slot
        {
            internal readonly Light light;
            internal readonly Hash128 key, projection;
            internal readonly string path;
            internal readonly int size;
            internal readonly float readyAt;
            internal Task<byte[]> read;
            internal Task writer;
            internal void Recycle()
            {
                LampShadowStorage.RecycleDepth(data, writer);
                data = null;
                writer = null;
            }
            internal Texture texture;
            internal Mesh tiles;
            internal Task<LampShadowStorage.Coverage> coverage;

            internal void PrepareCoverage()
            {
                read = null;
                bool reversed = SystemInfo.usesReversedZBuffer;
                coverage = Task.Run(() => new LampShadowStorage.Coverage(data, size, reversed));
            }

            internal Light copy;
            internal CommandBuffer capture, merge;
            internal bool finished, failed;
            internal int started;
            internal byte[] data;

            internal Slot(Light light, Hash128 key, Hash128 projection, string path)
            {
                this.light = light;
                this.key = key;
                this.projection = projection;
                this.path = path;
                size = light.shadowCustomResolution;
                readyAt = Time.unscaledTime + .2f;
            }
        }
    }
}

