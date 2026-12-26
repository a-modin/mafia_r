using System.Collections.Generic;
using UnityEngine;
namespace Driving
{
    // Cosmetic ballistic fragments. Settle on the visible snow, never push cars.
    public sealed class GlassDebris : MonoBehaviour
    {
        class Piece { public Transform view; public Vector3 velocity,spin; public bool settled; public float age; public int fragments = 1; }
        readonly List<Piece> pieces=new List<Piece>();
        readonly RaycastHit[] groundHits = new RaycastHit[24];
        Mesh mesh;
        ParticleSystem crumbs;
        Material material, scrapMaterial;
        const int ChipsPerGroup = 5;
        Mesh[] scrapMeshes;
        internal static int BlastScrapCount => ChipsPerGroup * Mathf.RoundToInt(216 * FireGraphicsQuality.ExplosionDebrisScale);
        internal static int BlastGlassCount => Mathf.RoundToInt(60 * FireGraphicsQuality.ExplosionDebrisScale);

        internal void ScatterScrap(Transform car, Vector3 inheritedVelocity)
        {
            if (!scrapMaterial)
            {
                scrapMaterial = new Material(Shader.Find("Standard")) { color = new Color(.16f,.145f,.13f), enableInstancing = true };
                scrapMaterial.SetFloat("_Metallic", .35f);
                scrapMaterial.SetFloat("_Glossiness", .22f);
                scrapMeshes = new Mesh[8];
                for (int i = 0; i < scrapMeshes.Length; i++) scrapMeshes[i] = MakeScrapGroup();
            }
            int groups = BlastScrapCount / ChipsPerGroup;
            for (int i = 0; i < groups; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var chip = new GameObject("Обломок обшивки");
                chip.transform.SetParent(transform, false);
                chip.transform.position = car.TransformPoint(radial.x * .75f, Random.Range(.6f,1.15f), radial.z * 1.7f);
                chip.transform.rotation = Random.rotation;
                chip.transform.localScale = new Vector3(Random.Range(.6f,1.2f), 1f, Random.Range(.65f,1.25f));
                chip.AddComponent<MeshFilter>().sharedMesh = scrapMeshes[i % scrapMeshes.Length];
                var renderer = chip.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = scrapMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bool far = Random.value < .35f;
                float speed = far ? Random.Range(2f,7f) : Random.Range(1f,4.5f);
                float lift = far ? Random.Range(1.3f,4.8f) : Random.Range(.9f,3f);
                pieces.Add(new Piece { view = chip.transform, fragments = ChipsPerGroup, spin = Random.insideUnitSphere * 520f,
                    velocity = inheritedVelocity + car.TransformDirection(radial) * speed + Vector3.up * lift });
            }
            enabled = true;
        }

        // A torn strip and nearby flecks share a trajectory and one ground query.
        static Mesh MakeScrapGroup()
        {
            var vertices = new List<Vector3>(ChipsPerGroup * 8);
            var triangles = new List<int>(ChipsPerGroup * 12);
            for (int i = 0; i < ChipsPerGroup; i++)
            {
                float length = i == 0 ? Random.Range(.12f,.23f) : Random.Range(.035f,.105f);
                float width = length * Random.Range(.25f,.85f);
                Vector2 offset = i == 0 ? Vector2.zero : Random.insideUnitCircle * .24f;
                var pose = Matrix4x4.TRS(new Vector3(offset.x, 0, offset.y), Quaternion.Euler(0,Random.Range(0,360),0),
                    new Vector3(width, length, length));
                int start = vertices.Count;
                vertices.Add(pose.MultiplyPoint3x4(new Vector3(-.5f,0,-.5f)));
                vertices.Add(pose.MultiplyPoint3x4(new Vector3(-.35f,.08f,.5f)));
                vertices.Add(pose.MultiplyPoint3x4(new Vector3(.5f,0,Random.Range(.1f,.5f))));
                vertices.Add(pose.MultiplyPoint3x4(new Vector3(.4f,.03f,-.35f)));
                // Separate back faces so the chips stay lit as they tumble.
                for (int j = 0; j < 4; j++) vertices.Add(vertices[start + j]);
                triangles.AddRange(new[] { start,start+1,start+2, start,start+2,start+3,
                    start+4,start+6,start+5, start+4,start+7,start+6 });
            }
            var group = new Mesh { name = "Charred trim" };
            group.SetVertices(vertices);
            group.SetTriangles(triangles, 0);
            group.RecalculateNormals();
            return group;
        }

