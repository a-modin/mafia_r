using Driving;
using UnityEngine;
static void Check(bool condition,string message) { if(!condition)throw new Exception(message); }
static Vector3[] Surface(float degrees) => new[]{Vector3.zero,Vector3.right,Vector3.forward,Vector3.right,Vector3.zero,new Vector3(0,(float)Math.Sin(degrees*Math.PI/180),-(float)Math.Cos(degrees*Math.PI/180))};
int[] triangles={0,1,2,3,4,5};
var vertices=Surface(20);var original=(Vector3[])vertices.Clone();var indices=(int[])triangles.Clone();
var smooth=VehicleMeshNormals.Calculate(vertices,triangles);
Check(Vector3.Dot(smooth[0],smooth[4])>.9999f,"UV seam normals must agree across a gentle roof bend.");
Check(smooth[0].z<-.1f && smooth[0].y<-.9f,"Gentle folds must blend neighbouring face normals.");
Check(vertices.SequenceEqual(original) && triangles.SequenceEqual(indices),"Smoothing must preserve every vertex and triangle.");
var hard=VehicleMeshNormals.Calculate(Surface(90),triangles);
Check(Vector3.Dot(hard[0],hard[4])<.01f,"Sharp panel edges must stay hard.");
Check(smooth.All(n=>Math.Abs(n.magnitude-1)<.0001f),"Normals must remain unit length.");
var tiny=VehicleMeshNormals.Calculate(Surface(20).Select(v=>v*.001f).ToArray(),triangles);
Check(tiny.All(n=>Math.Abs(n.magnitude-1)<.0001f),"Small panel details must not receive zero normals.");
var degenerate=VehicleMeshNormals.Calculate(new[]{Vector3.zero,Vector3.zero,Vector3.zero},new[]{0,1,2});
Check(degenerate.All(n=>float.IsFinite(n.x)&&float.IsFinite(n.y)&&float.IsFinite(n.z)),"Degenerate triangles must not produce NaN.");
Console.WriteLine("PASS: smooth roof/UV seams, preserved sharp corners, unchanged geometry/topology, unit normals, degenerate triangles. No Unity scene loaded.");
