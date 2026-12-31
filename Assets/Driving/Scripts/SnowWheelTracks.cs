using UnityEngine;
namespace Driving
{
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(100)]
    public sealed class SnowWheelTracks : MonoBehaviour
    {
        internal DeformableSnow streetBanks;
        VehicleController vehicle;
        HullSweep tractor, trailer;
        static Matrix4x4 lastProjection;
        static readonly Plane[] viewPlanes = new Plane[6];
        readonly MeshRenderer[] tyres = new MeshRenderer[VehicleController.MaxTrackWheels];
        readonly float[] treadSnow = new float[VehicleController.MaxTrackWheels];
        readonly float[] holdSnow = new float[VehicleController.MaxTrackWheels];
        static readonly int TreadRadius = Shader.PropertyToID("_TreadRadius");
        static readonly int TreadSnow = Shader.PropertyToID("_TreadSnow");
        MaterialPropertyBlock treadBlock;
        readonly Vector3[] previous=new Vector3[VehicleController.MaxTrackWheels], sides=new Vector3[VehicleController.MaxTrackWheels];
        readonly bool[] connected=new bool[VehicleController.MaxTrackWheels], wasOnRim=new bool[VehicleController.MaxTrackWheels];
        readonly float[] sprayCarry=new float[VehicleController.MaxTrackWheels];
        readonly float[] previousSkid=new float[VehicleController.MaxTrackWheels], treadTravel=new float[VehicleController.MaxTrackWheels];
        readonly Collider[] surfaces=new Collider[VehicleController.MaxTrackWheels];
        struct FaceSweep
        {
            public Vector2 left, right;
            public bool inBank;
            public uint wetSegments;
            public float clearTravel, burstUntil, entrySpeed;
        }
        sealed class HullSweep
        {
            public readonly FaceSweep[] faces = new FaceSweep[4]; // front, rear, left, right
            public readonly BoxCollider hull;
            public bool active;
            public Vector2 lastCentre;

            public HullSweep(BoxCollider[] boxes, Rigidbody body)
            {
                foreach (var box in boxes)
                    if (!box.isTrigger && box.attachedRigidbody == body && (!hull || box.size.z > hull.size.z))
                        hull = box;
            }
        }
        readonly float[] wheelBottoms = new float[VehicleController.MaxTrackWheels];
        const float BurstDuration = .12f;
        public long Samples { get; private set; }

        internal void BindStreet(DeformableSnow banks)
        {
            streetBanks = banks;
        }

        internal bool DrawDetail(Camera camera)
        {
            if (!camera) return true;
            var projection = camera.cullingMatrix;
            if (!lastProjection.Equals(projection))
            {
                GeometryUtility.CalculateFrustumPlanes(projection, viewPlanes);
                lastProjection = projection;
            }
            // The rear section can enter the view while the tractor is still outside.
            if (Visible(tractor?.hull)) return true;
            if (Visible(trailer?.hull)) return true;
            if (tractor?.hull) return false;
            return GeometryUtility.TestPlanesAABB(viewPlanes, new Bounds(transform.position, new Vector3(3, 3, 6)));

            static bool Visible(BoxCollider hull)
            {
                if (!hull || !hull.enabled) return false;
                var bounds = hull.bounds;
                bounds.Expand(1f); // include wheel contact and the ends of the bumpers
                return GeometryUtility.TestPlanesAABB(viewPlanes, bounds);
            }
        }

        void Awake()
        {
            vehicle=GetComponent<VehicleController>();
            var visuals = GetComponent<VehicleVisuals>();
            if (visuals && visuals.visuals != null)
                for (int i = 0; i < Mathf.Min(tyres.Length, visuals.visuals.Length); i++)
                {
                    var hub = visuals.visuals[i];
                    if (!hub) continue;
                    var tire = hub.Find("Tire");
                    tyres[i] = (tire ? tire : hub).GetComponent<MeshRenderer>();
                }
            treadBlock = new MaterialPropertyBlock();
            // The bus carries each body collider on a child mesh.
            var bus = GetComponent<ArticulatedBus>();
            var boxes = bus ? GetComponentsInChildren<BoxCollider>() : GetComponents<BoxCollider>();
            tractor = new HullSweep(boxes, vehicle.body);
            if (bus) trailer = new HullSweep(boxes, bus.trailer);
        }
        VehicleSnowCover cover;
        Streets.StreetGround parkingGround;
        Streets.StreetGround.ParkingSpace frontSpace, rearSpace;

        void OnEnable()
        {
            BreakTrails();
            cover = GetComponent<VehicleSnowCover>();
        }

        bool departed;

        internal void ResetParking()
        {
            ClearParking();
            departed = false;
        }

        void OnDisable() => ClearParking();

        void ClearParking()
        {
            if (parkingGround == null) return;
            parkingGround.SetParking(frontSpace, false);
            if (rearSpace != null) parkingGround.SetParking(rearSpace, false);
            frontSpace = rearSpace = null;
            parkingGround = null;
        }

        void LateUpdate()
        {
            if (departed) return;
            if (parkingGround != null && (!frontSpace.Contains(tractor.hull) ||
                rearSpace != null && !rearSpace.Contains(trailer.hull)))
            {
                ClearParking();
                departed = true;
                return;
            }
            var ground = streetBanks ? streetBanks.StreetGround : null;
            if (ground != parkingGround) ClearParking();
            if (ground == null || !ground.HasSnow || !cover || !cover.isActiveAndEnabled ||
                cover.RemainingPercent == 0 || !tractor.hull)
            {
                ClearParking();
                return;
            }
            if (parkingGround != null || !cover.StartsWithSnow) return;
            parkingGround = ground;
            ground.SetParking(frontSpace = new(tractor.hull), true);
            if (trailer?.hull) ground.SetParking(rearSpace = new(trailer.hull), true);
        }

        public void BreakTrails()
        {
            if (tractor != null) tractor.active = false;
            if (trailer != null) trailer.active = false;
            System.Array.Clear(connected, 0, connected.Length);
        }
        void FixedUpdate()
        {
#if UNITY_EDITOR
            using var measureWheelSnow = DriveMarkers.Measure(DrivePart.WheelSnow);
#endif
            if (WorldAtmosphere.PhysicsOff || !vehicle || !vehicle.body || vehicle.body.isKinematic)
            { BreakTrails(); return; }
            var snow=streetBanks ? streetBanks : DeformableSnow.Active;
            var wheels = vehicle.TrackWheels;
            if (wheels == null) return;
            bool snowy = snow && (!streetBanks || streetBanks.HasStreetSnow);
            bool tracks = snowy && !WorldAtmosphere.SnowTracksOff;
            if (!tracks)
            {
                BreakTrails();
                if (!snowy && !System.Array.Exists(treadSnow, amount => amount > 0)) return;
            }
            if (streetBanks && trailer == null && tractor.active && vehicle.body.IsSleeping()) return;
            if (!DrawDetail(Camera.main))
            {
                BreakTrails();
                return;
            }
            bool grounded=false, rearGrounded=false;
            float dt = Time.fixedDeltaTime;
            float maximum = Mathf.Max(1.5f,vehicle.SpeedKph/3.6f*dt*3f);
            int hitMask = 0;
            for(int i=0;i<Mathf.Min(connected.Length,wheels.Length);i++)
            {
                var wheel=wheels[i];
                if(!wheel || !wheel.enabled || !wheel.GetGroundHit(out var hit)) { connected[i]=false; continue; }
                // SweepHull uses these same contacts before the next physics step.
                hitMask |= 1 << i;
                wheelBottoms[i] = hit.point.y;
                bool onSnowMap = snowy && (streetBanks ? snow.StreetContact(hit) : DeformableSnow.Covers(hit.point));
                if (i < 4) grounded |= onSnowMap;
                else rearGrounded |= onSnowMap;
                var body = i < 4 ? vehicle.body : wheel.attachedRigidbody;
                var motion=Vector3.ProjectOnPlane(body.GetPointVelocity(hit.point),hit.normal);
                float speed=motion.magnitude;
                bool onRim = vehicle.OnRim(i);
                float radius = wheel.radius;
                float treadSpeed = wheel.rpm * radius * (Mathf.PI / 30f);
                float rolling = Mathf.Max(speed, Mathf.Abs(treadSpeed));
                if (!onRim && tyres[i] && rolling > .08f)
                    UpdateTreadSnow(i, onSnowMap && snow.PacksTyre(hit.point), rolling, dt);
                if (!tracks)
                {
                    connected[i] = false;
                    continue;
                }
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
                    float lockup=Mathf.Clamp01((forwardSpeed-Mathf.Abs(treadSpeed))/Mathf.Max(.5f,forwardSpeed));
                    braking=brake*Mathf.InverseLerp(.1f,1f,speed)*Mathf.Lerp(.35f,1f,lockup);
                }
                bool burnout = i >= 2 && i < 4 && vehicle.BrakeBurnout && vehicle.EngineRunning;
                float spin;
                float torque = wheel.motorTorque;
                if (burnout)
                {
                    // A shift cuts drive torque while the tyre is still throwing snow.
                    float excess = treadSpeed - Vector3.Dot(motion, hit.forwardDir);
                    spin = Mathf.InverseLerp(.4f, 4f, excess);
                }
                else spin = torque!=0f ? Wheelspin(torque,treadSpeed,hit,motion) : 0f;
                float jet = spin * (1f - Mathf.InverseLerp(.5f, 2f, speed));
                if(snow.WheelSprayEnabled && (onSnowMap || jet > 0f || slide > 0f || burnout && spin > 0f))
                {
                    float slip=Mathf.Max(spin,slide);
                    bool spinning = slide <= 0f && (burnout || jet > 0f);
                    float rate = burnout && spinning ? 160f * spin : Mathf.Min(speed,15f)*1.5f + slip*48f
                        + jet * (spinning ? 96f : 16f);
                    sprayCarry[i] += rate * dt;
                    int count=Mathf.FloorToInt(sprayCarry[i]);
                    sprayCarry[i]-=count;
                    bool dirt = count > 0 && (!onSnowMap || snow.DirtyAt(hit.point));
                    if (count > 0 && spinning)
                    {
                        // Drive torque can briefly drop to zero during a burnout shift.
                        float direction = burnout ? 1f : Mathf.Sign(torque);
                        var backward = -hit.forwardDir.normalized * direction;
                        var outward = i % 2 == 0 ? -side : side;
                        var origin = hit.point + backward * (radius * .7f);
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
                            -hit.forwardDir*(Mathf.Sign(torque)*spin*5f);
                        snow.ThrowWheelSpray(hit.point,new Vector3(kick.x,0,kick.z),dirt,count);
                    }
                }
                if (!onSnowMap) { connected[i]=false; continue; }
                float distance=Vector3.Distance(previous[i],hit.point);
                // Reject resets/pooling teleports, not ordinary high-speed FixedUpdate segments.
                bool join=connected[i] && wasOnRim[i]==onRim && (streetBanks || surfaces[i]==hit.collider) && distance<maximum;
                float skid=Mathf.Max(spin,Mathf.Max(slide,braking));
                if(!join || distance>0.015f || skid>previousSkid[i]+1f/255f)
                {
                    var from=join ? previous[i] : hit.point;
                    var fromSide = join ? sides[i] : side;
                    float twin = vehicle.TwinOffset(i);
                    if (streetBanks)
                    {
                        if (!join) treadTravel[i] = 0;
                        if (twin != 0f)
                            snow.StampStreetTyre(from + fromSide*twin, hit.point + side*twin, treadTravel[i], skid, onRim);
                        treadTravel[i] = snow.StampStreetTyre(from, hit.point, treadTravel[i], skid, onRim);
                    }
                    else
                    {
                        float width = onRim ? .14f : trailer != null ? .21f : .185f;
                        float lastSkid = join ? previousSkid[i] : skid;
                        snow.Stamp(from,hit.point,fromSide,side,width,skid,lastSkid,tyre:true);
                        if (twin != 0f)
                            snow.Stamp(from + fromSide*twin,hit.point + side*twin,fromSide,side,width,skid,lastSkid,tyre:true);
                    }
                    wasOnRim[i]=onRim;
                    previousSkid[i]=skid;
                    previous[i]=hit.point; sides[i]=side; surfaces[i]=hit.collider; Samples++;
                }
                connected[i]=true;
            }
            if (!tracks) return;
            if (grounded && wheels.Length >= 4 && wheels[0] && wheels[1] && wheels[2] && wheels[3])
                SweepHull(snow, tractor, vehicle.body, 0, 2, hitMask);
            else tractor.active = false;
            if (trailer == null) return;
            if (rearGrounded && wheels.Length == 6 && wheels[4] && wheels[5] && trailer.hull)
                SweepHull(snow, trailer, trailer.hull.attachedRigidbody, 4, 4, hitMask);
            else trailer.active = false;
        }
        internal void UpdateTreadSnow(int index, bool freshSnow, float speed, float dt)
        {
            var tyre = tyres[index];
            if (!tyre) return;
            // Keep packed snow through short gaps in the cover. Once the wheel
            // has rolled on clear ground for two seconds it sheds snow by distance.
            if (freshSnow) holdSnow[index] = 2f;
            else
            {
                float held = Mathf.Min(dt, holdSnow[index]);
                holdSnow[index] -= held;
                dt -= held;
            }
            float amount = Mathf.MoveTowards(treadSnow[index], freshSnow ? 1f : 0f,
                speed * dt / (freshSnow ? 3f : 42f));
            if (amount == treadSnow[index]) return;
            treadSnow[index] = amount;
            tyre.GetPropertyBlock(treadBlock);
            treadBlock.SetFloat(TreadRadius, tyre.localBounds.extents.y);
            treadBlock.SetFloat(TreadSnow, amount);
            tyre.SetPropertyBlock(treadBlock);
        }
        float Wheelspin(float torque,float treadSpeed,WheelHit hit,Vector3 motion)
        {
            float direction=Mathf.Sign(torque);
            float tread=treadSpeed*direction;
            float road=Vector3.Dot(motion,hit.forwardDir)*direction;
            float excess=tread-road;
            // Both tests matter: RPM oscillates near rest, and at speed a small
            // tread/road mismatch is normal even when the tyre has traction.
            float spin=Mathf.InverseLerp(.08f,.85f,excess)*Mathf.InverseLerp(.05f,.24f,excess/Mathf.Max(1f,tread));
            spin*=Mathf.InverseLerp(.08f,.45f,Mathf.Abs(torque)/Mathf.Max(1f,vehicle.rearWheelTorque));
            return tread<.2f ? 0f : spin;
        }
        static Vector2 GroundPoint(Vector3 point) => new Vector2(point.x,point.z);
        static float AirborneWheelBottom(WheelCollider wheel)
        {
            if (!wheel.enabled) return wheel.transform.position.y - wheel.radius;
            wheel.GetWorldPose(out var centre,out _);
            return centre.y-wheel.radius*Mathf.Abs(wheel.transform.lossyScale.y);
        }
        void SweepHull(DeformableSnow snow, HullSweep sweep, Rigidbody body, int front, int rear, int hitMask)
        {
            if (sweep.active && body.IsSleeping()) return;
            var wheels = vehicle.TrackWheels;
            var hull = sweep.hull;
            Vector2 frontLeft = GroundPoint(wheels[front].transform.position);
            Vector2 frontRight = GroundPoint(wheels[front+1].transform.position);
            Vector2 rearLeft = GroundPoint(wheels[rear].transform.position);
            Vector2 rearRight = GroundPoint(wheels[rear+1].transform.position);
            Vector2 wheelbase = (frontLeft + frontRight - rearLeft - rearRight) * .5f;
            // A single-axle trailer pushes with its own heading, independent of steering.
            Vector2 forward = front == rear ? GroundPoint(body.rotation * Vector3.forward).normalized : wheelbase.normalized;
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
            bool reset = !sweep.active || Vector2.Distance(centre, sweep.lastCentre) >
                Mathf.Max(1.5f, body.linearVelocity.magnitude * Time.fixedDeltaTime * 3f);
            sweep.lastCentre = centre;
            sweep.active = true;
            for (int i = front; i <= rear+1; i++)
                if ((hitMask & (1 << i)) == 0) wheelBottoms[i] = AirborneWheelBottom(wheels[i]);

            SweepFace(snow, body, ref sweep.faces[0], centre + forward*halfLength, forward, halfWidth, track, front, front+1, reset);
            SweepFace(snow, body, ref sweep.faces[1], centre - forward*halfLength, -forward, halfWidth, track, rear+1, rear, reset);
            SweepFace(snow, body, ref sweep.faces[2], centre - right*halfWidth, -right, halfLength, wheelbase.magnitude, rear, front, reset);
            SweepFace(snow, body, ref sweep.faces[3], centre + right*halfWidth, right, halfLength, wheelbase.magnitude, front+1, rear+1, reset);
        }

        void SweepFace(DeformableSnow snow, Rigidbody body, ref FaceSweep face, Vector2 centre, Vector2 normal,
            float halfSpan, float wheelSpan, int firstWheel, int secondWheel, bool reset)
        {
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
                if (body.linearVelocity.sqrMagnitude < .0001f && body.angularVelocity.sqrMagnitude < .0001f) return;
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
            for (int i = 0; i < segments; i++)
            {
                float t = (i + .5f) / segments;
                if (t < from || t > to) continue;
                float excess = snow.PloughDepthAt(Vector2.Lerp(left, right, t), Bottom(t), out var sample);
                if (excess <= 0f) continue;
                float normalSpeed = Vector3.Dot(body.GetPointVelocity(sample), outward);
                if (normalSpeed < .35f) continue;
                uint bit = 1u << i;
                bool entering = (face.wetSegments & bit) == 0;
                snow.ThrowImpactSnow(sample, normal, normalSpeed, excess, segmentWidth, entering);
                wetSegments |= bit;
            }
            face.wetSegments = wetSegments;

            var motion = body.GetPointVelocity(contact);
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
                float stopForce = body.mass * Mathf.Max(0f,Vector3.Dot(body.linearVelocity,outward)) / Time.fixedDeltaTime;
                body.AddForce(-outward * Mathf.Min(resistance,stopForce));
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
