using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Kind = Driving.BulletSurface.Kind;

namespace Driving
{
    internal sealed class BulletMarks
    {
        internal const int Capacity = 128;
        readonly List<Mark> marks = new();
        readonly List<MeshRenderer> parts = new();
        readonly HashSet<SkinnedMeshRenderer> skins = new();
        readonly MaterialPropertyBlock properties = new();
        Material material, bloodMaterial, sparkMaterial;
        ParticleSystem sparks, powder;
        Material powderMaterial;
        readonly AudioSource[] impactVoices = new AudioSource[8];
        AudioClip[] metalHits, bodyHits;
        AudioClip glassHit, glassBreak;
        int nextVoice, nextMetalHit, nextBodyHit;
        readonly BulletMarkProjection projection = new();
        readonly System.Random runoffSeeds = new();
        readonly BulletTrace trace;
        readonly bool ownsTrace;

        internal BulletMarks(BulletTrace trace = null)
        {
            ownsTrace = trace == null;
            this.trace = trace ?? new BulletTrace();
        }

        internal void PrepareImpacts()
        {
            bodyHits ??= Resources.LoadAll<AudioClip>("BulletBody");
            metalHits ??= Resources.LoadAll<AudioClip>("BulletMetal");
            if (!material) material = new Material(Resources.Load<Shader>("BulletMark"));
        }

        int next;

        // Keep renderers outside destructible objects so repair, LOD and mesh picking
        // never treat the marks as vehicle parts. Store the pose in target space.
        sealed class Mark
        {
            internal MeshRenderer renderer;
            internal MeshFilter filter;
            internal Mesh projected;
            internal List<int> skinIndices;
            internal Mesh skinMesh;
            internal BloodRunoff runoff;
            internal ShotReaction patient;
            internal Transform anchor;
            internal Renderer surface;
            internal VehicleDamage glassOwner;
            internal IkarusDamage busOwner;
            internal int glassRevision;
            internal Vector3 position;
            internal Quaternion rotation;

            internal void Update()
            {
                bool visible = anchor && anchor.gameObject.activeInHierarchy &&
                    (!busOwner || busOwner.GlassRevision == glassRevision) &&
                    (!glassOwner || glassOwner.GlassRevision == glassRevision &&
                        (!glassOwner.IsGlassBroken(surface) || PaneFracture.Retained(surface))) &&
                    (ReferenceEquals(surface, null) || (surface && surface.enabled && !TrafficBodyBatch.Hidden(surface)));
                if (visible && skinMesh && surface is SkinnedMeshRenderer skin)
                {
                    visible = FightSettings.ShowBlood && skin.sharedMesh == skinMesh;
                    var lod = skin.GetComponentInParent<CharacterLod>();
                    if (lod && Camera.main) visible &= lod.SelectedForCamera(skin, Camera.main);
                }
                renderer.enabled = visible;
                if (visible) renderer.transform.SetPositionAndRotation(anchor.TransformPoint(position), anchor.rotation * rotation);
            }
        }

        internal void Update(float dt = 0f, BoxingBlood blood = null)
        {
            trace.ResetPose();
            skins.Clear();
            foreach (var mark in marks)
            {
                mark.Update();
                // Retire old wounds permanently, including while hidden by LOD.
                if (mark.patient && (mark.patient.Dead || mark.patient.Health >= 1f))
                    mark.patient = null;
                if (!mark.renderer.enabled) mark.runoff?.Skip(dt);
                if (mark.renderer.enabled && mark.skinMesh && mark.surface is SkinnedMeshRenderer skin) skins.Add(skin);
            }
            // Sample each animated body once, however many times it was hit.
            foreach (var skin in skins)
            {
                projection.ReadPose(trace.Sample(skin));
                foreach (var mark in marks)
                    if (mark.surface == skin && mark.renderer.enabled)
                        projection.Follow(mark.projected, mark.skinIndices,
                            mark.renderer.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix,
                            mark.runoff, skin.transform.localToWorldMatrix, dt, mark.patient ? blood : null);
            }
        }

        internal void Dispose()
        {
            foreach (var mark in marks)
            {
                if (mark.renderer) Release(mark.renderer.gameObject);
                Release(mark.projected);
            }
            marks.Clear();
            foreach (var voice in impactVoices)
                if (voice) Release(voice.gameObject);
            if (sparks) Release(sparks.gameObject);
            if (powder) Release(powder.gameObject);
            Release(powderMaterial);
            Release(sparkMaterial);
            Release(material);
            Release(bloodMaterial);
            if (ownsTrace) trace.Dispose();

            static void Release(Object obj)
            {
                if (!obj) return;
                if (Application.isPlaying) Object.Destroy(obj);
                else Object.DestroyImmediate(obj);
            }
        }