        public int FragmentCount { get { int n=0; foreach(var p in pieces) n+=p.fragments; return n; } }
        public int SettledCount { get { int n=0; foreach(var p in pieces) if(p.settled) n+=p.fragments; return n; } }
        public void Emit(Bounds pane,Vector3 impact,Vector3 velocity,bool explosion = false,bool laminate = false)
        {
            if(!mesh)
            {
                mesh=new Mesh{name="Triangular glass shard"};
                mesh.vertices=new[]{new Vector3(-.5f,0,-.4f),new Vector3(.5f,0,-.25f),new Vector3(-.1f,0,.6f),new Vector3(-.5f,.07f,-.4f),new Vector3(.5f,.07f,-.25f),new Vector3(-.1f,.07f,.6f)};
                mesh.triangles=new[]{0,2,1,3,4,5,0,1,4,0,4,3,1,2,5,1,5,4,2,0,3,2,3,5}; mesh.RecalculateNormals();
                material=new Material(Shader.Find("Standard")){color=new Color(.27f,.46f,.48f),enableInstancing=true};
                material.SetFloat("_Glossiness",.7f);
            }
            int count = explosion ? BlastGlassCount : laminate ? 4 : 12;
            int limit = explosion ? Mathf.Max(128, Mathf.RoundToInt(640 * FireGraphicsQuality.ExplosionDebrisScale)) : 48;
            for(int i=0;i<count;i++)
            {
                Piece piece;
                if (pieces.Count < limit)
                {
                    var shard = new GameObject("Glass shard");
                    shard.transform.SetParent(transform, false);
                    shard.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = shard.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    piece = new Piece { view = shard.transform };
                    pieces.Add(piece);
                }
                else
                {
                    if (explosion) break;
                    piece = pieces.Find(p => p.fragments == 1 && p.settled && p.view);
                    if (piece == null) break;
                    piece.settled = false;
                }
                piece.age = 0;
                var shardView = piece.view;
                shardView.gameObject.SetActive(true);
                shardView.position = pane.ClosestPoint(impact + Random.insideUnitSphere * (laminate ? .11f : .45f));
                shardView.rotation = Random.rotation;
                if (explosion)
                {
                    float size = Mathf.Lerp(.012f,.19f,Mathf.Pow(Random.value,2.6f));
                    shardView.localScale = new Vector3(size*Random.Range(.35f,1f),.025f,size);
                }
                else shardView.localScale = Vector3.one * (laminate ? Random.Range(.06f,.13f) : Random.Range(.023f,.066f));
                piece.velocity = velocity + Random.insideUnitSphere * 2 + Vector3.up;
                piece.spin = Random.insideUnitSphere * 400;
            }
            enabled=true;
        }
        // The fine chips come from the whole pane in one draw. Only the larger
        // reusable pieces above need to find the road and settle on the snow.
        internal void Crumble(Renderer pane, Vector3 velocity)
        {
            if (!pane.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh || !filter.sharedMesh.isReadable) return;
            if (!crumbs)
            {
                crumbs = gameObject.AddComponent<ParticleSystem>();
                crumbs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = crumbs.main;
                main.loop = false;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.gravityModifier = 1;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.25f, .52f);
                main.startSize = new ParticleSystem.MinMaxCurve(.012f, .045f);
                main.startRotation3D = true;
                main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, 6.28f);
                main.maxParticles = 128;
                var emission = crumbs.emission;
                emission.enabled = false;
                var spin = crumbs.rotationOverLifetime;
                spin.enabled = true;
                spin.z = new ParticleSystem.MinMaxCurve(-16, 16);
                var renderer = crumbs.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = mesh;
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var shape = crumbs.shape;
            shape.shapeType = ParticleSystemShapeType.Mesh;
            shape.meshShapeType = ParticleSystemMeshShapeType.Triangle;
            shape.mesh = filter.sharedMesh;
            shape.position = pane.transform.position;
            shape.rotation = pane.transform.eulerAngles;
            shape.scale = pane.transform.lossyScale;
            crumbs.Play();
            for (int i = 0; i < 44; i++)
                crumbs.Emit(new ParticleSystem.EmitParams {
                    applyShapeToPosition = true,
                    velocity = velocity + Random.insideUnitSphere * 1.4f
                }, 1);
        }

