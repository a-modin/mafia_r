using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Driving.Editor
{
    internal static class BlenderEntryBake
    {
        const string Folder = "Assets/Driving/Models/TripoHero/";
        const string Output = "Artifacts/CarEntry/";
        [Serializable] struct Pose { public Vector3 p; public Quaternion q; }
        [Serializable] sealed class Frame { public Pose[] bones; public Pose door; }
        [Serializable] sealed class Take { public string[] names; public Pose[] rest; public Frame[] frames; public float fps; }

        // Build transform curves in the existing mesh's bone axes. Blender and FBX
        // may choose different rolls for a bone even when its bind pose is identical.
        public static void Bake(bool exit = false)
        {
            string prefix = exit ? "CarExit" : "CarEntry";
            var take = JsonUtility.FromJson<Take>(File.ReadAllText(Output + (exit ? "clean-exit-source.json" : "clean-entry-source.json")));
            var hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Hero.fbx"));
            try
            {
                hero.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                hero.transform.localScale = Vector3.one * 1.8f;
                hero.GetComponent<Animator>().enabled = false;
                var all = hero.GetComponentsInChildren<Transform>(true);
                var bones = take.names.Select(n => all.Single(b => b.name == n)).ToArray();
                var bind = bones.Select(b => b.rotation).ToArray();
                int left = Array.IndexOf(take.names,"Left_UpperLeg"), right = Array.IndexOf(take.names,"Right_UpperLeg");
                int head = Array.IndexOf(take.names,"Head"), hip = Array.IndexOf(take.names,"Hips");
                Quaternion Axes(Vector3 lateral, Vector3 up) => Quaternion.LookRotation(Vector3.Cross(lateral,up),up);
                var restAxes = Axes(take.rest[right].p-take.rest[left].p,take.rest[head].p-take.rest[hip].p);
                var meshAxes = Axes(bones[right].position-bones[left].position,bones[head].position-bones[hip].position);
                var tracks = bones.Select(b => new Curves(AnimationUtility.CalculateTransformPath(b,hero.transform))).ToArray();
                var door = new Curves("");
                var car = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
                var panel = car.GetComponent<VehicleInteractions>().panels[0];
                var parentBasis = Quaternion.Inverse(panel.parent.rotation) * car.transform.rotation;
                for (int f = 0; f < take.frames.Length; f++)
                {
                    var frame = take.frames[f];
                    float time = f / take.fps;
                    for (int i = 0; i < bones.Length; i++)
                    {
                        var rotation = frame.bones[i].q * Quaternion.Inverse(take.rest[i].q) * restAxes * Quaternion.Inverse(meshAxes) * bind[i];
                        bones[i].SetPositionAndRotation(frame.bones[i].p, rotation);
                        tracks[i].Add(time,bones[i].localPosition,bones[i].localRotation);
                    }
                    var offset = panel.parent.InverseTransformVector(car.transform.TransformVector(frame.door.p));
                    door.Add(time,panel.localPosition + offset,parentBasis * frame.door.q * Quaternion.Inverse(parentBasis) * panel.localRotation);
                }
                var body = Save(prefix+"Body",tracks,take.fps);
                Save(prefix+"Door",new[] {door},take.fps);
                float max = 0;
                for (int f = 0; f < take.frames.Length; f++)
                {
                    body.SampleAnimation(hero,f/take.fps);
                    for (int i = 0; i < bones.Length; i++)
                        max = Mathf.Max(max,Vector3.Distance(bones[i].position,take.frames[f].bones[i].p));
                }
                File.WriteAllText(Output+(exit ? "exit-bake.txt" : "clean-bake.txt"),$"{bones.Length} bones, {take.frames.Length} frames, max position error {max:F6} m");
                if (max > .001f) throw new Exception("Baked bone positions differ from Blender: "+max);
            }
            finally { Object.DestroyImmediate(hero); }
        }

        internal sealed class PlaybackCheck
        {
            readonly Take source;
            readonly Transform car, panel;
            readonly Transform[] bones;
            readonly Vector3 origin;
            readonly Quaternion closed;
            public float BoneError, DoorError, AngleError;
            public int Samples;

            public PlaybackCheck(Transform car, Transform panel, Transform hero, bool exit = false)
            {
                source = JsonUtility.FromJson<Take>(File.ReadAllText(Output+(exit ? "clean-exit-source.json" : "clean-entry-source.json")));
                this.car=car;
                this.panel=panel;
                origin=car.InverseTransformPoint(panel.position);
                closed=Quaternion.Inverse(car.rotation)*panel.rotation;
                var all=hero.GetComponentsInChildren<Transform>(true);
                bones=source.names.Select(n=>all.Single(b=>b.name==n)).ToArray();
            }

            public void Check(float t)
            {
                float sample=t*(source.frames.Length-1);
                int i=Mathf.FloorToInt(sample);
                float blend=sample-i;
                var a=source.frames[i];
                var b=source.frames[Mathf.Min(i+1,source.frames.Length-1)];
                for(int j=0;j<bones.Length;j++)
                {
                    var expected=origin+Vector3.Lerp(a.bones[j].p,b.bones[j].p,blend);
                    BoneError=Mathf.Max(BoneError,Vector3.Distance(expected,car.InverseTransformPoint(bones[j].position)));
                }
                DoorError=Mathf.Max(DoorError,Vector3.Distance(origin,car.InverseTransformPoint(panel.position)));
                AngleError=Mathf.Max(AngleError,Quaternion.Angle(car.rotation*Quaternion.Slerp(a.door.q,b.door.q,blend)*closed,panel.rotation));
                Samples++;
            }
        }

        sealed class Curves
        {
            public readonly string path;
            public readonly List<Keyframe>[] keys = Enumerable.Range(0,7).Select(_=>new List<Keyframe>()).ToArray();
            Quaternion previous;
            public Curves(string path) { this.path = path; }
            public void Add(float time, Vector3 p, Quaternion q)
            {
                if (Quaternion.Dot(q,previous)<0) q = new Quaternion(-q.x,-q.y,-q.z,-q.w);
                previous=q;
                for (int i=0;i<7;i++) keys[i].Add(new Keyframe(time,i<3?p[i]:q[i-3]));
            }
        }

        static AnimationClip Save(string name, Curves[] tracks, float fps)
        {
            string path=Folder+"Resources/"+name+".anim";
            var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (!clip) { clip=new AnimationClip(); AssetDatabase.CreateAsset(clip,path); }
            clip.ClearCurves();
            clip.legacy=true;
            clip.frameRate=fps;
            var bindings=new List<EditorCurveBinding>();
            var curves=new List<AnimationCurve>();
            foreach (var track in tracks)
                for (int i=0;i<7;i++)
                {
                    string field=i<3?"m_LocalPosition."+"xyz"[i]:"m_LocalRotation."+"xyzw"[i-3];
                    bindings.Add(EditorCurveBinding.FloatCurve(track.path,typeof(Transform),field));
                    var keys = track.keys[i];
                    // Remove flat interior keys and interpolate linearly between
                    // sampled frames, matching a frame-by-frame Blender bake.
                    var reduced = keys.Where((k,j) => j == 0 || j == keys.Count-1 ||
                        Mathf.Abs(k.value-keys[j-1].value) > 1e-7f ||
                        Mathf.Abs(k.value-keys[j+1].value) > 1e-7f).ToArray();
                    for (int j=1;j<reduced.Length;j++)
                    {
                        float slope=(reduced[j].value-reduced[j-1].value)/(reduced[j].time-reduced[j-1].time);
                        reduced[j-1].outTangent=slope;
                        reduced[j].inTangent=slope;
                    }
                    curves.Add(new AnimationCurve(reduced));
                }
            AnimationUtility.SetEditorCurves(clip,bindings.ToArray(),curves.ToArray());
            EditorUtility.SetDirty(clip);
            AssetDatabase.SaveAssets();
            return clip;
        }
    }
}