        internal Vector3 Place(RaycastHit hit, Vector3 direction, float audioDelay = 0f, MeshRenderer doorPart = null) =>
            Place(hit, direction, out _, audioDelay, doorPart);

        internal Vector3 Place(RaycastHit hit, Vector3 direction, out Kind kind, float audioDelay, MeshRenderer doorPart,
            SkinnedMeshRenderer skin = null, ShotReaction patient = null)
        {
            var anchor = skin ? skin.transform : doorPart ? doorPart.transform : hit.collider.transform;
            var point = hit.point;
            var normal = hit.normal;
            Renderer surface = skin ? skin : doorPart;
            VehicleDamage glassOwner = null;
            DeformableSnow ground = null;
            kind = skin ? Kind.Person : doorPart ? VehicleSurface(doorPart) :
                Resolve(ref anchor, ref point, ref normal, direction, out surface, out ground);
            var busSection = kind is Kind.Metal or Kind.Glass ? anchor.GetComponentInParent<IkarusDamage>() : null;
            if (busSection && kind == Kind.Metal) busSection.RegisterBulletHit();
            if (surface && surface.name == "Headlight" &&
                surface.GetComponentInParent<VehicleDamage>() is VehicleDamage lampOwner && lampOwner.TryBreakHeadlightGlass(surface))
            {
                kind = Kind.Glass;
                glassBreak ??= Resources.Load<AudioClip>("WindowStrike");
                PlayImpact(point, audioDelay, glassBreak, "Разбитие стекла фары", .75f);
                return point;
            }
            if (kind == Kind.Metal)
            {
                var car = anchor.GetComponentInParent<VehicleInteractions>();
                if (car) car.NudgeDoor(anchor, point, direction);
                Spark(point, normal, direction);
                PlayImpact(point, audioDelay, NextHit(ref metalHits, ref nextMetalHit, "BulletMetal"),
                    "Попадание в металл", .82f);
            }
            else if (kind == Kind.Glass)
            {
                if (surface && (busSection || surface.name.StartsWith("Glass_")))
                {
                    if (!surface.enabled) return point;
                    glassOwner = surface.GetComponentInParent<VehicleDamage>();
                    var result = busSection ? busSection.HitGlassWithBullet(surface, point, direction) :
                        glassOwner ? glassOwner.HitGlassWithBullet(surface, point, direction) :
                        surface.TryGetComponent<BoothPane>(out var pane) ? pane.Strike(surface, point, direction) :
                        VehicleDamage.GlassHit.Decal;
                    if (result == VehicleDamage.GlassHit.Miss) return point;
                    if (result == VehicleDamage.GlassHit.Fractured)
                    {
                        // Keep the shot's impact timing even when it breaks two windows in one step.
                        glassBreak ??= Resources.Load<AudioClip>("WindowStrike");
                        PlayImpact(point, audioDelay, glassBreak, "Разбитие стекла", .85f);
                        if (!PaneFracture.Retained(surface))
                            foreach (var old in marks)
                                if (old.surface == surface) old.renderer.enabled = false;
                        return point;
                    }
                }
                glassHit ??= Resources.Load<AudioClip>("BulletGlass");
                PlayImpact(point, audioDelay, glassHit, "Пробитие стекла", .85f);
            }
            if (kind == Kind.Snow)
            {
                // A short puff at impact, without cutting the terrain or painting it.
                var slide = Vector3.ProjectOnPlane(direction.normalized, normal);
                var along = slide.sqrMagnitude > .0001f ? slide.normalized :
                    Quaternion.FromToRotation(Vector3.up, normal) * Vector3.forward;
                var snow = ground ? ground : DeformableSnow.FireSurface(anchor.gameObject);
                if (!snow || !snow.ThrowBulletSnow(point, normal, along))
                    LoosePowder(point, normal, along);
                return point;
            }
            if (!material) material = new Material(Resources.Load<Shader>("BulletMark"));
            if (marks.Count < Capacity)
            {
                var obj = new GameObject("След пули");
                var filter = obj.AddComponent<MeshFilter>();
                var renderer = obj.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                marks.Add(new Mark { renderer = renderer, filter = filter });
            }
            var mark = marks[next];
            next = (next + 1) % Capacity;
            // Blood filters the already lit surface. Reassign on every reuse so
            // the same pool slot can switch back to regular alpha-blended marks.
            if (kind == Kind.Person && !bloodMaterial)
            {
                bloodMaterial = new Material(material);
                bloodMaterial.SetInt("_SrcBlend", (int)BlendMode.DstColor);
            }
            mark.renderer.sharedMaterial = kind == Kind.Person ? bloodMaterial : material;
            mark.anchor = anchor;
            mark.surface = surface;
            mark.glassOwner = glassOwner;
            mark.busOwner = busSection;
            mark.glassRevision = busSection ? busSection.GlassRevision : glassOwner ? glassOwner.GlassRevision : 0;
            var rotation = Quaternion.FromToRotation(Vector3.back, normal) *
                Quaternion.AngleAxis(next * 137.5f, Vector3.forward);
            float grazing = 0f;
            if (kind == Kind.Metal)
            {
                var along = Vector3.ProjectOnPlane(direction.normalized, normal);
                if (along.sqrMagnitude > .0001f)
                {
                    // Local +X follows the shot across the panel. Keep the impact
                    // at the quad centre even when only the forward scrape grows.
                    rotation = Quaternion.LookRotation(-normal, Vector3.Cross(along, normal));
                    grazing = 1f - Mathf.Clamp01(Mathf.Abs(Vector3.Dot(direction.normalized, normal)));
                }
            }
            mark.rotation = Quaternion.Inverse(anchor.rotation) * rotation;
            float diameter = kind switch
            {
                Kind.Glass => .24f, Kind.Person => .17f, Kind.Metal => .095f, _ => .085f
            };
            // Bound the footprint even for a ray almost parallel to the panel.
            float stretch = 1f + grazing * (.65f + .25f * grazing);
            float webScale = kind == Kind.Glass ? 1.5f : 1f;
            mark.renderer.transform.localScale = new Vector3(stretch * webScale, webScale, 1f) * diameter;
            properties.Clear();
            properties.SetFloat("_WebScale", webScale);
            mark.renderer.ResetLocalBounds();
            // Project only onto the struck part. Its triangles already encode the
            // silhouette, cutouts and curvature, including the edges of open doors.
            mark.runoff = null;
            mark.patient = patient;
            mark.skinMesh = skin ? skin.sharedMesh : null;
            if (skin)
            {
                var baked = trace.Sample(skin);
                mark.skinIndices ??= new List<int>();
                var toMark = Matrix4x4.TRS(point, rotation, mark.renderer.transform.localScale).inverse *
                    skin.transform.localToWorldMatrix;
                mark.projected = projection.Project(baked, toMark, mark.projected, mark.skinIndices);
                mark.runoff = projection.BeginRunoff(mark.skinMesh, baked, mark.skinIndices, runoffSeeds.Next());
                mark.filter.sharedMesh = mark.projected;
                mark.position = anchor.InverseTransformPoint(point);
            }
            else if ((kind == Kind.Metal || kind == Kind.Glass) &&
                surface is MeshRenderer &&
                surface.TryGetComponent<MeshFilter>(out var panel) && panel.sharedMesh)
            {
                var toMark = Matrix4x4.TRS(point, rotation, mark.renderer.transform.localScale).inverse *
                    surface.transform.localToWorldMatrix;
                if (glassOwner || busSection) PaneFracture.BindDecal(surface, toMark, properties);
                if (panel.sharedMesh.isReadable)
                {
                    mark.projected = projection.Project(panel.sharedMesh, toMark, mark.projected);
                    mark.filter.sharedMesh = mark.projected;
                }
                else
                {
                    // GPU-only meshes cannot be clipped on the CPU. Draw their
                    // original triangles in mark space and discard outside pixels.
                    mark.filter.sharedMesh = panel.sharedMesh;
                    mark.renderer.localBounds = new Bounds(Vector3.zero, Vector3.one);
                    properties.SetFloat("_ProjectPanel", 1f);
                    properties.SetMatrix("_ToMark", toMark);
                }
                mark.position = anchor.InverseTransformPoint(point);
            }
            else
            {
                mark.filter.sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                mark.position = anchor.InverseTransformPoint(point + normal * .003f);
            }
            properties.SetFloat("_Grazing", grazing);
            properties.SetFloat("_Stretch", stretch);
            properties.SetFloat("_Kind", (int)kind);
            properties.SetFloat("_Seed", next * 3.17f);
            mark.renderer.SetPropertyBlock(properties);
            mark.Update();
            if (kind == Kind.Metal && anchor.GetComponentInParent<VehicleDamage>() is { } vehicle)
                vehicle.HitByBullet(point, direction);
            return point;
        }

