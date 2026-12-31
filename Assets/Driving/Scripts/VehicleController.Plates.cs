using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class VehicleController
    {
        // Latin lookalikes of the twelve Cyrillic letters used on the plates.
        const string Letters = "ABEKMHOPCTYX";
        static readonly string[] Regions = { "77", "97", "99", "50", "78", "47", "69", "71", "76", "62" };
        static readonly System.Random PlateRandom = new();
        static readonly HashSet<string> Issued = new();
        string registration;
        Material plateMaterial;
        Texture2D plateTexture;
        Material squareMaterial;
        Texture2D squareTexture;

        internal void InstallPlates()
        {
            if (plateMaterial || !TryGetComponent<BoxCollider>(out var chassis)) return;
            var audi = transform.Find("Audi80");
            char Letter() => Letters[PlateRandom.Next(Letters.Length)];
            do
            {
                registration = $"{Letter()}{PlateRandom.Next(1,1000):000}{Letter()}{Letter()}{(audi ? "77" : Regions[PlateRandom.Next(Regions.Length)])}";
            } while (!Issued.Add(registration));

            plateTexture = DrawPlate(registration);
            plateMaterial = new Material(Shader.Find("Standard")) { name = registration, mainTexture = plateTexture };
            plateMaterial.SetFloat("_Glossiness", .32f);
            plateMaterial.EnableKeyword("_EMISSION");
            plateMaterial.SetTexture("_EmissionMap", plateTexture);
            plateMaterial.SetColor("_EmissionColor", new Color(.055f,.048f,.036f));

            bool luxury = chassis.size.z > 4.8f;
            bool imported = chassis.center.y > .4f;
            // The Volga already has both plate meshes mounted in its fixed fascia.
            var volga = transform.Find("GAZ3102");
            var e34 = transform.Find("BMW_E34");
            var uaz = transform.Find("UAZ31512");
            var zaz = transform.Find("ZAZ968M");
            var cruiser = transform.Find("LC80");
            var zj = transform.Find("ZJ");
            if (audi)
            {
                Mount(true, .432f, 2.198f, audi, audi.Find("Plate_Frame_Front"));
                Mount(false, .753f, 2.140f, audi.Find("Trunk"), audi.Find("Trunk/Plate_Frame_Rear"), 0f);
            }
            else if (zj)
            {
                squareTexture = DrawPlate(registration, true);
                squareMaterial = new Material(plateMaterial) { mainTexture = squareTexture };
                squareMaterial.SetTexture("_EmissionMap", squareTexture);
                Mount(true, .54f, 2.151f, zj, zj.Find("Plate_Frame_Front"));
                Mount(false, .91f, 2.256f, zj.Find("Trunk"), zj.Find("Trunk/Plate_Frame_Rear"), 0f, offsetX: 0f);
            }
            else if (cruiser)
            {
                Mount(true, .639f, 2.2465f, cruiser, cruiser.Find("Plate_Frame_Front"));
                Mount(false, .89f, 2.486f, cruiser.Find("Tailgate"), cruiser.Find("Tailgate/Plate_Frame_Rear"), 0f);
            }
            else if (zaz)
            {
                Mount(true, .407f, 1.769f, zaz, zaz.Find("Plate_Frame_Front"));
                Mount(false, .688f, 1.927f, zaz, zaz.Find("Plate_Frame_Rear"), 0f);
            }
            else if (uaz)
            {
                squareTexture = DrawPlate(registration, true);
                squareMaterial = new Material(plateMaterial) { mainTexture = squareTexture };
                squareMaterial.SetTexture("_EmissionMap", squareTexture);
                Mount(true, .574f, 1.872f, uaz, uaz.Find("Plate_Frame_Front"));
                Mount(false, .825f, 1.839f, uaz, uaz.Find("Plate_Frame_Rear"), 0f);
            }
            else if (e34)
            {
                Mount(true, .445f, 2.362f, e34, e34.Find("Plate_Frame_Front"));
                Mount(false, .701f, 2.255f, e34.Find("Trunk"), e34.Find("Trunk/Plate_Frame_Rear"), -.08f);
            }
            else if (volga)
            {
                Mount(true, .451f, 2.385f, volga, volga.Find("Plate_Frame_Front"));
                Mount(false, .627f, 2.415f, volga, volga.Find("Plate_Frame_Rear"));
            }
            else if (imported && luxury)
            {
                Mount(true, .425f, 2.609f, rail: .047f);
                var panels = GetComponent<VehicleInteractions>()?.panels;
                var trunk = panels is { Length: > 5 } ? panels[5] : null;
                Mount(false, .786f, 2.556f, trunk, rail: trunk && trunk.Find("Trunk_RecessReturn") ? .116f : .039f);
            }
            else if (imported && transform.Find("VAZ2109 Visual"))
            {
                Mount(true, .410f, 2.026f, rail: .009f);
                Mount(false, .632f, 1.931f, rail: .013f);
            }
            else if (imported)
            {
                Mount(true, .427f, 2.079f, rail: .025f);
                Mount(false, .696f, 1.977f, rail: .054f);
            }
            else if (luxury)
            {
                Mount(true, -.04f, 2.748f);
                Mount(false, .16f, 2.636f);
            }
            else
            {
                bool hatch = chassis.size.z < 4.2f;
                Mount(true, -.02f, hatch ? 2.11f : 2.305f);
                Mount(false, .16f, hatch ? 2.05f : 2.23f);
            }
        }

        Mesh frontSheet, rearSheet;

        // Plain plates need a dark mounting rail bridging the recess to the metal.
        // Keep it in the plate mesh so it travels with the sheet without another draw call.
        internal static void SetPlateRail(Vector3[] vertices, float depth, Vector3 delta)
        {
            for (int i = 0; i < 8; i++)
            {
                float x = (i & 1) == 0 ? -.425f : .425f;
                vertices[vertices.Length - 8 + i] = new Vector3(x, (i & 2) == 0 ? -.24f : .24f,
                    (i & 4) == 0 ? .0008f : depth) + delta * (x / .75f);
            }
        }

        internal static void AddPlateRail(List<int> triangles, int start)
        {
            // The default UV (0,0) samples the dark border of the registration.
            foreach (int i in new[] { 0,2,1, 1,2,3, 4,5,6, 5,7,6, 0,4,2, 2,4,6,
                                      1,3,5, 3,7,5, 0,1,4, 1,5,4, 2,6,3, 3,6,7 })
                triangles.Add(start+i);
        }

        void Mount(bool front, float y, float distance, Transform parent = null, Transform frame = null,
            float slope = .128f, float rail = 0f, float offsetX = -.542f)
        {
            if (!parent) parent = transform;
            string label = front ? "Front registration" : "Rear registration";
            // A car copied by the courtyard editor already contains both meshes.
            var copy = parent.Find(label);
            if (!copy && frame) copy = frame.Find(label);
            var plate = copy ? copy.gameObject : new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
            var mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (rail > 0)
            {
                var vertices = mesh.vertices;
                var uv = mesh.uv;
                var triangles = new List<int>(mesh.triangles);
                AddPlateRail(triangles, vertices.Length);
                System.Array.Resize(ref vertices, vertices.Length + 8);
                System.Array.Resize(ref uv, vertices.Length);
                SetPlateRail(vertices, rail, Vector3.zero);
                mesh = new Mesh { name = label, vertices = vertices, uv = uv };
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                if (front) frontSheet = mesh;
                else rearSheet = mesh;
            }
            plate.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = plate.GetComponent<MeshRenderer>();
            bool square = !front && squareMaterial;
            renderer.sharedMaterial = square ? squareMaterial : plateMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            plate.transform.SetParent(transform, false);
            plate.transform.localPosition = new Vector3(square ? offsetX : 0f, y, front ? distance : -distance);
            // Follow the rake of the Volga's rear surround (128 mm per metre).
            float rake = frame && !front ? -Mathf.Atan(slope) * Mathf.Rad2Deg : 0f;
            plate.transform.localRotation = Quaternion.Euler(rake, front ? 180 : 0, 0);
            plate.transform.localScale = square ? new Vector3(.221f,.143f,1) : new Vector3(.52f,.112f,1);
            if (frame) parent = frame;
            if (parent != transform) plate.transform.SetParent(parent, true);
        }

        void ReleasePlates()
        {
            if (registration != null) Issued.Remove(registration);
            if (frontSheet) Destroy(frontSheet);
            if (rearSheet) Destroy(rearSheet);
            if (plateMaterial) Destroy(plateMaterial);
            if (plateTexture) Destroy(plateTexture);
            if (squareMaterial) Destroy(squareMaterial);
            if (squareTexture) Destroy(squareTexture);
        }

        // Stroke coordinates in a 6 x 10 grid, from top left. Separate strokes use spaces.
        static readonly Dictionary<char,string> Glyphs = new()
        {
            ['0']="105061695a1a090110", ['1']="02303a", ['2']="0110506164090a6a",
            ['3']="0060355566695a1a09", ['4']="505a 400767", ['5']="6000045465695a1a09",
            ['6']="60502001091a5a6965541405", ['7']="00602a", ['8']="105061645515040110 1506091a5a696655",
            ['9']="0a4a696150100104155564", ['A']="0a306a 1656", ['B']="000a5a69665505 0050616455",
            ['E']="60000a6a 0555", ['K']="000a 60060a 246a", ['M']="0a0036606a",
            ['H']="000a 0565 606a", ['O']="105061695a1a090110", ['P']="0a005061645505",
            ['C']="61501001091a5a69", ['T']="0060 303a", ['Y']="003660 361a",
            ['X']="006a 600a", ['R']="0a005061645505 356a", ['U']="00091a5a6960",
            ['S']="6150100104155566695a1a09"
        };

        static Texture2D DrawPlate(string number, bool square = false)
        {
            const int w=260;
            int h = square ? 168 : 56;
            var pixels = new Color32[w*h];
            Color32 ink = new(24,24,23,255);
            void Rect(int x,int y,int width,int height,Color32 color)
            {
                for(int row=y;row<y+height;row++)
                    for(int col=x;col<x+width;col++) pixels[(h-1-row)*w+col]=color;
            }
            Rect(0,0,w,h,ink);
            void Glyph(char letter,int left,int top,int width,int height,int radius)
            {
                int Decode(char c) => c=='a' ? 10 : c-'0';
                foreach(var stroke in Glyphs[letter].Split(' '))
                {
                    Vector2 last=default;
                    for(int i=0;i<stroke.Length;i+=2)
                    {
                        var point=new Vector2(left+Decode(stroke[i])*width/6f,top+Decode(stroke[i+1])*height/10f);
                        int steps=Mathf.CeilToInt(Vector2.Distance(last,point));
                        if(i>0) for(int j=0;j<=steps;j++)
                        {
                            var p=Vector2.Lerp(last,point,j/(float)Mathf.Max(1,steps));
                            Rect(Mathf.RoundToInt(p.x)-radius,Mathf.RoundToInt(p.y)-radius,2*radius+1,2*radius+1,ink);
                        }
                        last=point;
                    }
                }
            }
            if (square)
            {
                Rect(5,5,250,158,new Color32(221,220,209,255));
                for(int i=0;i<8;i++) Glyph(number[i],22+(i%4)*59,i<4?16:93,37,57,4);
            }
            else
            {
                Rect(3,3,254,50,new Color32(221,220,209,255));
                Rect(190,3,2,50,ink);
                Rect(7,26,3,3,ink);
                Rect(251,26,3,3,ink);
                for(int i=0;i<6;i++)
                {
                    bool digit=i>=1 && i<=3;
                    Glyph(number[i],16+i*29,digit?9:18,19,digit?36:27,2);
                }
                Glyph(number[6],202,8,16,24,1);
                Glyph(number[7],227,8,16,24,1);
                for(int i=0;i<3;i++) Glyph("RUS"[i],198+10*i,39,6,9,1);
                Rect(228,38,20,12,ink);
                Rect(229,39,18,3,Color.white);
                Rect(229,42,18,4,new Color32(32,66,149,255));
                Rect(229,46,18,3,new Color32(185,39,38,255));
            }
            var texture=new Texture2D(w,h,TextureFormat.RGBA32,true) { name=number, wrapMode=TextureWrapMode.Clamp, anisoLevel=4 };
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }
    }
}