        internal void PushFromBlast(Vector3 centre)
        {
            foreach (var piece in pieces)
            {
                if (!piece.view || !piece.view.gameObject.activeSelf) continue;
                Vector3 kick = VehicleDamage.BlastKick(centre, piece.view.position, 4f);
                if (kick == Vector3.zero) continue;
                piece.age = 0;
                piece.velocity += kick;
                piece.settled = false;
                enabled = true;
            }
        }

        void Update()=>Advance(Time.deltaTime);

        float GroundHeight(Vector3 next, float previousY, DeformableSnow snow)
        {
            var origin = new Vector3(next.x, Mathf.Max(next.y, previousY) + .12f, next.z);
            int hits = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 5f, ~0, QueryTriggerInteraction.Ignore);
            float y = float.NegativeInfinity;
            for (int i = 0; i < hits; i++)
            {
                var hit = groundHits[i];
                if (hit.rigidbody || hit.normal.y < .6f || hit.collider.GetComponentInParent<VehicleController>()
                    || hit.collider.GetComponentInParent<WalkingPlayer>()) continue;
                y = Mathf.Max(y, hit.point.y);
            }
            if (snow && !float.IsNegativeInfinity(y) && snow.WithinSnowBounds(next.x, next.z))
            {
                var contact = new Vector3(next.x, y, next.z);
                if (snow.IsStreetGround) y = Mathf.Max(y, snow.StreetStainHeight(contact));
                else if (DeformableSnow.Covers(contact)) y = Mathf.Max(y, snow.SnowSurfaceY(new Vector2(next.x, next.z)));
            }
            return y + .006f;
        }

        public void Advance(float deltaTime)
        {
            bool moving=false; float dt=Mathf.Min(deltaTime,.05f);
            var snow = DeformableSnow.FireSurface(gameObject);
            foreach(var p in pieces)
            {
                if(p.settled||!p.view) continue;
                // Don't keep raycasting forever if a fragment left the map.
                p.age += dt;
                if (p.age > 5f)
                {
                    p.view.gameObject.SetActive(false);
                    p.settled = true;
                    continue;
                }
                p.velocity+=Physics.gravity*dt;
                var next=p.view.position+p.velocity*dt;
                float ground = p.velocity.y < 0 ? GroundHeight(next, p.view.position.y, snow) : float.NegativeInfinity;
                if(next.y<=ground)
                {
                    next.y=ground;
                    if(Mathf.Abs(p.velocity.y)>1.5f) { p.velocity=new Vector3(p.velocity.x*.35f,-p.velocity.y*.16f,p.velocity.z*.35f); }
                    else { p.settled=true; p.velocity=Vector3.zero; p.view.rotation=Quaternion.Euler(0,Random.Range(0,360),0); }
                }
                p.view.position=next;
                if(!p.settled) { p.view.Rotate(p.spin*dt,Space.World); moving=true; }
            }
            enabled=moving;
        }
        void OnDestroy()
        {
            if (scrapMeshes != null)
                foreach (var group in scrapMeshes)
                    if (group) { if (Application.isPlaying) Destroy(group); else DestroyImmediate(group); }
            if(mesh) { if(Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            if(scrapMaterial) { if(Application.isPlaying) Destroy(scrapMaterial); else DestroyImmediate(scrapMaterial); }
            if(material) { if(Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
        }
    }
}