        internal void BodyHit(Vector3 point, float delay)
        {
            PlayImpact(point, delay, NextHit(ref bodyHits, ref nextBodyHit, "BulletBody"),
                "Попадание в тело", .41f);
        }

        static AudioClip NextHit(ref AudioClip[] clips, ref int nextHit, string folder)
        {
            clips ??= Resources.LoadAll<AudioClip>(folder);
            if (clips.Length == 0) return null;

            // Draw without replacement. At the start of a new round the last
            // slot still holds the previous sound, so exclude it from the first draw.
            bool restart = nextHit == clips.Length;
            if (restart) nextHit = 0;
            int limit = restart && clips.Length > 1 ? clips.Length - 1 : clips.Length;
            int pick = Random.Range(nextHit, limit);
            (clips[nextHit], clips[pick]) = (clips[pick], clips[nextHit]);
            return clips[nextHit++];
        }

        void PlayImpact(Vector3 point, float delay, AudioClip clip, string name, float volume)
        {
            if (!clip) return;
            // Keep overlapping hits at their own world positions.
            var voice = impactVoices[nextVoice];
            if (!voice)
            {
                voice = new GameObject().AddComponent<AudioSource>();
                impactVoices[nextVoice] = voice;
                voice.playOnAwake = false;
                voice.spatialBlend = 1f;
                voice.dopplerLevel = 0f;
                voice.rolloffMode = AudioRolloffMode.Linear;
                // The listener rides the overhead camera, up to 45 m above a nearby hit.
                // Keep the short transient audible over the much longer pistol report.
                voice.minDistance = 14f;
                voice.maxDistance = 78f;
                voice.priority = 64;
                GameAudio.Route(voice, SoundGroup.Combat);
            }
            nextVoice = (nextVoice + 1) % impactVoices.Length;
            voice.transform.position = point;
            voice.name = name;
            voice.volume = volume;
            voice.clip = clip;
            if (Application.isPlaying) voice.PlayOutside(delay);
        }

