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
            public int secondMount;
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
            if (isE34) lid.Shape.GetComponent<PhysicalLid>().BindTailLights(source);
            return lid;
        }

        void StrikePlate(Plate plate, Vector3 point, float speed, EndCrush crush)
        {
            var view = plate.view;
            string bumper = plate.front ? "Front bumper" : "Rear bumper";
            // Bind once, on the first collision. Both bolts follow cumulative mesh damage.
            if (plate.support == null)
            {
                plate.support = (!plate.front && plate.frame ? panelState.panels.Find(p => p.filter.name == "Light_Panel_Rear") : null)
                    ?? panelState.panels.Find(p => p.filter.transform == plate.parent)
                    ?? (useW140Panels ? panelState.panels.Find(p =>
                        p.filter.name == (plate.front ? "Bumper_Front" : "Bumper_Rear")) : null)
                    ?? panelState.frontSupport
                    ?? panelState.panels.Find(p => p.filter.name == bumper ||
                        p.filter.name == (plate.front ? "Bumper_F" : "Bumper_R"))
                    ?? panelState.panels.Find(p => p.filter.name == "Body");
                if (plate.support != null)
                {
                    var sheet = plate.filter.transform;
                    plate.mountVertex = ClosestVertex(plate.support, sheet.TransformPoint(-.375f, 0, 0));
                    plate.secondMount = ClosestVertex(plate.support, sheet.TransformPoint(.375f, 0, 0));
                }
            }
            var panel = plate.support;
            if (panel != null && (!panel.filter || !panel.filter.transform.IsChildOf(transform)))
            {
                DropPlate(plate);
                return;
            }

            Vector3 Shift(int i) => panel == null ? Vector3.zero :
                panel.filter.transform.TransformVector(panel.vertices[i] - panel.rest[i]);
            var left = Shift(plate.mountVertex);
            var right = Shift(plate.secondMount);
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
            float load = 1f - Mathf.SmoothStep(0, 1, (Vector3.Distance(point, view.position) - .42f) / .65f);
            if (crush.depth > 0 && plate.front != crush.rear)
                load = Mathf.Max(load, crush.LateralLoad(0));

            if (travel < .0001f && load <= 0 && !plate.bent) return;
            view.position = origin + (left + right) * .5f;
            if (plate.frame)
            {
                view.localRotation = plate.rotation;
                var span = plate.filter.transform.TransformVector(.75f, 0, 0);
                view.rotation = Quaternion.FromToRotation(span, span + right - left) * view.rotation;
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
            var vertices = new Vector3[face * 2];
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
