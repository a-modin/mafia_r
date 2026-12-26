using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    public sealed partial class VehicleController
    {
        const float MinimumScrapeSpeed = 1.8f;
        const float MinimumScrapeTime = .10f;
        const float MinimumScrapeDistance = .45f;
        static readonly string[] FenceNames = { "fence", "railing", "забор", "ограда", "ограждение" };
        static readonly string[] WoodNames = { "wood", "дерев" };
        static readonly string[] MetalNames = { "metal", "steel", "iron", "zinc", "металл", "сталь", "желез" };
        Collider scrapeSurface;
        float scrapeStarted, lastScrapeAt, scrapeDistance, nextScrapeSpark;
        ParticleSystem scrapeSparks;
        Material scrapeSparkMaterial;

        void SampleScrape(Collision collision, VehicleController car)
        {
            if (!isActiveAndEnabled || SceneModeSwitch.IsPaused || !body || body.isKinematic) return;

            var other = collision.rigidbody;
            // Two moving cars share the contact. Let one of them emit the spark.
            if (car && !other.isKinematic && !other.IsSleeping() && car.isActiveAndEnabled &&
                car.GetInstanceID() < GetInstanceID()) return;

            ContactPoint best = default;
            Vector3 slide = Vector3.zero;
            float minimumSpeed = car ? .55f : MinimumScrapeSpeed;
            float speedSquared = minimumSpeed * minimumSpeed;
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                if (contact.thisCollider is WheelCollider || contact.otherCollider is WheelCollider ||
                    Mathf.Abs(contact.normal.y) > .65f) continue;
                var relative = body.GetPointVelocity(contact.point);
                if (other) relative -= other.GetPointVelocity(contact.point);
                var tangent = Vector3.ProjectOnPlane(relative, contact.normal);
                if (tangent.sqrMagnitude <= speedSquared) continue;
                speedSquared = tangent.sqrMagnitude;
                best = contact;
                slide = tangent;
            }
            if (slide == Vector3.zero || !IsSparkSurface(best.otherCollider)) return;

            float now = Time.fixedTime;
            if (scrapeSurface != best.otherCollider || now - lastScrapeAt > Time.fixedDeltaTime * 1.5f)
            {
                scrapeSurface = best.otherCollider;
                scrapeStarted = now;
                scrapeDistance = 0f;
            }
            else if (now > lastScrapeAt)
                scrapeDistance += Mathf.Sqrt(speedSquared) * (now - lastScrapeAt);
            lastScrapeAt = now;
            if (now - scrapeStarted < MinimumScrapeTime || scrapeDistance < (car ? .17f : MinimumScrapeDistance)) return;
            // Keep tracking contact during the cooldown so sustained scraping
            // produces a continuous shower rather than restarting its warm-up.
            if (now < nextScrapeSpark) return;

            nextScrapeSpark = now + (speedSquared < MinimumScrapeSpeed * MinimumScrapeSpeed
                ? UnityEngine.Random.Range(.24f, .36f) : UnityEngine.Random.Range(.10f, .18f));
            EmitScrapeSpark(best.point, best.normal, slide);
        }

        internal static bool IsSparkSurface(Collider surface)
        {
            if (!surface || surface is WheelCollider) return false;
            if (surface.attachedRigidbody && surface.attachedRigidbody.TryGetComponent<VehicleController>(out _))
                return true;
            if (surface.GetComponentInParent<StreetLampImpact>() || surface.GetComponentInParent<KioskStreetLamp>())
                return true;

            for (var part = surface.transform; part; part = part.parent)
            {
                string name = part.name;
                if (string.Equals(name, "Pole", StringComparison.OrdinalIgnoreCase)) return true;
                if (!ContainsAny(name, FenceNames)) continue;
                if (ContainsAny(name, WoodNames)) return false;
                if (ContainsAny(name, MetalNames)) return true;
                var renderer = surface.GetComponent<Renderer>();
                if (!renderer) renderer = part.GetComponentInChildren<Renderer>();
                var material = renderer ? renderer.sharedMaterial : null;
                return material && (ContainsAny(material.name, MetalNames) ||
                    (material.HasProperty("_Metallic") && material.GetFloat("_Metallic") >= .55f));
            }
            return false;
        }

        static bool ContainsAny(string value, string[] terms)
        {
            foreach (var term in terms)
                if (value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        void EmitScrapeSpark(Vector3 point, Vector3 normal, Vector3 slide, Vector3 rimOutward = default)
        {
            if (!scrapeSparks)
            {
                var shader = Resources.Load<Shader>("LampSpark");
                if (!shader) return;
                var emitter = new GameObject("Contact sparks");
                emitter.transform.SetParent(transform, false);
                scrapeSparks = emitter.AddComponent<ParticleSystem>();
                scrapeSparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = scrapeSparks.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 256;
                main.gravityModifier = 1.25f;
                var emission = scrapeSparks.emission;
                emission.enabled = false;
                var shape = scrapeSparks.shape;
                shape.enabled = false;
                var renderer = scrapeSparks.GetComponent<ParticleSystemRenderer>();
                scrapeSparkMaterial = new Material(shader);
                renderer.sharedMaterial = scrapeSparkMaterial;
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = .045f;
                renderer.lengthScale = 1.4f;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                scrapeSparks.Play();
            }

            if (rimOutward != Vector3.zero)
            {
                var back = -slide.normalized;
                for (int i = 0; i < 7; i++)
                {
                    scrapeSparks.Emit(new ParticleSystem.EmitParams
                    {
                        position = point + normal * .025f + rimOutward * UnityEngine.Random.Range(.03f, .11f),
                        velocity = back * UnityEngine.Random.Range(.6f, 4.3f) + normal * UnityEngine.Random.Range(.7f, 2.2f)
                            + rimOutward * UnityEngine.Random.Range(-.45f, 3.2f),
                        startLifetime = UnityEngine.Random.Range(.12f, .29f),
                        startSize = UnityEngine.Random.Range(.011f, .027f),
                        startColor = new Color(1f, UnityEngine.Random.Range(.25f, .68f), .055f)
                    }, 1);
                }
                return;
            }

            scrapeSparks.Emit(new ParticleSystem.EmitParams
            {
                position = point + normal * .035f,
                velocity = -slide.normalized * 3.6f + normal * 1.2f + Vector3.up,
                startLifetime = UnityEngine.Random.Range(.3f, .5f),
                startSize = .075f,
                startColor = new Color(1f, .65f, .24f)
            }, 3);
        }

        void OnDestroy()
        {
            ReleasePlates();
            if (scrapeSparkMaterial) Destroy(scrapeSparkMaterial);
        }
    }
}