        // Snow-covered props can exist in scenes without a terrain snow system.
        void LoosePowder(Vector3 point, Vector3 normal, Vector3 along)
        {
            if (!powder)
            {
                var shader = Shader.Find("Driving/Soft Snowflake");
                if (!shader) return;
                powderMaterial = new Material(shader);
                powder = new GameObject("Снег от пули").AddComponent<ParticleSystem>();
                powder.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = powder.main;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 128;
                main.gravityModifier = .46f;
                var emission = powder.emission;
                emission.enabled = false;
                var shape = powder.shape;
                shape.enabled = false;
                powder.GetComponent<ParticleSystemRenderer>().sharedMaterial = powderMaterial;
                powder.gameObject.AddComponent<SnowfallLighting>().GroundSpray = true;
                powder.Play();
            }
            DeformableSnow.EmitBulletSnow(powder, null, point, normal, along);
        }

        void Spark(Vector3 point, Vector3 normal, Vector3 direction)
        {
            if (!sparks)
            {
                sparks = new GameObject("Искры пули").AddComponent<ParticleSystem>();
                sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = sparks.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 64;
                main.gravityModifier = 1.4f;
                var emission = sparks.emission;
                emission.enabled = false;
                var shape = sparks.shape;
                shape.enabled = false;
                var size = sparks.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0));
                var renderer = sparks.GetComponent<ParticleSystemRenderer>();
                sparkMaterial = new Material(Resources.Load<Shader>("LampSpark")) { renderQueue = 3020 };
                renderer.sharedMaterial = sparkMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = .035f;
                renderer.lengthScale = 1f;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                sparks.Play();
            }

