using UnityEngine;

namespace Driving
{
    public sealed class CarFirePreview : MonoBehaviour
    {
        internal float Level { get; private set; }
        internal float BlastSmokeProduction => wreckBurning
            ? Mathf.Lerp(.5f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.8f, 1.5f, Time.time - wreckStarted)))
            : 1f;
        internal float Spread => Mathf.InverseLerp(10f,100f,Level);
        VehicleGrime finish;
        GroundAsh groundAsh;
        Transform viewer;
        VehicleDamage damage;
        const float WreckFlameSeconds = 20f;
        float wreckStarted;
        bool wreckBurning;
        ParticleSystem wreckSmoke;
        Material wreckSmokeMaterial;
        Vector3 parkedPosition;
        Quaternion parkedRotation;
        GameObject burner;
        Light[] firelights;
        ParticleSystem fallbackSmoke;
        Material smokeMaterial;
        void Awake()
        {
            parkedPosition = transform.position;
            parkedRotation = transform.rotation;
            damage = GetComponent<VehicleDamage>();
            finish = GetComponent<VehicleGrime>();

        }
        internal bool PlayerNearby => viewer && (viewer.position-transform.position).sqrMagnitude <= 225f;

        internal static Vector3 Place(VehicleController[] cars, VehicleController first, WalkingPlayer walker, out CarFirePreview preview, out VehicleController neighbour)
        {
            preview = null;
            neighbour = null;
            foreach (var candidate in cars)
            {
                if (!candidate || candidate == first || !candidate.transform.Find("VAZ2107 Visual") ||
                    !candidate.GetComponent<ParkedVehicle>()) continue;
                var car = Instantiate(candidate, first.transform.position + new Vector3(-30f,0,10f), Quaternion.identity);
                car.name = "ВАЗ-2107 · испытание огня";
                car.GetComponent<Rigidbody>().isKinematic = true;
                preview = car.gameObject.AddComponent<CarFirePreview>();
                preview.viewer = walker.transform;
                var world = Object.FindFirstObjectByType<WorldAtmosphere>();
                neighbour = Instantiate(candidate, car.transform.TransformPoint(2.5f, 0f, 0f), car.transform.rotation);
                neighbour.name = "ВАЗ-2107 · соседняя машина";
                if (world)
                {
                    world.RegisterVehicle(car);
                    world.RegisterVehicle(neighbour);
                }
                var spawn = car.transform.TransformPoint(-3.8f,0,1.2f);
                walker.transform.rotation = Quaternion.LookRotation(car.transform.position - spawn);
                return spawn;
            }
            return walker.transform.position;
        }

        internal void DrawControl()
        {
            GUI.Label(new Rect(15,52,310,26), "Огонь на машине");
            float value = GUI.HorizontalSlider(new Rect(15,89,310,20),Level,0,100);
            if (!damage.HasExploded && value != Level) SetLevel(value);
            if (finish) DrivingHUD.DrawSootControl(finish, 116);
            DrivingHUD.DrawIgnitionButton(new Rect(174,150,151,28), damage);
            if (GUI.Button(new Rect(15,150,152,28), damage.HasExploded ? "Восстановить" : "Взорвать"))
            {
                if (damage.HasExploded) ResetExplosion();
                else Explode();
            }
        }

        internal void Explode()
        {
            if (damage.HasExploded) return;
            var controls = GetComponent<VehicleInteractions>();
            int door = viewer && controls ? controls.AccessDoor(viewer.position) : 0;
            damage.Explode(door);
        }

        internal void StartWreckFire()
        {
            wreckStarted = Time.time;
            wreckBurning = true;
            SetLevel(100f);
            groundAsh.ScorchPaving(true);
            var volume = burner.GetComponentInChildren<FireVolume>();
            if (volume) volume.PulseCabin();
        }

        void Update()
        {
            if (!wreckBurning) return;
            float age = Time.time - wreckStarted;
            float level = 100f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, WreckFlameSeconds, age)));
            if (Level != level) SetLevel(level);
            if (age >= WreckFlameSeconds + 5f)
            {
                StopWreckFire();
                return;
            }
            if (age < WreckFlameSeconds - 2f) return;
            if (!wreckSmoke)
            {
                wreckSmoke = HoodSmoke.Create(transform, Vector3.up * 1.1f, out wreckSmokeMaterial);
                HoodSmoke.SetSeverity(wreckSmoke, false, false, moderate: true);
            }
            var emission = wreckSmoke.emission;
            emission.rateOverTime = 13f * (1f - Mathf.InverseLerp(0f, 3.2f, age - WreckFlameSeconds));
        }

        internal void StopWreckFire()
        {
            wreckBurning = false;
            SetLevel(0f);
            if (wreckSmoke)
            {
                wreckSmoke.gameObject.SetActive(false);
                Destroy(wreckSmoke.gameObject);
            }
            if (wreckSmokeMaterial) Destroy(wreckSmokeMaterial);
        }

        internal void ResetExplosion()
        {
            if (!damage.HasExploded) return;
            damage.Restore();
            GetComponent<VehicleInteractions>().CloseAll();
            var chassis = GetComponent<Rigidbody>();
            chassis.linearVelocity = chassis.angularVelocity = Vector3.zero;
            chassis.isKinematic = true;
            chassis.position = parkedPosition;
            chassis.rotation = parkedRotation;
            SetLevel(0f);
        }

        Light AddFirelight(Vector3 position)
        {
            var lamp = new GameObject("Отсвет пламени").AddComponent<Light>();
            lamp.transform.SetParent(burner.transform,false);
            lamp.transform.localPosition = position;
            lamp.color = new Color(1f,.48f,.17f);
            lamp.renderMode = LightRenderMode.ForcePixel;
            lamp.shadows = LightShadows.None;
            return lamp;
        }

        void LateUpdate()
        {
            if (firelights == null) return;
            // A short pale flash gives way to the warmer light of the burning wreck.
            float age = Time.time - wreckStarted;
            float flash = wreckBurning ? 1f - Mathf.SmoothStep(0f, 1f, age / .23f) : 0f;
            float afterglow = wreckBurning ? 1f - Mathf.SmoothStep(0f, 1f, age / .9f) : 0f;
            for (int i = 0; i < firelights.Length; i++)
            {
                float weight = i == 0 ? Mathf.Clamp01(Level/10f) : Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(i==3 ? .5f : 0f, i==3 ? 1f : .65f,Spread));
                var lamp = firelights[i];
                lamp.enabled = weight > 0f;
                float flicker = .90f + .20f*Mathf.PerlinNoise(Time.time*5f,i*1.7f);
                lamp.range = Mathf.Lerp(5.5f,12f,Spread);
                float burst = (i == 1 || i == 2) ? .6f * flash + .4f * afterglow : 0f;
                lamp.color = Color.Lerp(new Color(1f,.48f,.17f), new Color(1f,.82f,.58f), flash);
                lamp.range += 4f*burst;
                var position = lamp.transform.localPosition;
                position.y = (i == 0 ? .86f : i == 3 ? .67f : .54f) + .45f * Spread + .65f * burst;
                lamp.transform.localPosition = position;
                lamp.intensity = weight * .5f * (Mathf.Lerp(1.9f,3.15f,Spread) + 7.5f*burst) * flicker;
            }
        }

        void OnDestroy() { if (wreckSmokeMaterial) Destroy(wreckSmokeMaterial); if (smokeMaterial) Destroy(smokeMaterial); }

        internal void SetLevel(float value)
        {
            Level = Mathf.Clamp(value,0,100);
            if (finish) finish.SootPercent = damage.HasExploded ? 100 : Mathf.RoundToInt(Level);
            if (!groundAsh && Level > 0f) groundAsh = gameObject.AddComponent<GroundAsh>();
            if (groundAsh)
            {
                groundAsh.strength = Mathf.Clamp01(Level / 10f) * Mathf.Lerp(.25f, 1f, Spread);
                groundAsh.localSource = Vector3.forward * Mathf.Lerp(1.45f, 0f, Spread);
            }
            if (Level == 0)
            {
                damage.SetPreviewFireLevel(0f);
                if (burner) { burner.SetActive(false); Destroy(burner); burner = null; }
                firelights = null;
                fallbackSmoke = null;
                if (smokeMaterial) Destroy(smokeMaterial);
                smokeMaterial = null;
                return;
            }
            if (!burner)
            {
                burner = new GameObject("Очаг испытательной машины");
                burner.transform.SetParent(transform,false);
                burner.transform.localPosition = Vector3.up*.6f;
                // Place the fill just outside the burning panels so the shell cannot hide it from the snow.
                firelights = new[] {
                    AddFirelight(new Vector3(0,.86f,1.65f)),
                    AddFirelight(new Vector3(-.97f,.54f,.1f)),
                    AddFirelight(new Vector3(.97f,.54f,.1f)),
                    AddFirelight(new Vector3(0,.67f,-1.86f))
                };
                if (!EngineFire.TryIgniteEngine(burner.transform,this))
                {
                    EngineFire.Create(burner.transform, Vector3.up * .4f, "Огонь машины", onVehicle: true);
                    fallbackSmoke = HoodSmoke.Create(burner.transform,Vector3.up*.75f,out smokeMaterial);
                    HoodSmoke.SetSeverity(fallbackSmoke,true,false);
                }
            }
            damage.SetPreviewFireLevel(Level, fallbackSmoke);
            LateUpdate();
            if (!fallbackSmoke) return;
            fallbackSmoke.transform.localPosition = new Vector3(0,.75f,Mathf.Lerp(1.5f,-.1f,Spread));
            var smokeEmission = fallbackSmoke.emission;
            smokeEmission.rateOverTime = Mathf.Lerp(8f, wreckBurning ? 34f : 68f, Spread) * Mathf.Clamp01(Level / 10f) * BlastSmokeProduction;
            var smokeMain = fallbackSmoke.main;
            smokeMain.maxParticles = 420;
            smokeMain.startSize = new ParticleSystem.MinMaxCurve(.32f+.4f*Spread,.48f+.55f*Spread);
            smokeMain.startLifetime = new ParticleSystem.MinMaxCurve(2f+Spread,3f+2f*Spread);
        }
    }
}
