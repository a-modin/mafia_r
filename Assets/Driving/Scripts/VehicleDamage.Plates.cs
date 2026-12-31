using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class VehicleDamage
    {
        [System.Serializable]
        sealed class Plate : Part
        {
            public MeshFilter filter;
            public Mesh original, bent, frame;
            public bool front;
            public SurfaceMount left, right;
            public float fold;
        }

        List<Plate> plates = new();

        void RegisterPlate(MeshFilter filter, bool front)
        {
            var view = filter.transform;
            // A framed plate is a single rigid part. Keep the printed quad in
            // the frame's local space throughout impact, detachment and repair.
            var frame = view.parent && view.parent.name == (front ? "Plate_Frame_Front" : "Plate_Frame_Rear")
                ? view.parent.GetComponent<MeshFilter>() : null;
            if (frame) view = frame.transform;
            plates.Add(new Plate {
                frame = frame ? frame.sharedMesh : null,
                front = front, filter = filter, original = filter.sharedMesh,
                view = view, parent = view.parent, position = view.localPosition,
                rotation = view.localRotation, scale = view.localScale
            });
        }

        DamagedLid CreateDamagedTrunk(Panel trunk)
        {
            // The plate has its own damage and detachment state. Transfer it to
            // the hinged lid without cloning a second, permanently fixed plate.
            var source = trunk.filter.transform;
            var plate = plates.Find(p => !p.detached && p.parent == source);
            var lid = new DamagedLid(source, body, trunk.mesh.bounds, canTearOff: false, attachment: plate?.view);
            if (isE34 || audi80) lid.Shape.GetComponent<PhysicalLid>().BindTailLights(source);
            return lid;
        }

        void StrikePlate(Plate plate, Vector3 point, float speed, EndCrush crush)
        {
            var view = plate.view;
            string bumper = plate.front ? "Front bumper" : "Rear bumper";
            // Bind once, on the first collision. Both bolts follow cumulative mesh damage.
            if (plate.support == null)
            {
                // Moving lids take precedence. The UAZ and ZAZ rear frames
                // sit on the apron, while the Samara front is on its bumper.
                plate.support = panelState.panels.Find(p => p.filter.transform == plate.parent)
                    ?? panelState.panels.Find(p => p.filter.name == (plate.front ? "Bumper_Front" : "Light_Panel_Rear"))
                    ?? panelState.panels.Find(p => p.filter.name == "Body")
                    ?? panelState.panels.Find(p => p.filter.name == bumper ||
                        p.filter.name == (plate.front ? "Bumper_F" : "Bumper_R"));
                if (plate.support != null)
                {
                    var sheet = plate.filter.transform;
                    var toSheet = sheet.worldToLocalMatrix * plate.support.filter.transform.localToWorldMatrix;
                    var indices = plate.support.mesh.triangles;
                    plate.left = BindMount(plate.support, indices, toSheet, -.375f, sheet.TransformPoint(-.375f,0,0));
                    plate.right = BindMount(plate.support, indices, toSheet, .375f, sheet.TransformPoint(.375f,0,0));
                }
            }
            var panel = plate.support;
            if (panel != null && (!panel.filter || !panel.filter.transform.IsChildOf(transform)))
            {
                DropPlate(plate);
                return;
            }

            var left = panel == null ? Vector3.zero : plate.left.Displacement(panel);
            var right = panel == null ? Vector3.zero : plate.right.Displacement(panel);
            // Panel displacements are measured on the hidden source, while
            // the physical trunk may already have swung open.
            if (view.parent != plate.parent)
            {
                var swing = view.parent.rotation * Quaternion.Inverse(plate.parent.rotation);
                left = swing * left;
                right = swing * right;
            }
            var origin = view.parent.TransformPoint(plate.position);
            float travel = Mathf.Max(left.magnitude, right.magnitude);
            float load = 1f - Mathf.SmoothStep(0, 1, (Vector3.Distance(point, plate.filter.transform.position) - .42f) / .65f);
            if (crush.depth > 0 && plate.front != crush.rear)
                load = Mathf.Max(load, crush.LateralLoad(transform.InverseTransformPoint(plate.filter.transform.position).x));

            if (travel < .0001f && load <= 0 && !plate.bent) return;
            view.position = origin + (left + right) * .5f;
            if (plate.frame)
            {
                view.localRotation = plate.rotation;
                // Imported frames may have their pivot at the car origin.
                var centre = plate.filter.transform.position;
                var span = plate.filter.transform.TransformVector(.75f, 0, 0);
                view.rotation = Quaternion.FromToRotation(span, span + right - left) * view.rotation;
                view.position += centre - plate.filter.transform.position;
                if ((cruiser || zj || audi80) && panel != null)
                {
                    // The bumper and tailgate can bow between the two bolts.
                    // Keep the rigid frame clear until it comes off the mounts.
                    var sheet = plate.filter.transform;
                    var toPlate = sheet.worldToLocalMatrix * panel.filter.transform.localToWorldMatrix;
                    // On the ZJ the plate sits inside a stamped recess. Do not
                    // push it forward on the lip outside its 159 mm frame.
                    float halfHeight = zj && !plate.front ? .0795f / sheet.localScale.y :
                        audi80 ? .066f / sheet.localScale.y : .7f;
                    float halfWidth = audi80 ? .27f / sheet.localScale.x : .57f;
                    float clearance = 0f;
                    foreach (var vertex in panel.vertices)
                    {
                        var p = toPlate.MultiplyPoint3x4(vertex);
                        if (Mathf.Abs(p.x) < halfWidth && Mathf.Abs(p.y) < halfHeight)
                            clearance = Mathf.Max(clearance, .0005f - p.z);
                    }
                    view.position -= sheet.forward * clearance;
                }
            }
            else
            {
                plate.fold = Mathf.Min(.055f, plate.fold + .005f * (speed - 2.5f) * load);
                BendPlate(plate, view.InverseTransformVector(right - left));
            }
            if (speed * load >= detachSpeed || travel >= .11f || (right - left).magnitude >= .08f)
                DropPlate(plate);
        }

        // Two independent faces keep the sheet visible as it tumbles. Bolt columns 1 and 7
        // stay flush while the edges curl and a diagonal crease rises between them.
        static void BendPlate(Plate plate, Vector3 delta)
        {
            const int columns = 9, face = columns * 2;
            bool rail = plate.original.vertexCount > 4;
            var vertices = new Vector3[face * 2 + (rail ? 8 : 0)];
            if (rail) VehicleController.SetPlateRail(vertices, plate.original.bounds.max.z, delta);
            for (int i = 0; i < face; i++)
            {
                float x = (i / 2 - 4) / 8f, y = i % 2 - .5f;
                float curl = Mathf.Abs(x) > .375f ? .85f + y * .3f :
                    Mathf.Max(0, 1 - Mathf.Abs(x + .1f * y) * 3.2f);
                vertices[i] = vertices[i + face] = delta * (x / .75f)
                    + new Vector3(x, y, -curl * plate.fold);
            }
            if (!plate.bent)
            {
                var uv = new Vector2[vertices.Length];
                var indices = new List<int>();
                for (int i = 0; i < face; i++)
                    uv[i] = uv[i + face] = new Vector2(i / 2 / 8f, i % 2);
                for (int i = 0; i < face - 2; i += 2)
                {
                    int b = i + face;
                    indices.AddRange(new[] { i,i+1,i+2, i+2,i+1,i+3, b,b+2,b+1, b+2,b+3,b+1 });
                }
                if (rail) VehicleController.AddPlateRail(indices, face * 2);
                plate.bent = new Mesh { name = "Bent registration", vertices = vertices, uv = uv };
                plate.bent.SetTriangles(indices, 0);
                plate.filter.sharedMesh = plate.bent;
            }
            else plate.bent.vertices = vertices;
            plate.bent.RecalculateNormals();
            plate.bent.RecalculateBounds();
        }

        void DropPlate(Plate plate)
        {
            if (!Application.isPlaying) return;
            if (!plate.frame && !plate.bent) BendPlate(plate, Vector3.zero);
            plate.detached = true;
            var view = plate.view;
            view.SetParent(null, true);
            var shape = view.gameObject.AddComponent<BoxCollider>();
            var bounds = plate.frame ? plate.frame.bounds : plate.bent.bounds;
            shape.center = bounds.center;
            shape.size = bounds.size + (plate.frame ? Vector3.zero : Vector3.forward * .01f);
            var rigid = view.gameObject.AddComponent<Rigidbody>();
            rigid.mass = .32f;
            rigid.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rigid.linearVelocity = (body ? body.GetPointVelocity(view.position) : Vector3.zero)
                - plate.filter.transform.forward * 1.1f;
            // The E34 registration sits in a recess above a projecting bumper.
            // Give the loose frame enough outward speed to clear that ledge.
            if (isE34 && !plate.front) rigid.linearVelocity -= transform.forward * 1.6f;
            rigid.angularVelocity = plate.filter.transform.right * 6f + plate.filter.transform.up * 2f;
            StartCoroutine(ClearSocket(plate, shape));
        }

        static void ResetPlateMesh(Plate plate)
        {
            if (plate.filter) plate.filter.sharedMesh = plate.original;
            if (plate.bent) Release(plate.bent);
            plate.bent = null;
            plate.fold = 0;
        }
    }
}
