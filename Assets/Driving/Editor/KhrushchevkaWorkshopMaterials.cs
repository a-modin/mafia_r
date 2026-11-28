using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Editor
{
    internal static class WorkshopMaterialAssets
    {
        const string Folder = "Assets/Driving/Models/KhrushchevkaWorkshop";

        internal static WorkshopMaterials Load()
        {
            var brickColor = Texture("Worn silicate brick", Surface.Brick, false);
            var brickNormal = Texture("Worn silicate brick relief", Surface.Brick, true);
            var concreteColor = Texture("Concrete albedo", Surface.Concrete, false);
            var concreteNormal = Texture("Concrete relief", Surface.Concrete, true);
            var paintColor = Texture("Weathered paint", Surface.Paint, false);
            var woodColor = Texture("Timber grain", Surface.Wood, false);
            var fabric = Texture("Window curtains", Surface.Fabric, false);
            var stains = Texture("Facade runoff", Surface.Runoff, false);
            var plinthColor = Texture("Red plinth plaster", Surface.Plinth, false);
            var plinthNormal = Texture("Red plinth plaster relief", Surface.Plinth, true);
            var framePaint = Texture("Chipped white window paint", Surface.Frame, false);
            var frameRelief = Texture("Chipped white window paint relief", Surface.Frame, true);

            var brick = Get("Силикатный кирпич", Color.white, .11f, brickColor, brickNormal,
                Vector2.one * .25f, configure: m => m.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Driving/Shaders/WeatheredBrick.shader"), update: true);
            var plinth = Get("Цоколь", Color.white, .13f, plinthColor, plinthNormal,
                new Vector2(.46f, .70f), update: true);
            var roof = ZincRoof();

            var lit = Get("Окна квартир с подсветкой", new Color(.28f, .25f, .21f), .46f,
                fabric, null, new Vector2(1.7f, .15f));
            // Persist shader keywords so player builds include these Standard variants.
            lit.mainTexture = fabric;
            lit.mainTextureScale = new Vector2(1.7f, .15f);
            lit.EnableKeyword("_EMISSION");
            lit.SetTexture("_EmissionMap", fabric);
            lit.SetColor("_EmissionColor", Color.black);
            lit.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(lit);

            var patina = Get("Следы стока на кладке", new Color(.36f, .31f, .24f), .08f,
                stains, configure: Transparent);
            patina.SetFloat("_Mode", 2);
            patina.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            patina.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            patina.EnableKeyword("_ALPHABLEND_ON");
            patina.renderQueue = (int)RenderQueue.Transparent - 1;
            EditorUtility.SetDirty(patina);

            return new WorkshopMaterials
            {
                brick = brick,
                plinth = plinth,
                plinthCap = Get("Бордовый отлив цоколя", new Color(.76f, .66f, .66f), .24f, plinthColor, plinthNormal, Vector2.one * .78f),
                plinthFoot = Get("Бетон у земли", new Color(.47f, .44f, .39f), .10f, concreteColor, concreteNormal, Vector2.one * 1.2f),
                stepConcrete = Get("Бетон ступеней", Color.white, .19f,
                    Texture("Porch aggregate", Surface.Steps, false), Texture("Porch aggregate relief", Surface.Steps, true), Vector2.one * .85f),
                canopyConcrete = Get("Бетон козырька", new Color(.85f, .84f, .81f), .09f,
                    Texture("Canopy concrete", Surface.Canopy, false), Texture("Canopy concrete relief", Surface.Canopy, true), Vector2.one * .75f),
                canopyMetal = Get("Покрытие козырька", new Color(.79f,.79f,.76f), .46f,
                    AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Old zinc roof.png"),
                    AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Old zinc roof relief.png"),
                    Vector2.one * .4f, configure: m => m.SetFloat("_Metallic", .55f)),
                entranceDoor = Get("Эмаль подъездных дверей", Color.white, .30f, paintColor,
                    configure: m => m.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Driving/Shaders/EntranceDoor.shader")),
                concrete = Get("Шероховатый бетон", new Color(.77f, .75f, .69f), .12f, concreteColor, concreteNormal, Vector2.one * 1.1f),
                recess = Get("Тень в проёмах", new Color(.10f, .09f, .075f), .03f),
                zinc = Get("Старый оцинкованный металл", new Color(.46f, .48f, .49f), .42f, paintColor, null, Vector2.one * 1.1f),
                iron = Get("Крашеное железо", new Color(.35f, .38f, .34f), .23f, paintColor, null, Vector2.one * 1.9f),
                roof = roof,
                ivory = Get("Потёртая белая краска рам", Color.white, .12f, framePaint, frameRelief, new Vector2(1.45f, 1.23f)),
                timber = Get("Старое дерево", new Color(.58f, .39f, .25f), .2f, woodColor, null, Vector2.one * 1.5f),
                sage = Get("Балконная обшивка", Color.white, .22f, paintColor, configure: m => m.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Driving/Shaders/BalconyCladding.shader"), update: true),
                window = Get("Тёмные окна квартир", new Color(.16f, .2f, .22f), .62f),
                curtains = Get("Окна со шторами", new Color(.54f, .52f, .46f), .29f, fabric, null, new Vector2(1.7f, .15f)),
                groundSnow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Deformable Snow.mat"),
                ground = Get("Матовая площадка мастерской", new Color(.30f, .32f, .30f), .07f),
                windowGlass = Glass("Отражающее стекло окон", new Color(.83f, .90f, .96f, .35f), -5),
                balconyGlass = Glass("Наружное стекло без свечения", new Color(.77f, .87f, .91f, .28f), 0),
                lit = lit,
                brickPatina = patina
            };
        }

        static void Transparent(Material material)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetFloat("_Mode", 3);
            material.SetInt("_SrcBlend", (int)BlendMode.One);
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        static readonly Vector2[] RoofVents = {
            new(-17.7f, 2.98f), new(-10.7f, -1.96f), new(.75f, -.47f), new(11.92f, 2.95f)
        };

        static float RoofScratch(float x, float z)
        {
            float cellX = Mathf.Floor(x), cellZ = Mathf.Floor(z);
            float pick = Mathf.PerlinNoise(cellX * 3.79f + 97f, cellZ * 2.79f + 47f);
            if (pick < .62f) return 0;
            float offset = Mathf.PerlinNoise(cellX + 75.3f, cellZ + 10.7f);
            float t = x - cellX - offset;
            float distance = Mathf.Abs(z - cellZ - .5f - t * (offset - .48f) * 4f - t*t*.4f);
            return Mathf.Clamp01(1f - distance / .018f) * Mathf.Clamp01(1f - Mathf.Abs(t) / (.12f + pick * .21f));
        }

        static Material ZincRoof()
        {
            const string source = Folder + "/Galvanized zinc full roof.png";
            var color = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Zinc roof silver.png");
            if (!AssetDatabase.LoadAssetAtPath<Texture2D>(source)) throw new FileNotFoundException("Missing zinc roof texture", source);
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Zinc roof normals.png");
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Zinc roof surface.png");
            const string recipe = "silver-standing-seam-v4";
            if (!normal || !mask || !color || AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mask)).userData != recipe)
            {
                var raw = new Texture2D(2, 2);
                raw.LoadImage(File.ReadAllBytes(source));
                var pixels = raw.GetPixels32();
                int w = raw.width, h = raw.height;
                var normals = new Color32[pixels.Length];
                var surface = new Color32[pixels.Length];
                var silver = new Color32[pixels.Length];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float u = (x + .5f) / w, v = (y + .5f) / h;
                    float oxide = Mathf.Clamp01((pixels[i].g / 255f - .35f) * 1.5f);
                    float mx = (u - .5f) * 42.74f, mz = (v - .5f) * 11.68f;
                    bool hip = 21.36f - Mathf.Abs(mx) < 5.83f - Mathf.Abs(mz);
                    float across = (hip ? mz : mx) / .65f + .5f;
                    float along = hip ? mx : mz;
                    float sheet = Mathf.PerlinNoise(Mathf.Floor(across) * 2.73f + 120f, along > 0 ? 13.4f : 21.7f) - .5f;
                    float ripple = Mathf.Sin(2f * Mathf.PI * across + .45f * Mathf.PerlinNoise(along * .4f + 50f, across * .15f + 50f));
                    float silverTone = .8f + ((Color)pixels[i]).grayscale * .17f - .085f;
                    Color zinc = Color.white * (silverTone * (1f + sheet * .18f));
                    float dx = (pixels[y * w + Mathf.Min(w - 1, x + 1)].g - pixels[i].g) / 255f;
                    float dy = (pixels[Mathf.Min(h - 1, y + 1) * w + x].g - pixels[i].g) / 255f;
                    float tilt = ripple * .047f + sheet * .055f;
                    float grain = Mathf.PerlinNoise(mx * 28f + 640f, mz * 28f + 200f);
                    float patch = Mathf.PerlinNoise(mx * .82f + 36f, mz * 1.07f + 19f);
                    float seamDistance = Mathf.Abs(across - Mathf.Round(across)) * .65f;
                    float edge = Mathf.Min(21.36f - Mathf.Abs(mx), 5.83f - Mathf.Abs(mz));
                    float joint = Mathf.Max(Mathf.Exp(-seamDistance * 19f), Mathf.Exp(-Mathf.Abs(edge) * 8f));
                    float runoff = 0;
                    foreach (var vent in RoofVents)
                    {
                        float down = (mz - vent.y) * Mathf.Sign(vent.y);
                        if (down <= 0 || down > 2.5f) continue;
                        float side = Mathf.Abs(Mathf.Abs(mx - vent.x) - .63f);
                        float trail = Mathf.Exp(-side * 10f - down * 1.35f);
                        runoff = Mathf.Max(runoff, trail);
                    }
                    float attack = patch + .34f * joint + .48f * runoff + .24f * (grain - .5f);
                    float scratch = RoofScratch(mx, mz);
                    float extra = Mathf.Max(RoofScratch(mz * 1.4f + 12f, mx * 1.4f),
                        RoofScratch(mx * 1.7f - 31f, mz * 1.7f + 6f));
                    silver[i] = new Color(zinc.r, zinc.g, zinc.b, grain);
                    Vector3 n = new Vector3((hip ? 0 : tilt) - dx * .19f,
                        (hip ? tilt : 0) - dy * .19f, 1).normalized;
                    normals[i] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f);
                    float gloss = Mathf.Lerp(.82f, .56f, oxide) + sheet * .12f;
                    surface[i] = new Color(Mathf.Lerp(.67f, .40f, oxide), attack / 1.8f,
                        Mathf.Max(scratch, extra * .25f), gloss);
                }
                color = WriteZincMap("Zinc roof silver", raw, silver, false, true);
                normal = WriteZincMap("Zinc roof normals", raw, normals, true);
                mask = WriteZincMap("Zinc roof surface", raw, surface, false);
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mask));
                importer.userData = recipe;
                importer.SaveAndReimport();
                Object.DestroyImmediate(raw);
            }
            var material = Get("Оцинкованная скатная кровля", new Color(1f, .985f, .96f), .5f, color, normal,
                new Vector2(1f / 42.74f, 1f / 11.68f), configure: m => m.shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Driving/Shaders/ZincRoof.shader"), update: true);
            material.mainTextureOffset = new Vector2(.5f, .5f);
            material.SetTexture("_MetallicGlossMap", mask);
            material.SetFloat("_Wear", .3f);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Texture2D WriteZincMap(string name, Texture2D buffer, Color32[] pixels, bool normal, bool srgb = false)
        {
            string path = Folder + "/" + name + ".png";
            buffer.SetPixels32(pixels);
            buffer.Apply();
            File.WriteAllBytes(path, buffer.EncodeToPNG());
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = srgb;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.anisoLevel = 8;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Glass(string name, Color color, int priority)
        {
            var path = Folder + "/" + name + ".mat";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Driving/Shaders/WorkshopGlass.shader");
            if (!shader) throw new System.InvalidOperationException("Workshop glass shader is missing.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader) material.shader = shader;

            material.color = color;
            material.SetFloat("_Daylight", 1f);
            material.renderQueue = (int)RenderQueue.Transparent + priority;
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material Get(string name, Color color, float gloss, Texture2D albedo = null,
            Texture2D normal = null, Vector2? tiling = null, System.Action<Material> configure = null, bool update = false)
        {
            var path = Folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material && !update) return material;
            if (!material)
            {
                material = new Material(Shader.Find("Standard")) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            material.SetFloat("_Glossiness", gloss);
            material.mainTexture = albedo;
            material.mainTextureScale = tiling ?? Vector2.one;
            if (normal)
            {
                material.SetTexture("_BumpMap", normal);
                material.EnableKeyword("_NORMALMAP");
            }
            configure?.Invoke(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        enum Surface { Brick, Concrete, Paint, Wood, Fabric, Runoff, Plinth, Roof, Frame, Steps, Canopy }

        static Texture2D Texture(string name, Surface surface, bool normal)
        {
            var path = Folder + "/" + name + ".png";
            var asset = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (asset) return asset;
            Directory.CreateDirectory(Folder);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.Refresh();
            int size = surface == Surface.Brick ? 1536 : surface == Surface.Plinth || surface == Surface.Roof || surface == Surface.Frame || surface == Surface.Steps || surface == Surface.Canopy ? 768 : 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, normal);
            var pixels = new Color32[size * size];
            var height = new float[pixels.Length];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size, v = (y + .5f) / size;
                float grain = TileNoise(u, v, 71);
                float cloud = TileNoise(u, v, 7);
                int i = y * size + x;
                if (surface == Surface.Brick)
                {
                    const int courses = 48, columns = 16;
                    float edge = TileNoise(u, v, 181);
                    float patches = TileNoise(u, v, 19);
                    float weathering = TileNoise(u, v, 4);
                    float offsetY = (edge - .5f) * .068f + (patches - .5f) * .086f;
                    float course = Mathf.Repeat(v * courses + offsetY, courses);
                    int row = Mathf.FloorToInt(course);
                    float rowShift = (Mathf.PerlinNoise(row * .71f, 17.29f) - .5f) * .115f;
                    float bx = Mathf.Repeat(u * columns + (row % 2) * .5f + rowShift, columns);
                    float cellX = Mathf.Repeat(bx, 1), cellY = Mathf.Repeat(course, 1);
                    float joint = Mathf.Min(Mathf.Min(cellX, 1 - cellX) * 3.0f, Mathf.Min(cellY, 1 - cellY));
                    float brickTone = Mathf.PerlinNoise(Mathf.Floor(bx) * 4.7f + 1.23f, row * 3.1f + .55f);
                    float chip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.54f, .79f, patches + .27f * edge));
                    float boundary = .046f + .072f * chip + (brickTone - .5f) * .032f;
                    float fill = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(boundary, boundary + .063f, joint + (edge - .5f) * .062f));
                    float pore = Mathf.InverseLerp(.66f, .86f, edge) * (.24f + .76f * grain);
                    float salt = Mathf.InverseLerp(.51f, .73f, cloud) * .14f;
                    var mortar = Color.Lerp(new Color(.34f, .32f, .285f), new Color(.62f, .60f, .55f),
                        .16f + .51f * brickTone + .19f * edge);
                    var clay = Color.Lerp(new Color(.58f, .545f, .475f), new Color(.82f, .80f, .745f),
                        Mathf.Clamp01(.12f + .66f * brickTone + .18f * patches + salt));
                    float stain = Mathf.InverseLerp(.43f, .76f, weathering * .70f + cloud * .30f);
                    clay *= .99f + (.35f - stain) * .21f + (grain - .5f) * .12f - pore * .22f;
                    float contact = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(boundary, boundary + .095f, joint));
                    pixels[i] = Color.Lerp(mortar, clay * Mathf.Lerp(.82f, 1f, contact), fill);
                    height[i] = fill * (.76f + .13f * patches + .10f * edge - .21f * pore) + .10f * cloud;
                }
                else if (surface == Surface.Steps || surface == Surface.Canopy)
                {
                    bool steps = surface == Surface.Steps;
                    float mineral = TileNoise(u, v, 185);
                    float stone = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.54f, .72f, grain * .64f + mineral * .36f));
                    float pits = Mathf.InverseLerp(.55f, .75f, mineral);
                    float runoff = TileNoise(u, v, 29, 3);
                    float stain = Mathf.InverseLerp(.43f, .67f, cloud * .50f + runoff * .50f);
                    var paste = Color.Lerp(new Color(.60f,.58f,.54f), new Color(.32f,.30f,.265f), stain * (steps ? .54f : .91f));
                    var aggregate = Color.Lerp(new Color(.30f,.29f,.28f), new Color(.79f,.77f,.71f), cloud);
                    pixels[i] = Color.Lerp(paste, aggregate, stone) * (.97f + .18f * (mineral - .5f) - pits * .27f);
                    height[i] = .46f + stone * .29f - pits * .53f + grain * .16f;
                }
                else if (surface == Surface.Plinth)
                {
                    float blotch = TileNoise(u, v, 13);
                    float grit = TileNoise(u, v, 157);
                    float paint = Mathf.InverseLerp(.42f, .85f, .37f * cloud + .43f * blotch + .2f * grit);
                    float chip = Mathf.InverseLerp(.60f, .80f, blotch * .56f + grain * .44f);
                    var red = Color.Lerp(new Color(.34f, .17f, .158f), new Color(.54f, .32f, .31f), paint);
                    pixels[i] = Color.Lerp(red * (.91f + .14f * grit), new Color(.53f, .48f, .44f), chip * .85f);
                    height[i] = .31f + .39f * grit + .12f * cloud - .13f * chip;
                }
                else if (surface == Surface.Roof)
                {
                    float grit = TileNoise(u, v, 173);
                    float cloudy = TileNoise(u, v, 16);
                    float flow = TileNoise(u, v, 59, 8);
                    float wear = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.43f, .73f,
                        cloudy * .49f + cloud * .32f + flow * .19f));
                    var dark = new Color(.22f, .225f, .222f);
                    var grey = new Color(.43f, .426f, .407f);
                    float mineral = Mathf.InverseLerp(.68f, .86f, grit) * .21f;
                    pixels[i] = Color.Lerp(dark, grey, .22f + wear * .63f + mineral)
                        * (.90f + .18f * flow + .15f * grain);
                    height[i] = .14f + .33f * grit + .19f * cloudy + .08f * flow;
                }
                else if (surface == Surface.Frame)
                {
                    float dust = TileNoise(u, v, 24);
                    float fine = TileNoise(u, v, 177);
                    float streak = TileNoise(u, v, 93, 15);
                    float chip = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.61f, .72f, .52f * dust + .29f * grain + .19f * streak));
                    var enamel = Color.Lerp(new Color(.65f, .62f, .56f), new Color(.96f, .945f, .904f),
                        Mathf.Clamp01(1.24f - .74f * dust - .33f * streak + .13f * fine));
                    var undercoat = Color.Lerp(new Color(.36f, .332f, .286f), new Color(.63f, .60f, .54f), fine);
                    pixels[i] = Color.Lerp(enamel, undercoat, chip);
                    height[i] = .58f + .14f * fine - .25f * chip;
                }
                else if (surface == Surface.Runoff)
                {
                    float taper = Mathf.Sin(Mathf.PI * u) * Mathf.Sin(Mathf.PI * v);
                    float flow = TileNoise(u, v, 23, 4);
                    float alpha = taper * taper * Mathf.Lerp(.08f, .85f, flow) * Mathf.SmoothStep(0, 1, v);
                    pixels[i] = new Color(.66f, .60f, .49f, alpha);
                }
                else if (surface == Surface.Fabric)
                {
                    float folds = .52f + .37f * Mathf.Pow(.5f + .5f * Mathf.Cos(u * Mathf.PI * 8), 1.8f);
                    float tone = folds + .055f * grain;
                    pixels[i] = new Color(tone, tone, tone);
                }
                else
                {
                    float grit = .7f * grain + .3f * cloud;
                    float tone = surface == Surface.Wood ? .73f + .23f * TileNoise(u, v, 33, 3)
                        : surface == Surface.Paint ? .74f + .24f * grit : .49f + .4f * grit;
                    pixels[i] = new Color(tone, tone * .99f, tone * .96f);
                    height[i] = grit;
                }
            }
            if (normal)
            {
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = height[y * size + (x + size - 1) % size] - height[y * size + (x + 1) % size];
                    float dy = height[((y + size - 1) % size) * size + x] - height[((y + 1) % size) * size + x];
                    var n = new Vector3(dx * .8f, dy * .8f, 1).normalized;
                    pixels[y * size + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 8;
            importer.maxTextureSize = surface == Surface.Brick ? 2048 : 1024;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float TileNoise(float u, float v, int xScale, int yScale = 0)
        {
            if (yScale == 0) yScale = xScale;
            float x = u * xScale, y = v * yScale;
            return Mathf.Lerp(Mathf.Lerp(Mathf.PerlinNoise(x, y), Mathf.PerlinNoise(x - xScale, y), u),
                Mathf.Lerp(Mathf.PerlinNoise(x, y - yScale), Mathf.PerlinNoise(x - xScale, y - yScale), u), v);
        }
    }
}
