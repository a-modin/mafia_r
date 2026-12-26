using UnityEngine;
namespace Driving
{
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(100)]
    public sealed class SnowWheelTracks : MonoBehaviour
    {
        internal DeformableSnow streetBanks;
        VehicleController vehicle;
        BoxCollider hull;
        TrafficDriver traffic;
        const float TrafficSnowDetailDistance = 90f;
        Plane[] viewPlanes;
        readonly MeshRenderer[] tyres = new MeshRenderer[4];
        readonly float[] treadSnow = new float[4];
        static readonly int TreadSnow = Shader.PropertyToID("_TreadSnow");
        MaterialPropertyBlock treadBlock;
        readonly Vector3[] previous=new Vector3[4], sides=new Vector3[4];
        readonly bool[] connected=new bool[4], wasOnRim=new bool[4];
        readonly float[] sprayCarry=new float[4];
        readonly float[] previousSkid=new float[4], treadTravel=new float[4];
        readonly Collider[] surfaces=new Collider[4];
        struct FaceSweep
        {
            public Vector2 left, right;
            public bool inBank;
            public uint wetSegments;
            public float clearTravel, burstUntil, entrySpeed;
        }
        readonly FaceSweep[] faces = new FaceSweep[4]; // front, rear, left, right
        readonly float[] wheelBottoms = new float[4];
        bool haveHull;
        Vector2 lastCentre;
        const float BurstDuration = .12f;
        public long Samples { get; private set; }

        internal void BindStreet(DeformableSnow banks)
        {
            streetBanks = banks;
            // Street cars receive their driver after the prefab's Awake.
            traffic = GetComponent<TrafficDriver>();
        }

        internal bool DrawDetail(Camera camera)
        {
            if (!traffic || !traffic.enabled || !camera) return true;
            if ((camera.transform.position - transform.position).sqrMagnitude <=
                TrafficSnowDetailDistance * TrafficSnowDetailDistance) return true;
            // A high or oblique camera can still see the car beyond the local radius.
            viewPlanes ??= new Plane[6];
            GeometryUtility.CalculateFrustumPlanes(camera, viewPlanes);
            return GeometryUtility.TestPlanesAABB(viewPlanes, new Bounds(transform.position, Vector3.one * 8));
        }

        void Awake()
        {
            vehicle=GetComponent<VehicleController>();
            traffic=GetComponent<TrafficDriver>();
            var visuals = GetComponent<VehicleVisuals>();
            if (visuals && visuals.visuals != null)
                for (int i = 0; i < Mathf.Min(tyres.Length, visuals.visuals.Length); i++)
                    if (visuals.visuals[i]) tyres[i] = visuals.visuals[i].GetComponent<MeshRenderer>();
            treadBlock = new MaterialPropertyBlock();
            foreach(var box in GetComponents<BoxCollider>())
                if(!box.isTrigger && (!hull || box.size.z>hull.size.z)) hull=box;
        }
        void OnEnable() => BreakTrails();
        public void BreakTrails() { haveHull=false; for(int i=0;i<4;i++) connected[i]=false; }
        void FixedUpdate()
        {
            if (WorldAtmosphere.PhysicsOff || WorldAtmosphere.SnowTracksOff) { BreakTrails(); return; }
            var snow=streetBanks ? streetBanks : DeformableSnow.Active;
            if(!snow || !vehicle || vehicle.wheels==null) return;
            if (streetBanks && (!streetBanks.HasStreetSnow || !vehicle.body || vehicle.body.isKinematic))
            { BreakTrails(); return; }
            if (streetBanks && haveHull && vehicle.body.IsSleeping()) return;
            // Distant AI still pushes banks and feels their resistance. Its tiny spray particles
            // would otherwise expand the shared particle renderer to the size of the district.
            var camera = traffic && traffic.enabled ? Camera.main : null;
            bool drawDetail = DrawDetail(camera);
            bool grounded=false;
            for(int i=0;i<Mathf.Min(4,vehicle.wheels.Length);i++)
            {
                var wheel=vehicle.wheels[i];
                if(!wheel || !wheel.enabled || !wheel.GetGroundHit(out var hit)) { connected[i]=false; continue; }
                bool onSnowMap = streetBanks ? snow.StreetContact(hit) : DeformableSnow.Covers(hit.point);
                grounded |= onSnowMap;
                if (!drawDetail)
                {
                    connected[i] = false;
                    continue;
                }
                var motion=Vector3.ProjectOnPlane(vehicle.body.GetPointVelocity(hit.point),hit.normal);
                float speed=motion.magnitude;
                bool onRim = vehicle.OnRim(i);
                if (!onRim && speed > .08f) UpdateTreadSnow(i, onSnowMap && !snow.OnSnowRoad(hit.point), speed * Time.fixedDeltaTime);
                var side=hit.sidewaysDir.normalized;
                float lateral=Vector3.Dot(motion,side);
                // Use the steered tyre's contact frame, including the motion from body yaw.
                // A rolling tyre follows its heading even when the car is cornering.
                float slide=Mathf.InverseLerp(.8f,5f,Mathf.Abs(lateral)) *
                    Mathf.InverseLerp(.10f,.40f,Mathf.Abs(lateral)/Mathf.Max(speed,.1f));
                float brake=i>=2 && vehicle.HandbrakeApplied ? 1f : vehicle.BrakeAmount;
                float braking=0f;
                if(brake>0f)
                {
                    float forwardSpeed=Mathf.Abs(Vector3.Dot(motion,hit.forwardDir));
                    float treadSpeed=Mathf.Abs(wheel.rpm)*wheel.radius*(2f*Mathf.PI/60f);
                    float lockup=Mathf.Clamp01((forwardSpeed-treadSpeed)/Mathf.Max(.5f,forwardSpeed));
                    braking=brake*Mathf.InverseLerp(.1f,1f,speed)*Mathf.Lerp(.35f,1f,lockup);
                }
                bool burnout = i >= 2 && vehicle.BrakeBurnout && vehicle.EngineRunning;
                float spin;
                if (burnout)
                {
                    // A shift cuts drive torque while the tyre is still throwing snow.
                    float treadSpeed = wheel.rpm * wheel.radius * (2f * Mathf.PI / 60f);
                    float excess = treadSpeed - Vector3.Dot(motion, hit.forwardDir);
                    spin = Mathf.InverseLerp(.4f, 4f, excess);
                }
                else spin = wheel.motorTorque!=0f ? Wheelspin(wheel,hit,motion) : 0f;
                float jet = spin * (1f - Mathf.InverseLerp(.5f, 2f, speed));
                if(snow.WheelSprayEnabled && (onSnowMap || jet > 0f || slide > 0f || burnout && spin > 0f))
                {
                    float slip=Mathf.Max(spin,slide);
                    bool spinning = slide <= 0f && (burnout || jet > 0f);
                    float rate = burnout && spinning ? 160f * spin : Mathf.Min(speed,15f)*1.5f + slip*48f
                        + jet * (spinning ? 96f : 16f);
                    sprayCarry[i] += rate * Time.fixedDeltaTime;
                    int count=Mathf.FloorToInt(sprayCarry[i]);
                    sprayCarry[i]-=count;
                    bool dirt = count > 0 && (!onSnowMap || snow.DirtyAt(hit.point));
                    if (count > 0 && spinning)
                    {
                        // Drive torque can briefly drop to zero during a burnout shift.
                        float direction = burnout ? 1f : Mathf.Sign(wheel.motorTorque);
                        var backward = -hit.forwardDir.normalized * direction;
                        var outward = i % 2 == 0 ? -side : side;
                        var origin = hit.point + backward * (wheel.radius * .7f);
                        if (snow.WithinSnowBounds(origin.x, origin.z))
                            origin.y = Mathf.Max(origin.y, snow.SnowSurfaceY(GroundPoint(origin)));
                        snow.ThrowSpinSpray(origin, backward, outward, spin, dirt, count);
                    }
                    else if (count > 0 && slide > 0f)
                    {
                        var origin = hit.point;
                        if (onSnowMap)
                            origin.y = Mathf.Max(origin.y, snow.SnowSurfaceY(GroundPoint(origin)));
                        snow.ThrowDriftSpray(origin, motion, side * lateral, dirt, count);
                    }
                    else if(count>0)
                    {
                        var outward=i%2==0 ? -side : side;
                        var kick=motion*.5f+outward*(1f+slip)+side*lateral*.3f
                            -hit.forwardDir*(Mathf.Sign(wheel.motorTorque)*spin*5f);
                        snow.ThrowWheelSpray(hit.point,new Vector3(kick.x,0,kick.z),dirt,count);
                    }
                }
                if (!onSnowMap) { connected[i]=false; continue; }
                float distance=Vector3.Distance(previous[i],hit.point);
                // Reject resets/pooling teleports, not ordinary high-speed FixedUpdate segments.
                float maximum=Mathf.Max(1.5f,vehicle.SpeedKph/3.6f*Time.fixedDeltaTime*3f);
                bool join=connected[i] && wasOnRim[i]==onRim && (streetBanks || surfaces[i]==hit.collider) && distance<maximum;
                float skid=Mathf.Max(spin,Mathf.Max(slide,braking));
                if(!join || distance>0.015f || skid>previousSkid[i]+1f/255f)
                {
                    var from=join ? previous[i] : hit.point;
                    if (streetBanks)
                    {
                        if (!join) treadTravel[i] = 0;
                        treadTravel[i] = snow.StampStreetTyre(from, hit.point, treadTravel[i], skid, onRim);
                    }
                    else snow.Stamp(from,hit.point,join?sides[i]:side,side,onRim ? .14f : .185f,skid,join?previousSkid[i]:skid,tyre:true);
                    wasOnRim[i]=onRim;
                    previousSkid[i]=skid;
                    previous[i]=hit.point; sides[i]=side; surfaces[i]=hit.collider; Samples++;
                }
                connected[i]=true;
            }
            if(grounded && vehicle.wheels.Length==4 && vehicle.wheels[0] && vehicle.wheels[1] && vehicle.wheels[2] && vehicle.wheels[3])
                SweepHull(snow, drawDetail);
            else haveHull=false;
        }
        void UpdateTreadSnow(int index, bool freshSnow, float metres)
        {
            var tyre = tyres[index];
            if (!tyre) return;
            float amount = Mathf.MoveTowards(treadSnow[index], freshSnow ? 1f : 0f,
                metres / (freshSnow ? 3f : 36f));
            if (amount == treadSnow[index]) return;
            treadSnow[index] = amount;
            tyre.GetPropertyBlock(treadBlock);
            treadBlock.SetFloat(TreadSnow, amount);
            tyre.SetPropertyBlock(treadBlock);
        }
        float Wheelspin(WheelCollider wheel,WheelHit hit,Vector3 motion)
        {
            float direction=Mathf.Sign(wheel.motorTorque);
            float tread=wheel.rpm*wheel.radius*(2f*Mathf.PI/60f)*direction;
            float road=Vector3.Dot(motion,hit.forwardDir)*direction;
            float excess=tread-road;
            // Both tests matter: RPM oscillates near rest, and at speed a small
            // tread/road mismatch is normal even when the tyre has traction.
            float spin=Mathf.InverseLerp(.08f,.85f,excess)*Mathf.InverseLerp(.05f,.24f,excess/Mathf.Max(1f,tread));
            spin*=Mathf.InverseLerp(.08f,.45f,Mathf.Abs(wheel.motorTorque)/Mathf.Max(1f,vehicle.rearWheelTorque));
            return tread<.2f ? 0f : spin;
        }
        static Vector2 GroundPoint(Vector3 point) => new Vector2(point.x,point.z);
        static float WheelBottom(WheelCollider wheel)
        {
            if (!wheel.enabled) return wheel.transform.position.y - wheel.radius;
            if(wheel.GetGroundHit(out var hit)) return hit.point.y;
            wheel.GetWorldPose(out var centre,out _);
            return centre.y-wheel.radius*Mathf.Abs(wheel.transform.lossyScale.y);
        }
        void SweepHull(DeformableSnow snow, bool drawDetail)
        {
            if (haveHull && vehicle.body.IsSleeping()) return;
            var wheels = vehicle.wheels;
            Vector2 frontLeft = GroundPoint(wheels[0].transform.position);
            Vector2 frontRight = GroundPoint(wheels[1].transform.position);
            Vector2 rearLeft = GroundPoint(wheels[2].transform.position);
            Vector2 rearRight = GroundPoint(wheels[3].transform.position);
            Vector2 wheelbase = (frontLeft + frontRight - rearLeft - rearRight) * .5f;
            Vector2 forward = wheelbase.normalized;
            Vector2 right = new Vector2(forward.y, -forward.x);
            float track = Vector2.Distance(frontRight, frontLeft);
            Vector2 centre = (frontLeft + frontRight + rearLeft + rearRight) * .25f;
            float halfLength = wheelbase.magnitude * .5f + .75f;
            float halfWidth = track * .5f + .17f;
            if (hull)
            {
                centre = GroundPoint(hull.transform.TransformPoint(hull.center));
                halfWidth = GroundPoint(hull.transform.TransformVector(Vector3.right * hull.size.x)).magnitude * .5f;
                halfLength = GroundPoint(hull.transform.TransformVector(Vector3.forward * hull.size.z)).magnitude * .5f;
            }
            bool reset = !haveHull || Vector2.Distance(centre, lastCentre) > Mathf.Max(1.5f, vehicle.SpeedKph / 3.6f * Time.fixedDeltaTime * 3f);
            lastCentre = centre;
            haveHull = true;
            for (int i = 0; i < 4; i++) wheelBottoms[i] = WheelBottom(wheels[i]);

            SweepFace(snow, 0, centre + forward*halfLength, forward, halfWidth, track, 0, 1, reset, drawDetail);
            SweepFace(snow, 1, centre - forward*halfLength, -forward, halfWidth, track, 3, 2, reset, drawDetail);
            SweepFace(snow, 2, centre - right*halfWidth, -right, halfLength, wheelbase.magnitude, 2, 0, reset, drawDetail);
            SweepFace(snow, 3, centre + right*halfWidth, right, halfLength, wheelbase.magnitude, 1, 3, reset, drawDetail);
        }

        void SweepFace(DeformableSnow snow, int index, Vector2 centre, Vector2 normal, float halfSpan,
            float wheelSpan, int firstWheel, int secondWheel, bool reset, bool drawDetail)
        {
            ref FaceSweep face = ref faces[index];
            Vector2 tangent = new Vector2(normal.y, -normal.x);
            Vector2 left = centre - tangent*halfSpan, right = centre + tangent*halfSpan;
            if (reset)
            {
                face = new FaceSweep { left = left, right = right };
                return;
            }
            // At a turning corner the two ends of one face can move in opposite directions.
            float leftTravel = Vector2.Dot(left-face.left, normal);
            float rightTravel = Vector2.Dot(right-face.right, normal);
            float advance = Mathf.Max(leftTravel, rightTravel);
            if (advance <= 0f)
            {
                face.left = left;
                face.right = right;
                face.inBank = false;
                face.wetSegments = 0;
                face.burstUntil = 0f;
                return;
            }
            if (advance < .06f)
            {
                // Retain small outward steps, but never accumulate a long sweep along a bank.
                face.left += tangent * Vector2.Dot(left-face.left, tangent);
                face.right += tangent * Vector2.Dot(right-face.right, tangent);
                if (vehicle.body.linearVelocity.sqrMagnitude < .0001f && vehicle.body.angularVelocity.sqrMagnitude < .0001f) return;
            }
            float from = leftTravel < 0f ? leftTravel / (leftTravel-rightTravel) : 0f;
            float to = rightTravel < 0f ? leftTravel / (leftTravel-rightTravel) : 1f;
            Vector2 start = Vector2.Lerp(left,right,from), end = Vector2.Lerp(left,right,to);
            Vector2 edge = (start + end) * .5f;
            float width = halfSpan * (to-from);
            if (width < .01f) return;
            float firstY = wheelBottoms[firstWheel], secondY = wheelBottoms[secondWheel];
            float Bottom(float t) => Mathf.Lerp(firstY, secondY, .5f + (2f*t-1f)*halfSpan / Mathf.Max(.01f,wheelSpan));
            var bottoms = new Vector2(Bottom(from), Bottom(to));
            float depth = snow.SnowInFront(edge,normal,width,bottoms,2f*width,out var contact,out float peak);
            Vector3 outward = new Vector3(normal.x,0,normal.y);
            // Keep the segment indices fixed on the hull as it turns or enters the bank obliquely.
            int segments = Mathf.Clamp(Mathf.CeilToInt(2f*halfSpan / .20f), 1, 32);
            float segmentWidth = 2f*halfSpan / segments;
            uint wetSegments = 0;
            for (int i = 0; drawDetail && i < segments; i++)
            {
                float t = (i + .5f) / segments;
                if (t < from || t > to) continue;
                float excess = snow.PloughDepthAt(Vector2.Lerp(left, right, t), Bottom(t), out var sample);
                if (excess <= 0f) continue;
                float normalSpeed = Vector3.Dot(vehicle.body.GetPointVelocity(sample), outward);
                if (normalSpeed < .35f) continue;
                uint bit = 1u << i;
                bool entering = (face.wetSegments & bit) == 0;
                snow.ThrowImpactSnow(sample, normal, normalSpeed, excess, segmentWidth, entering);
                wetSegments |= bit;
            }
            face.wetSegments = wetSegments;

            var motion = vehicle.body.GetPointVelocity(contact);
            float speed = Mathf.Max(0f, Vector3.Dot(motion,outward));
            if (peak > 0 && speed > .01f)
            {
                if (!face.inBank)
                {
                    face.entrySpeed = speed;
                    face.burstUntil = Time.fixedTime + BurstDuration;
                }
                face.inBank = true;
                face.clearTravel = 0;
                // At a crawl the bank compacts as the hull advances. Applying full
                // plough resistance at zero speed cancels nearly all wheel traction.
                float compaction = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,3f,speed));
                float resistance = depth * (2f*width) * (6500f*compaction + 150f*speed*speed);
                float stopForce = vehicle.body.mass * Mathf.Max(0f,Vector3.Dot(vehicle.body.linearVelocity,outward)) / Time.fixedDeltaTime;
                vehicle.body.AddForce(-outward * Mathf.Min(resistance,stopForce));
            }
            else
            {
                face.clearTravel += speed * Time.fixedDeltaTime;
                if (face.clearTravel >= 1.5f) face.inBank = false;
            }
            if (advance < .06f) return;
            float impact = Mathf.InverseLerp(1f,24f,face.entrySpeed) * Mathf.Clamp01((face.burstUntil-Time.fixedTime)/BurstDuration);
            float airborneFraction = .14f * (.075f + 1.25f*impact);
            Vector2 oldStart = Vector2.Lerp(face.left,face.right,from), oldEnd = Vector2.Lerp(face.left,face.right,to);
            int steps = Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Vector2.Distance(oldStart,start),Vector2.Distance(oldEnd,end))/.16f));
            for (int i=1; i<=steps; i++)
            {
                float t = i/(float)steps;
                Vector2 a = Vector2.Lerp(oldStart,start,t), b = Vector2.Lerp(oldEnd,end,t);
                Vector2 span = b-a;
                Vector2 direction = new Vector2(-span.y,span.x).normalized;
                snow.PushSnow((a+b)*.5f,direction,span.magnitude*.5f,bottoms,2f*width,airborneFraction);
            }
            face.left = left;
            face.right = right;
        }
    }
}