            // Bias glancing hits along the surface, always launching out of the metal.
            var slide = Vector3.ProjectOnPlane(direction, normal);
            var basis = Quaternion.FromToRotation(Vector3.forward, normal);
            var burst = new ParticleSystem.EmitParams
            {
                position = point + normal * .018f,
                velocity = normal * .4f,
                startColor = new Color(1f, .86f, .52f),
                startSize = .24f,
                startLifetime = .065f
            };
            sparks.Emit(burst, 1);
            for (int i = 0; i < 9; i++)
            {
                float angle = (i + Random.value) * (2f * Mathf.PI / 9f);
                var radial = basis * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                burst.velocity = normal * Random.Range(1.2f, 4f) + radial * Random.Range(1.5f, 4.5f) + slide * 3f;
                burst.startColor = new Color(1f, Random.Range(.42f, .77f), .12f);
                burst.startSize = Random.Range(.035f, .065f);
                burst.startLifetime = Random.Range(.09f, .22f);
                sparks.Emit(burst, 1);
            }
        }

        Kind Resolve(ref Transform anchor, ref Vector3 point, ref Vector3 normal, Vector3 direction, out Renderer surface, out DeformableSnow ground)
        {
            ground = null;
            surface = anchor.GetComponent<Renderer>();
            var setting = anchor.GetComponentInParent<BulletSurface>();
            if (setting) return setting.surface;

            // The vehicle collider can be in front of or behind the actual panel.
            var ray = new Ray(point - direction * .5f, direction);
            float nearest = 1.25f;
            if (anchor.GetComponentInParent<WalkingPlayer>()) return Kind.Person;

            Component assembly = anchor.GetComponentInParent<VehicleDamage>();
            if (!assembly) assembly = anchor.GetComponentInParent<ArticulatedBus>();
            bool vehicle = assembly;
            if (!assembly) assembly = anchor.GetComponentInParent<WindowVents>();
            if (!assembly) assembly = anchor.GetComponentInParent<MetalGarage>();
            if (!assembly) assembly = anchor.GetComponentInParent<ShellGarage>();
            if (!assembly) assembly = anchor.GetComponentInParent<KioskSnowWear>();
            if (assembly)
            {
                // At a shallow angle the bullet may cross most of the bonnet
                // between entering the chassis box and reaching the painted panel.
                if (vehicle) nearest = 3.1f;
                assembly.GetComponentsInChildren(parts);
                foreach (var part in parts)
                {
                    // The clipped snow film spans even the clear pixels of each window.
                    if (TrafficBodyBatch.Hidden(part) || (vehicle && IsGlassFilm(part))) continue;
                    if (!MeshPick.Closer(part, ray, ref nearest, out var facing)) continue;
                    point = ray.GetPoint(nearest);
                    normal = facing;
                    surface = part;
                    anchor = part.transform;
                }
                if (anchor.TryGetComponent<BulletSurface>(out var partSetting)) return partSetting.surface;
            }

            if (vehicle && surface) return VehicleSurface(surface);
            if (anchor.name.StartsWith("Glass_")) return Kind.Glass;
            var type = surface && surface.sharedMaterial ? Named(surface.sharedMaterial.name) : Kind.Solid;
            if (type == Kind.Glass) return type;
            if (assembly && assembly is not WindowVents) return type == Kind.Snow ? type : Kind.Metal;

            var snow = DeformableSnow.FireSurface(anchor.gameObject);
            if (snow && normal.y > .5f && (snow.IsStreetGround
                ? anchor.parent == snow.transform.parent : DeformableSnow.Covers(point)))
            {
                ground = snow;
                point = snow.IsStreetGround ? new Vector3(point.x, snow.StreetStainHeight(point), point.z)
                    : GroundAsh.SurfacePoint(point);
                return Kind.Snow;
            }
            return type == Kind.Solid ? Named(anchor.name) : type;
        }

        internal static bool IsGlassFilm(Renderer part) =>
            part.name.Contains("Glass_") && !part.name.StartsWith("Glass_");

        static Kind VehicleSurface(Renderer part)
        {
            var setting = part.GetComponentInParent<BulletSurface>();
            if (setting) return setting.surface;
            if (part.name.StartsWith("Glass_")) return Kind.Glass;
            var type = part.sharedMaterial ? Named(part.sharedMaterial.name) : Kind.Solid;
            if (type != Kind.Solid) return type;
            if (part.GetComponentInParent<WindowVents>()) return Named(part.name);
            return Kind.Metal;
        }

        static Kind Named(string name)
        {
            string key = name.ToLowerInvariant();
            if (key.Contains("glass") || key.Contains("стекл") || key.Contains("lit windows")) return Kind.Glass;
            if (key.Contains("snow") || key.Contains("снег")) return Kind.Snow;
            if (key is "pole" or "столб" or "фонарь" || key.EndsWith("street light")) return Kind.Metal;
            if (key.Contains("metal") || key.Contains("металл") || key.Contains("steel") || key.Contains("сталь")) return Kind.Metal;
            return Kind.Solid;
        }
    }
}
