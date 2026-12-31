using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Driving
{
    internal sealed partial class KhrushchevkaWorkshopModel
    {
        internal const string BalconyPanelsGroup = "Сплошная обшивка балконов";
        const int Floors = 5;
        int Bays => settings.Sections * 4;
        float Length => settings.HouseLength;
        float endOffset;
        const float BayWidth = 3.5f;
        const float FloorHeight = 2.75f;
        const float Depth = 11f;
        const string VentFrames = "Рамки форточек";
        readonly List<WindowVents.Leaf> vents = new();
        readonly bool[] canopies;
        readonly CornerBreak[] breaks;

        internal readonly struct CornerBreak
        {
            internal readonly int hand;
            internal readonly float width, depth;
            readonly int seed;

            internal CornerBreak(int houseSeed, int index)
            {
                seed = houseSeed ^ unchecked(0x5C21AD + index * 0x45D9F3B);
                var random = new System.Random(seed);
                hand = random.Next(100) < 15 ? (random.Next(2) == 0 ? -1 : 1) : 0;
                width = hand == 0 ? 0 : .37f + .23f * (float)random.NextDouble();
                depth = hand == 0 ? 0 : .28f + .21f * (float)random.NextDouble();
            }

            // Follow the same jagged edge for the concrete, sheet metal and snow.
            internal const int Steps = 9;
            internal float Cut(int i)
            {
                if (i == 0) return depth;
                if (i == Steps) return 0;
                float variation = Mathf.PerlinNoise((seed & 4095) + .37f, i * 1.73f) - .5f;
                return depth * (1f - (float)i / Steps) + .15f * variation;
            }
        }

        float LampDepth(int index) => canopies[index] ? 6.03f : 5.61f;

        internal static bool[] Canopies(int seed, int count)
        {
            var random = new System.Random(seed ^ 0x43414E);
            var result = new bool[count];
            for (int i = 0; i < count; i++) result[i] = random.Next(20) != 0;
            return result;
        }
        const float Base = .91f;
        float Eaves => Base + (settings.gazoprovod ? KhrushchevkaWorkshop.NineFloors : Floors) * FloorHeight;

        readonly Dictionary<(string group, Material material), Geometry> parts = new();
        Geometry shadow;
        readonly System.Random details, interiors;
        readonly ApartmentLights lighting;
        string roomGroup;
        readonly WorkshopMaterials materials;
        readonly KhrushchevkaWorkshop settings;

        internal KhrushchevkaWorkshopModel(KhrushchevkaWorkshop settings, WorkshopMaterials materials, ApartmentLights lighting = null)
        {
            this.lighting = lighting;
            this.settings = settings;
            canopies = Canopies(settings.seed, settings.Sections);
            if (settings.gazoprovod) Array.Fill(canopies, true);
            breaks = new CornerBreak[canopies.Length];
            for (int i = 0; i < breaks.Length; i++)
                if (!settings.gazoprovod && canopies[i]) breaks[i] = new CornerBreak(settings.seed, i);
            this.materials = materials;
            var weather = new System.Random(settings.seed ^ 0x4AB12);
            var offset = new Vector4((float)weather.NextDouble() * 256f, (float)weather.NextDouble() * 256f, 0, 0);
            materials.roof.SetFloat("_RoofLength", Length);
            materials.roofPatch.SetFloat("_RoofLength", Length);
            materials.downpipe.SetFloat("_RoofLength", Length);
            materials.downpipe.SetVector("_WeatherOffset", offset);
            materials.roof.SetVector("_WeatherOffset", offset);
            materials.roofPatch.SetVector("_WeatherOffset", offset);
            if (settings.gazoprovod) materials.PrepareGazoprovod();
            if (settings.IsSchool) materials.PrepareSchool();
            materials.panel.SetVector("_PanelCourse", settings.IsSchool
                ? new Vector4(SchoolBase, SchoolStorey, 0, 0) : new Vector4(Base, FloorHeight, 0, 0));
            materials.SetFacadeOffset(offset);
            materials.snow.SetVector("_WeatherOffset", offset);
            interiors = new System.Random(settings.seed ^ 0x4C8AB);
            details = new System.Random(settings.seed ^ 0x2C593A1);
        }

        internal static bool[] Pick(int count, float fraction, int seed)
        {
            var order = new int[count];
            var picked = new bool[count];
            for (int i = 0; i < count; i++) order[i] = i;
            var random = new System.Random(seed);
            int quantity = Mathf.RoundToInt(Mathf.Clamp01(fraction) * count);
            for (int i = 0; i < quantity; i++)
            {
                int j = random.Next(i, count);
                (order[i], order[j]) = (order[j], order[i]);
                picked[order[i]] = true;
            }
            return picked;
        }

        internal GameObject Build()
        {
            if (settings.placedInWorld && lighting != null && Application.isPlaying &&
                settings.gameObject.scene.path == SceneModeSwitch.CourtyardPath)
            {
                bakePath = BakePath(settings.CaptureSettings());
                if (CityBake.Read(bakePath, ReadHouse))
                {
                    Debug.Log($"City bake loaded: house {settings.houseNumber}");
                    var ready = Assemble(bakedName);
                    return settings.gazoprovod ? AddNineColliders(ready) : ready;
                }
                DiscardIncompleteBake();
            }
            if (settings.IsSchool) return BuildSchool();
            if (settings.gazoprovod) return BuildGazoprovod();
            var glazed = Pick(settings.BalconyCount, settings.glazing, settings.seed ^ 0x4517);
            var barred = Pick(settings.EligibleWindowCount, settings.grilles, settings.seed ^ 0x21933);
            var litWindows = Pick(settings.ApartmentWindowCount, settings.litWindows, settings.seed ^ 0x52A1);
            var openLandings = Pick(settings.Sections * (Floors - 1), .1f, settings.seed ^ 0x132CA);
            int balconyIndex = 0, grilleIndex = 0, windowIndex = 0;
            if (settings.placedInWorld && settings.gameObject.scene.path == SceneModeSwitch.CourtyardPath)
            {
                // Each lamp and the moon draw this silhouette. Keep it inside the
                // window recesses so it doesn't shadow the detailed facade itself.
                shadow = Part(materials.recess, "Тень дома");
                shadow.Box(Vector3.up * (Eaves * .5f), new Vector3(Length - .7f, Eaves, 10.2f), Quaternion.identity);
                shadow.Box(Vector3.up * .43f, new Vector3(Length, .86f, Depth), Quaternion.identity);
            }
            PlinthLayer(materials.plinthFoot, .065f, .13f, 11.27f, .25f);
            PlinthLayer(materials.plinth, .47f, .76f, 11.32f, .32f);
            PlinthLayer(materials.plinthCap, .827f, .105f, 11.46f, .46f);
            PlinthLayer(materials.plinthCap, .891f, .045f, 11.37f, .38f);
            Box(materials.recess, 0, (Eaves + Base) / 2, 0, Length - .7f, Eaves - Base, 10.2f);

            foreach (int side in new[] { -1, 1 })
            {
                for (int floor = 0; floor < Floors; floor++)
                for (int bay = 0; bay < Bays; bay++)
                {
                    float x = BayX(bay);
                    bool stair = bay % 4 == 1;
                    bool entrance = side == -1 && floor == 0 && stair;
                    bool balcony = floor > 0 && bay % 4 == 2;
                    bool grille = floor == 0 && !stair && barred[grilleIndex++];
                    bool lit = !stair && litWindows[windowIndex++];
                    FacadeBay(x, side, floor, stair, entrance, balcony, grille, lit,
                        openLanding: side < 0 && stair && floor > 0 && openLandings[(floor - 1) * settings.Sections + bay / 4]);
                    if (balcony)
                    {
                        Balcony(x, Base + floor * FloorHeight, glazed[balconyIndex], balconyIndex, side, exposed: floor == Floors - 1);
                        balconyIndex++;
                    }
                }
                for (int i = 0; i <= settings.Sections; i++)
                {
                    float x = Mathf.Lerp(-Length / 2 + .3f, Length / 2 - .3f, (float)i / settings.Sections);
                    Downpipe(x, side);
                }
                Box(materials.zinc, 0, Eaves + .04f, side * (RoofHalfDepth - .06f), Length + .65f, .11f, .14f);
                for (int bay = 0; bay < Bays; bay += 2)
                {
                    float x = BayX(bay);
                    Box(materials.plinthCap, x, .49f, side * 5.67f, .36f, .28f, .035f);
                    Box(materials.recess, x, .49f, side * 5.692f, .29f, .21f, .013f);
                    for (int k = -1; k <= 1; k++)
                        Box(materials.iron, x + k * .077f, .49f, side * 5.708f, .018f, .20f, .018f);
                    Box(materials.iron, x, .49f, side * 5.708f, .29f, .018f, .020f);
                }
            }

            foreach (int side in new[] { -1, 1 })
            {
                endOffset = side * (Length - Depth) / 2f;
                const float endBayWidth = (Depth - .72f) / 2f;
                for (int floor = 0; floor < Floors; floor++)
                for (int column = 0; column < 2; column++)
                {
                    bool grille = floor == 0 && barred[grilleIndex++];
                    FacadeBay((column - .5f) * endBayWidth, side, floor, false, false, false,
                        grille, litWindows[windowIndex++], endBayWidth);
                }
            }
            endOffset = 0;
            FireLadder();
            AddressSign();
            Roof();
            Icicles();

            return Assemble(settings.panelFacade ? "Панельная хрущёвка" : "Кирпичная хрущёвка");
        }

        float EntranceX(int index) => settings.gazoprovod ? NineX(index == 0 ? 4 : 15) : BayX(1 + index * 4);
        int EntranceIndex(float x) => Mathf.RoundToInt((x - EntranceX(0)) / (EntranceX(1) - EntranceX(0)));

        GameObject Assemble(string name)
        {
            var root = new GameObject(name);
            foreach (var _ in AssembleSteps(root)) { }
            return root;
        }

        IEnumerable<int> AssembleSteps(GameObject root)
        {
            if (pieces == null) PreparePieces(root.name);
            foreach (var piece in pieces)
            {
                yield return 0;
                var child = new GameObject(piece.group ?? piece.material.name);
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = piece.center;
                child.AddComponent<MeshFilter>().sharedMesh = piece.mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = piece.material;
                lighting?.Bind(piece.group, renderer);
                if (hasShadow)
                    renderer.shadowCastingMode = piece.caster ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.Off;
                if (piece.material == materials.windowGlass || piece.material == materials.balconyGlass ||
                    piece.material == materials.brickPatina)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
            }
            root.AddComponent<WindowVents>().Configure(vents.ToArray(),
                root.transform.Find(VentFrames).GetComponent<MeshFilter>(),
                root.transform.Find(materials.windowGlass.name).GetComponent<MeshFilter>());
            if (settings.IsSchool)
            {
                var block = root.AddComponent<BoxCollider>();
                block.center = Vector3.up * (SchoolDeckY / 2);
                block.size = new Vector3(Length, SchoolDeckY, Depth);
                AssembleSchoolRoof(root);
                AssembleSchoolPorch(root);
                yield break;
            }
            var ajar = Pick(settings.Sections, .2f, settings.seed ^ 0x613AB);
            int benchSeed = settings.seed ^ (settings.houseNumber * 0x4C8AB);
            bool placeBenches = settings.placedInWorld && settings.courtyardBenchPrefab;
            var benches = placeBenches ? Benches(benchSeed, settings.Sections, Application.isPlaying) : null;
            var lampRandom = new System.Random(settings.seed ^ 0x5D91AD);
            for (int index = 0; index < settings.Sections; index++)
            {
                yield return 0;
                var hinge = new GameObject($"Петли подъезда {index + 1}").transform;
                hinge.SetParent(root.transform, false);
                hinge.localPosition = new Vector3(EntranceX(index) + .696f, settings.gazoprovod ? StepHeight : 0, -5.368f);
                var leaf = root.transform.Find($"Дверь подъезда {index + 1}");
                var handle = root.transform.Find($"Ручка подъезда {index + 1}");
                leaf.SetParent(hinge, true);
                handle.SetParent(hinge, true);
                if (hasShadow) leaf.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
                var hit = hinge.gameObject.AddComponent<BoxCollider>();
                hit.center = hinge.InverseTransformPoint(leaf.position);
                hit.size = leaf.GetComponent<MeshFilter>().sharedMesh.bounds.size;
                hinge.gameObject.AddComponent<EntranceDoor>().SetInitialAngle(ajar[index] ? 9f : 0f);
                var fixture = new GameObject("Свет у подъезда");
                fixture.transform.SetParent(root.transform, false);
                fixture.transform.localPosition = new Vector3(EntranceX(index), 2.944f, -LampDepth(index));
                var light = fixture.AddComponent<Light>();
                fixture.transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
                light.type = LightType.Spot;
                light.spotAngle = 110f;
                light.innerSpotAngle = 62f;
                light.color = new Color(1f, .71f, .43f);
                light.range = 4.8f;
                light.shadows = settings.placedInWorld ? LightShadows.None : LightShadows.Soft;
                light.shadowNearPlane = .06f;
                light.renderMode = LightRenderMode.ForcePixel;
                var bulb = root.transform.Find(BulbName(EntranceX(index))).GetComponent<MeshRenderer>();
                fixture.AddComponent<EntranceLamp>().Configure(light, bulb, lampRandom, settings.night);
                if (placeBenches && benches[index].damage >= 0)
                {
                    var bench = Object.Instantiate(settings.courtyardBenchPrefab, root.transform);
                    bench.name = $"Скамейка у подъезда {index + 1}";
                    var layout = benches[index];
                    bench.transform.SetLocalPositionAndRotation(CourtyardHouseLayout.BenchPosition(EntranceX(index)) + layout.offset,
                        Quaternion.Euler(0, layout.yaw, 0));
                    BenchDetail.SetMinimum(bench);
                    if (bench.TryGetComponent<BenchMetalWear>(out var finish))
                    {
                        finish.variantSeed = layout.seed;
                        finish.randomizeOnPlay = false;
                        finish.rust = Mathf.Clamp01(finish.rust + layout.rust);
                        if (Application.isPlaying) finish.ApplyInitialBoards(layout.damage / 4, layout.damage % 4);
                        else
                        {
                            finish.Apply();
                            finish.SetMissingBoards(layout.damage / 4);
                        }
                    }
                }
            }

            var collider = root.AddComponent<BoxCollider>();
            // Leave the recessed doors in front of the solid house collider for picking.
            const float recessDepth = .4f;
            collider.center = new Vector3(0, Eaves / 2, recessDepth / 2);
            collider.size = new Vector3(Length, Eaves, Depth - recessDepth);
            float start = -Length / 2;
            void FrontCollider(float left, float right, float bottom)
            {
                var front = root.AddComponent<BoxCollider>();
                front.center = new Vector3((left + right) / 2, (bottom + Eaves) / 2, (-Depth + recessDepth) / 2);
                front.size = new Vector3(right - left, Eaves - bottom, recessDepth);
            }
            for (int index = 0; index < settings.Sections; index++)
            {
                float left = EntranceX(index) - .364f, right = EntranceX(index) + .696f;
                FrontCollider(start, left, 0);
                FrontCollider(left, right, settings.gazoprovod ? 2.16f + StepHeight : 2.16f);
                start = right;
            }
            FrontCollider(start, Length / 2, 0);
        }

        // Each of the sixteen (missing, broken) pairs is available once per house.
        static int[] BenchDamageOrder(int seed)
        {
            var order = new int[16];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            var random = new System.Random(seed ^ 0x5A217);
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            return order;
        }

        float BayX(int bay) => (bay - (Bays - 1) * .5f) * BayWidth;

        internal static void UpdateEntranceLights(GameObject house, float night)
        {
            if (!house) return;
            foreach (var lamp in house.GetComponentsInChildren<EntranceLamp>(true)) lamp.SetNight(night);
        }

        void FacadeBay(float x, int side, int floor, bool stair, bool entrance, bool balcony, bool grille, bool occupied, float bayWidth = BayWidth, bool openLanding = false, int panes = 0)
        {
            float bottom = Base + floor * FloorHeight, z = side * 5.32f;
            bool landing = stair && side < 0 && !entrance;
            bool triple = landing && settings.tripleLandingWindows;
            const float narrow = .65f, divider = .22f;
            float width = entrance ? DoorOpening : triple ? 3 * narrow + 2 * divider :
                landing ? 1.26f : stair ? .94f : balcony ? 1.92f : panes == 2 ? 1.32f : panes == 3 ? 2.04f : 1.62f;
            float low = entrance || balcony ? .025f : triple ? .42f : landing ? .24f : stair ? .91f : .63f;
            float high = entrance ? 2.31f : triple ? 1.54f : landing ? 1.95f : stair ? 2.27f : 2.19f;
            float height = high - low, y = bottom + (low + high) / 2;
            float pier = (bayWidth - width) / 2;
            var wallMaterial = settings.gazoprovod ? materials.mosaic : settings.panelFacade ? materials.panel : materials.brick;
            if (settings.panelFacade || settings.gazoprovod)
            {
                var joint = Part(materials.joint, JointGroup(x));
                float left = x - bayWidth / 2;
                joint.Seal(left + .045f, bottom, FloorHeight, side, true, settings.seed);
                if (floor > 0) joint.Seal(left, bottom, bayWidth, side, false, settings.seed);
            }
            // Store opening bounds in house space before the end walls are rotated.
            Part(wallMaterial, null).opening = new Vector4(x, bottom + low, width / 2, height);
            if (!entrance) Box(wallMaterial, x, bottom + low / 2, z, bayWidth, low, .36f);
            Box(wallMaterial, x, bottom + (high + FloorHeight) / 2, z, bayWidth, FloorHeight - high, .36f);
            for (int s = -1; s <= 1; s += 2)
                Box(wallMaterial, x + s * (width + pier) / 2, y, z, pier, height, .36f);
            if (entrance)
                Box(materials.concrete, x, bottom + high + .056f, side * 5.477f, width + .20f, .112f, .14f);
            else if (!settings.panelFacade)
                Box(materials.lintel, x, bottom + high + .048f, side * 5.46f, width + .18f, .096f, .09f);

            if (entrance)
            {
                Entrance(x, side);
                return;
            }
            if (landing)
            {
                if (triple)
                {
                    for (int hand = -1; hand <= 1; hand += 2)
                        Box(wallMaterial, x + hand * (narrow + divider) / 2, y, z, divider, height, .36f);
                    for (int i = -1; i <= 1; i++)
                        LandingWindow(x + i * (narrow + divider), y, narrow, height, openLanding && i == 0, 1);
                }
                else LandingWindow(x, y, width, height, openLanding, 2);
                return;
            }
            Material frame = materials.WhiteFrame(details.Next(5));
            int apartment = details.Next(100);
            bool dim = interiors.Next(3) == 0;
            int tone = interiors.Next(WorkshopMaterials.ToneCount) + (dim ? WorkshopMaterials.ToneCount : 0);
            Material pane = occupied ? materials.roomLights[tone] : materials.window;
            roomGroup = null;
            var room = stair ? null : lighting?.Add(materials.roomLights[tone], materials.window, out roomGroup);
            Curtains(x, y, width, height, side, occupied, dim, room);
            if (balcony)
            {
                Frame(x - .31f, y + .29f, side * 5.22f, 1.29f, height - .58f, frame, pane, side, 2);
                Box(frame, x - .31f, y - height / 2 + .29f, side * 5.25f, 1.29f, .58f, .125f);
                Frame(x + .645f, y, side * 5.22f, .61f, height, frame, pane, side, 1, solidLowerPanel: true);
            }
            else
            {
                int sashes = panes > 0 ? panes : !stair && (apartment % 4 == 0 || grille && apartment % 3 == 0) ? 3 : 2;
                Frame(x, y, side * 5.22f, width, height, frame, pane, side, sashes, barred: grille);
                WindowSill(x, bottom + low, width, side);
                if (apartment % 3 == 0)
                {
                    float yTop = bottom + low - .04f;
                    float yBottom = Mathf.Max(Base + .006f, yTop - .66f);
                    float halfWidth = width * .52f;
                    float wall = side * 5.503f;
                    var a = new Vector3(x - halfWidth, yBottom, wall);
                    var b = new Vector3(x + halfWidth, yBottom, wall);
                    var c = new Vector3(x + halfWidth, yTop, wall);
                    var d = new Vector3(x - halfWidth, yTop, wall);
                    Part(materials.brickPatina, null).Decal(a, b, c, d, side);
                }
            }

            if (grille)
                Grille(x, y, side * 5.545f, width, height, apartment % 2 == 0);
        }

        void WindowSill(float x, float y, float width, int side)
        {
            // Folded zinc sheet falls away from the frame and ends in a drip edge.
            const float depth = .35f, angle = 6f, center = 5.475f;
            float w = width + .08f, slope = -side * Mathf.Tan(angle * Mathf.Deg2Rad);
            // Seat the underside on the outer edge of the wall, clear of the masonry.
            const float sheet = .009f;
            float halfHeight = .5f * sheet / Mathf.Cos(angle * Mathf.Deg2Rad);
            float sheetY = y + halfHeight - slope * side * (Depth / 2 - center);
            Box(materials.sill, x, sheetY, side * center, w, sheet, depth, angle: side * angle);
            Box(materials.sill, x, sheetY - .031f, side * 5.648f, w, .030f, .010f);
            const float snowCenter = 5.522f;
            SnowCap(x, sheetY + halfHeight + slope * side * (snowCenter - center), side * snowCenter,
                w - .014f, .242f, .073f, canopy: true, slope: slope);
        }

        void LandingWindow(float x, float y, float width, float height, bool open, int sashes)
        {
            var paint = materials.WhiteFrame(1);
            const float edge = .058f, front = -5.45f;
            Box(materials.window, x, y, -5.12f, width, height, .025f);
            WindowSill(x, y - height / 2, width, -1);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(paint, x + side * (width - edge) / 2, y, front, edge, height, .09f);
                Box(paint, x, y + side * (height - edge) / 2, front, width, edge, .09f);
            }
            if (sashes == 2) Box(paint, x, y, front, edge, height - 2 * edge, .09f);
            float w = (width - (sashes + 1) * edge) / sashes, h = height - 2 * edge;
            for (int sash = 0; sash < sashes; sash++)
            {
                var hinge = new Vector3(x - width / 2 + edge + sash * (w + edge), y, front);
                var rotation = Quaternion.Euler(0, open && sash == sashes - 1 ? -28f : 0f, 0);
                Vector3 At(float u, float v) => hinge + rotation * new Vector3(u, v, 0);
                const float rail = .036f;
                var wood = Part(paint, null);
                foreach (int hand in new[] { -1, 1 })
                {
                    wood.Box(At(w / 2 + hand * (w - rail) / 2, 0), new Vector3(rail, h, .05f), rotation);
                    wood.Box(At(w / 2, hand * (h - rail) / 2), new Vector3(w - 2 * rail, rail, .05f), rotation);
                }
                Part(materials.windowGlass, null).Decal(At(rail, -h / 2 + rail), At(w - rail, -h / 2 + rail),
                    At(w - rail, h / 2 - rail), At(rail, h / 2 - rail), -1);
            }
        }

        void AddressSign()
        {
            float x = BayX(1) - 2.31f;
            const float y = 3.56f, w = 1.22f, h = .305f, z = -5.603f;
            Box(materials.zinc, x, y, -5.547f, w + .022f, h + .022f, .11f);
            Part(materials.address, null).Decal(new Vector3(x - w / 2, y - h / 2, z),
                new Vector3(x + w / 2, y - h / 2, z), new Vector3(x + w / 2, y + h / 2, z),
                new Vector3(x - w / 2, y + h / 2, z), -1);
        }

        void Curtains(float x, float y, float width, float height, int side, bool occupied, bool dim, ApartmentLights.Room room)
        {
            int arrangement = interiors.Next(7);
            int fabric = interiors.Next(materials.unlitFabric.Length);
            var dark = materials.unlitFabric[fabric];
            var lit = materials.backlitFabric[fabric + (dim ? materials.unlitFabric.Length : 0)];
            if (room != null)
            {
                room.litCloth = lit;
                room.darkCloth = dark;
            }
            var cloth = Part(occupied ? lit : dark, room == null ? null : roomGroup + ApartmentLights.CurtainSuffix);
            float left = .10f + .33f * (float)interiors.NextDouble();
            float right = .10f + .33f * (float)interiors.NextDouble();
            bool closed = arrangement <= 1;
            if (closed) { left = arrangement == 0 ? .48f : .54f; right = 1f - left; }
            if (arrangement == 2) { left += .22f; right = 0; }
            if (arrangement == 3) { right += .22f; left = 0; }
            float top = y + height * .5f - .04f;
            float hem = y - height * .5f + .025f;
            float gatheredWidth = .72f + .10f * (float)interiors.NextDouble();
            for (int hand = -1; hand <= 1; hand += 2)
            {
                float span = (width - .07f) * (hand < 0 ? left : right);
                if (span <= 0) continue;
                float outer = x + hand * (width * .5f - .035f);
                Vector3 Point(int pleat, bool upper)
                {
                    float t = pleat / 12f;
                    float gather = arrangement >= 4 && !upper ? gatheredWidth : 1f;
                    return new Vector3(outer - hand * span * t * gather,
                        upper ? top : hem,
                        side * (5.264f + .013f * Mathf.Cos(pleat * Mathf.PI)));
                }
                for (int i = 0; i < 12; i++)
                {
                    var a = Point(i, false); var b = Point(i + 1, false);
                    var c = Point(i + 1, true); var d = Point(i, true);
                    if (side * hand < 0) cloth.Face(a, b, c, d);
                    else cloth.Face(d, c, b, a);
                }
            }
        }

        void Frame(float x, float y, float z, float width, float height, Material frame, Material backing, int side, int sashes, bool solidLowerPanel = false, bool barred = false)
        {
            const float divider = .073f;
            float outer = settings.IsSchool ? .046f : .084f;
            float front = z + side * .116f;
            for (int s = -1; s <= 1; s += 2)
            {
                Box(frame, x + s * (width - outer) / 2, y, front, outer, height, .126f);
                Box(frame, x, y + s * (height - outer) / 2, front, width, outer, .126f);
            }
            float left = x - width / 2 + outer, right = x + width / 2 - outer;
            float bottom = y - height / 2 + outer, top = y + height / 2 - outer;
            float span = width - 2 * outer;
            for (int sash = 0; sash < sashes; sash++)
            {
                float edge = sash == sashes - 1 ? right :
                    x - width / 2 + outer + span * (sashes == 2 ? .44f : (sash + 1f) / sashes);
                float paneRight = edge - (sash == sashes - 1 ? 0 : divider / 2);
                if (sash == 0)
                {
                    float transom = Mathf.Lerp(bottom, top, solidLowerPanel ? .40f : .66f);
                    if (solidLowerPanel)
                    {
                        Box(frame, (left + paneRight) / 2, transom, front, paneRight - left, .062f, .107f);
                        float panelTop = transom - .031f;
                        Box(frame, (left + paneRight) * .5f, (bottom + panelTop) * .5f, front,
                            paneRight - left, panelTop - bottom, .060f);
                        Sash(left, paneRight, transom + .031f, top, z, side, backing);
                    }
                    else OpeningSash(left, paneRight, bottom, transom, top, z, side, backing, barred);
                }
                else Sash(left, paneRight, bottom, top, z, side, backing);

                if (sash < sashes - 1)
                    Box(frame, edge, y, front, divider, height - 2 * outer, .128f);
                left = edge + divider / 2;
            }
        }

        void OpeningSash(float left, float right, float sill, float transom, float top, float z, int side, Material backing, bool barred)
        {
            const float rail = .031f;
            float bottom = transom + rail;
            float w = right - left, h = top - bottom, x = (left + right) / 2, y = (bottom + top) / 2;
            float depth = z + side * .14f;
            Box(backing, x, (sill + top) / 2, z, w, top - sill, .025f, roomGroup);
            var trim = Part(materials.WhiteFrame(2), VentFrames);
            int start = trim.VertexCount;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                trim.Box(new Vector3(x + sign * (w - rail) / 2, y, depth), new Vector3(rail, h, .046f), Quaternion.identity);
                trim.Box(new Vector3(x, y + sign * (h - rail) / 2, depth), new Vector3(w - 2*rail, rail, .046f), Quaternion.identity);
            }
            float handleDepth = depth - side * .033f;
            trim.Box(new Vector3(right - .022f, y, handleDepth), new Vector3(.045f, .013f, .023f), Quaternion.identity);
            // The crossbar belongs to the main sash. Keep its vertices contiguous with the vent.
            int lowerStart = trim.VertexCount;
            float lowerTop = transom - rail;
            float lowerY = (sill + lowerTop) / 2;
            trim.Box(new Vector3(x, transom, depth), new Vector3(w, rail * 2, .046f), Quaternion.identity);
            trim.Box(new Vector3(x, sill + rail / 2, depth), new Vector3(w, rail, .046f), Quaternion.identity);
            for (int sign = -1; sign <= 1; sign += 2)
                trim.Box(new Vector3(x + sign * (w - rail) / 2, lowerY + rail / 2, depth),
                    new Vector3(rail, lowerTop - sill - rail, .046f), Quaternion.identity);
            trim.Box(new Vector3(right - rail / 2, lowerY, handleDepth), new Vector3(.026f, .105f, .023f), Quaternion.identity);
            Vector3 hinge = new(left, y, depth + side * .023f);
            Vector3 across = Vector3.right * w;
            if (endOffset != 0)
            {
                hinge = new Vector3(hinge.z + endOffset, y, -left);
                across = Vector3.back * w;
            }
            vents.Add(new WindowVents.Leaf {
                hinge = hinge, across = across, height = h,
                swing = -side * (barred ? Mathf.Asin(.13f / w) * Mathf.Rad2Deg : 68f),
                frameStart = start, frameCount = lowerStart - start,
                lowerHeight = bottom - sill, lowerFrameCount = trim.VertexCount - lowerStart,
                glassStart = Part(materials.windowGlass, null).VertexCount
            });
            GlassQuad(materials.windowGlass, null, left + rail, right - rail, bottom + rail, top - rail, depth, side);
            GlassQuad(materials.windowGlass, null, left + rail, right - rail, sill + rail, lowerTop, depth, side);
        }

        void Sash(float left, float right, float bottom, float top, float z, int side, Material backing)
        {
            Box(backing, (left + right) / 2, (bottom + top) / 2, z,
                right - left, top - bottom, .025f, roomGroup);
            GlassQuad(materials.windowGlass, null, left, right, bottom, top, z + side * .081f, side);
        }

        void GlassQuad(Material glass, string group, float left, float right, float bottom, float top, float z, int side)
        {
            Part(glass, group).Decal(new Vector3(left, bottom, z), new Vector3(right, bottom, z),
                new Vector3(right, top, z), new Vector3(left, top, z), side);
        }

        void Grille(float x, float y, float z, float width, float height, bool mirror)
        {
            const string group = "Решётки первого этажа";
            float half = width / 2 - .085f, bottom = y - height / 2 + .08f, top = y + height / 2 - .08f;
            float direction = mirror ? -1f : 1f;
            foreach (int side in new[] { -1, 1 })
            {
                Box(materials.iron, x + side * half, (bottom + top) / 2, z, .028f, top - bottom, .036f, group);
                Box(materials.iron, x, side < 0 ? bottom : top, z, 2 * half, .028f, .036f, group);
            }
            // Rays leave the lower corner and end on the top and far edges of the frame.
            var corner = new Vector3(x - direction * half, bottom, z);
            for (int i = 1; i <= 6; i++)
            {
                float spread = i / 7f;
                GrilleBar(corner, new Vector3(x + direction * half, Mathf.Lerp(bottom, top, spread), z), group);
                GrilleBar(corner, new Vector3(x + direction * half * (1 - 2 * spread), top, z), group);
            }
        }

        void GrilleBar(Vector3 from, Vector3 to, string group)
        {
            var direction = to - from;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            Part(materials.iron, group).Box((from + to) / 2,
                new Vector3(direction.magnitude, .022f, .027f), Quaternion.Euler(0, 0, angle));
        }

        const float DoorOpening = 1.48f;

        void PlinthLayer(Material material, float y, float height, float depth, float extraLength)
        {
            float halfLength = (Length + extraLength) * .5f;
            float left = -halfLength;
            for (int index = 0; index < settings.Sections; index++)
            {
                float center = EntranceX(index);
                float right = center - DoorOpening * .5f;
                Box(material, (left + right) * .5f, y, 0, right - left, height, depth);
                // Continue the foundation behind the threshold and along the rear facade.
                float rear = depth * .5f;
                const float thresholdBack = -5.18f;
                Box(material, center, y, (rear + thresholdBack) * .5f,
                    DoorOpening, height, rear - thresholdBack);
                left = center + DoorOpening * .5f;
            }
            Box(material, (left + halfLength) * .5f, y, 0, halfLength - left, height, depth);
        }

        string BulbName(float x) => $"Плафон подъезда {EntranceIndex(x) + 1}";

        const float CanopyCenterY = 3.15f, CanopyThickness = .17f;
        const float CanopyCenterDepth = 6.19f, CanopyDepth = 1.75f;

        void Entrance(float x, int side)
        {
            const float grade = .02f, doorHeight = 2.12f, panelWidth = .32f, leafWidth = 1.06f;
            float lift = settings.gazoprovod ? StepHeight : 0;
            float centerY = lift + grade + doorHeight / 2 + .014f;
            float doorZ = side * 5.34f;
            // Retain the head and jambs around the opening, with a dark recess behind it.
            Box(materials.iron, x, 2.69f, side * 5.27f, DoorOpening, 1.07f, .10f);
            foreach (int hand in new[] { -1, 1 })
                Box(materials.iron, x + hand * .718f, 1.08f + lift, side * 5.27f, .044f, 2.16f, .10f);
            Box(materials.recess, x, 1.63f, side * 5.13f, DoorOpening, 3.21f, .04f);
            int index = EntranceIndex(x);
            int pattern = (int)((uint)settings.seed % 1000) * 5 + index;
            var enamel = materials.entranceDoor ? materials.entranceDoor : materials.iron;
            Part(enamel, $"Дверь подъезда {index + 1}").Panel(new Vector3(x + .166f, centerY, doorZ),
                new Vector3(leafWidth, doorHeight, .055f), pattern);
            Part(enamel, "Панели под кодовые замки").Panel(new Vector3(x - .536f, centerY, doorZ),
                new Vector3(panelWidth, doorHeight, .055f), pattern, 2f);
            Box(materials.zinc, x - .26f, 1.06f + lift, side * 5.398f, .035f, .20f, .073f, $"Ручка подъезда {index + 1}");
            // Two fixed, dark transom panes fill the opening above the steel door.
            if (!settings.gazoprovod)
                foreach (int hand in new[] { -1, 1 })
                    Box(materials.window, x + hand * .34f, 2.58f, doorZ, .635f, .70f, .036f);

            float lampDepth = LampDepth(index);
            if (canopies[index]) Canopy(x, side, breaks[index]);
            else Box(materials.iron, x, 3.035f, side * 5.516f, .22f, .13f, .082f);
            Box(materials.iron, x, 3.035f, side * lampDepth, .25f, .052f, .21f);
            Box(materials.entranceLamp, x, 2.982f, side * lampDepth, .19f, .068f, .153f, BulbName(x));
        }

        void Canopy(float x, int side, CornerBreak chip)
        {
            var slab = Part(materials.canopyConcrete ? materials.canopyConcrete : materials.concrete, null);
            var metal = Part(materials.roof, null);
            void Layer(Geometry mesh, float y, float halfWidth, float halfDepth, float thickness, bool concrete)
            {
                if (mesh == null) return;
                Vector3 center = new(x, y, side * CanopyCenterDepth);
                if (chip.hand == 0)
                {
                    mesh.Box(center, new Vector3(2 * halfWidth, thickness, 2 * halfDepth), Quaternion.identity);
                    return;
                }
                Vector3 Point(float u, float v) => center + new Vector3(chip.hand * u, 0, side * v);
                var rim = new List<Vector3> { Point(-halfWidth,-halfDepth), Point(halfWidth,-halfDepth) };
                for (int i = 0; i <= CornerBreak.Steps; i++)
                    rim.Add(Point(halfWidth - chip.width * i / CornerBreak.Steps, halfDepth - chip.Cut(i)));
                rim.Add(Point(-halfWidth,halfDepth));
                Vector3 up = Vector3.up * (thickness / 2);
                for (int i = 0; i < rim.Count; i++)
                {
                    int j = (i + 1) % rim.Count;
                    int first = chip.hand == side ? j : i, last = chip.hand == side ? i : j;
                    Vector3 a = rim[first], b = rim[last];
                    mesh.Face(center + up, a + up, b + up);
                    mesh.Face(center - up, b - up, a - up);
                    if (concrete && i >= 2 && i < 2 + CornerBreak.Steps)
                    {
                        // Recess the fractured core between the two chipped faces.
                        Vector3 Core(int k)
                        {
                            if (k == 2 || k == 2 + CornerBreak.Steps) return rim[k];
                            float pit = .018f + .035f * Mathf.Abs(Mathf.Sin(k * 13.7f + x));
                            return rim[k] + new Vector3(-chip.hand * pit, .031f * Mathf.Sin(k * 7.9f), -side * pit);
                        }
                        var ca = Core(first);
                        var cb = Core(last);
                        mesh.Face(a + up, ca, cb);
                        mesh.Face(a + up, cb, b + up);
                        mesh.Face(ca, a - up, b - up);
                        mesh.Face(ca, b - up, cb);
                    }
                    else mesh.Face(a + up, a - up, b - up, b + up);
                }
            }
            Layer(slab, CanopyCenterY, 1.31f, CanopyDepth / 2, CanopyThickness, true);
            Layer(shadow, CanopyCenterY, 1.31f, CanopyDepth / 2, CanopyThickness, true);
            Layer(metal, 3.24f, 1.33f, .895f, .022f, false);
            Box(materials.roof, x - chip.hand * chip.width / 2, 3.205f, side * 7.08f, 2.66f - chip.width, .085f, .02f);
            foreach (int hand in new[] { -1, 1 })
            {
                float loss = hand == chip.hand ? chip.depth : 0;
                Box(materials.roof, x + hand * 1.32f, 3.205f, side * (6.19f - loss / 2), .02f, .085f, 1.79f - loss);
            }
            for (int seam = -1; seam <= 1; seam++)
                Box(materials.roof, x + seam * .65f, 3.257f, side * 6.19f, .024f, .026f, 1.78f);
            SnowCap(x, 3.251f, side * 6.19f, 2.66f, 1.79f, .26f, canopy: true, chip: chip);
        }

        // Exposed cantilever, measured from the brick face to the nose of the slab.
        const float BalconyProjection = .90f;
        const float BalconyFront = Depth / 2 + BalconyProjection;

        void BalconyParapet(float x, float y, int pattern, int facadeSide)
        {
            const float sideDepth = BalconyProjection + .02f;
            float face = facadeSide * BalconyFront, sideZ = facadeSide * (BalconyFront - sideDepth / 2 + .005f);
            const float width = 2.23f, halfWidth = 1.09f;
            var panels = Part(materials.weatheredBalconyPanels, BalconyPanelsGroup);
            panels.Panel(new Vector3(x, y + .522f, face), new Vector3(width, 1.036f, .055f), pattern);
            Box(materials.iron, x, y + 1.045f, face, width + .025f, .035f, .080f);
            Box(materials.iron, x, y + .019f, face, width, .028f, .063f);
            for (int i = -1; i <= 1; i += 2)
                Box(materials.zinc, x + i * width / 6, y + .55f, face + facadeSide * .029f, .012f, .95f, .008f);

            foreach (int side in new[] { -1, 1 })
            {
                float edge = x + side * halfWidth;
                panels.Panel(new Vector3(edge, y + .522f, sideZ), new Vector3(.055f, 1.036f, sideDepth), pattern);
                Box(materials.iron, edge, y + 1.045f, sideZ, .080f, .035f, sideDepth + .03f);
                Box(materials.iron, edge, y + .019f, sideZ, .063f, .028f, sideDepth);
                Box(materials.iron, edge, y + .55f, face, .064f, 1f, .061f);
                Box(materials.zinc, edge + side * .029f, y + .55f, sideZ, .008f, .95f, .012f);
            }
        }

        void Balcony(float x, float y, bool glazed, int index, int side, bool exposed)
        {
            const float slabCenter = -.075f, slabThickness = .16f, slabDepth = BalconyProjection + .05f;
            Box(materials.concrete, x, y + slabCenter, side * (BalconyFront - slabDepth / 2), 2.24f, slabThickness, slabDepth);
            // The parapet is solid even on open balconies.
            shadow?.Box(new Vector3(x, y + .45f, side * (BalconyFront - slabDepth / 2)),
                new Vector3(2.24f, 1.2f, slabDepth), Quaternion.identity);
            var pattern = new System.Random(unchecked(settings.seed + index * 73856093)).Next(1024);
            BalconyParapet(x, y, pattern, side);
            if (!glazed)
            {
                SnowCap(x, y + 1.0625f, side * BalconyFront, 2.255f, .104f, .125f);
                foreach (int hand in new[] { -1, 1 })
                    SnowCap(x + hand * 1.09f, y + 1.0625f, side * (Depth / 2 + BalconyProjection / 2 - .035f), .104f, BalconyProjection - .01f, .125f);
                return;
            }

            // The upper balcony slab doubles as the ceiling of the enclosure below.
            float frameTop = exposed ? 2.18f : FloorHeight + slabCenter - slabThickness / 2 - .0325f;
            float postHeight = frameTop - 1.03f;
            float postCenter = y + 1.03f + postHeight / 2;
            var glazingRandom = new System.Random(unchecked((settings.seed ^ 0x51BAC) + index * 19349663));
            Material trim = materials.balconyFrames[glazingRandom.Next(materials.balconyFrames.Length)];
            int panes = glazingRandom.Next(3, 6);
            float postWidth = Mathf.Lerp(.045f, .078f, (float)glazingRandom.NextDouble());
            float crossbar = Mathf.Lerp(1.044f, frameTop, .43f + .35f * (float)glazingRandom.NextDouble());
            string glazingGroup = $"Наружное стекло балкона {index + 1:00}";
            const float halfSpan = 1.094f;
            float leftPost = x - halfSpan;
            Box(trim, leftPost, postCenter, side * (BalconyFront + .022f), postWidth, postHeight, .083f);
            for (int i = 1; i <= panes; i++)
            {
                float offset = i == panes ? 0 : ((float)glazingRandom.NextDouble() - .5f) * .32f;
                float rightPost = x - halfSpan + 2 * halfSpan * (i + offset) / panes;
                Box(trim, rightPost, postCenter, side * (BalconyFront + .022f), postWidth, postHeight, .083f);
                float left = leftPost + postWidth / 2, right = rightPost - postWidth / 2;
                GlassQuad(materials.balconyGlass, glazingGroup, left, right, y + 1.0775f, y + crossbar - .0335f, side * (BalconyFront + .013f), side);
                GlassQuad(materials.balconyGlass, glazingGroup, left, right, y + crossbar + .0335f, y + frameTop - .0335f, side * (BalconyFront + .013f), side);
                leftPost = rightPost;
            }
            foreach (float barY in new[] { 1.044f, crossbar, frameTop })
                Box(trim, x, y + barY, side * (BalconyFront + .022f), 2.23f, .067f, .083f);
            foreach (int s in new[] { -1, 1 })
            {
                float edge = x + s * 1.095f;
                Box(materials.balconyGlass, edge, y + (1.0775f + frameTop - .0325f) / 2, side * (Depth / 2 + BalconyProjection / 2 + .005f), .014f, frameTop - .0325f - 1.0775f, BalconyProjection - .04f, glazingGroup);
                foreach (float barY in new[] { 1.044f, crossbar, frameTop })
                    Box(trim, edge, y + barY, side * (Depth / 2 + BalconyProjection / 2 + .005f), .073f, .065f, BalconyProjection - .02f);
                for (int i = 0; i < 3; i++)
                    Box(trim, edge, postCenter, side * (Depth / 2 + .04f + i * (BalconyProjection - .058f) / 2), .073f, postHeight, .064f);
            }
            if (!exposed) return;
            SnowCap(x, y + 2.260f, side * (Depth / 2 + BalconyProjection / 2 - .005f), 2.32f, (BalconyProjection + .15f), .26f, canopy: true);
            shadow?.Box(new Vector3(x, y + 2.23f, side * (Depth + BalconyProjection) * .5f),
                new Vector3(2.32f, .06f, BalconyProjection + .15f), Quaternion.identity);
            Box(materials.zinc, x, y + 2.228f, side * (Depth / 2 + BalconyProjection / 2 - .005f), 2.32f, .064f, (BalconyProjection + .15f));
        }

        float RoofHalfLength => Length / 2 + .36f;
        const float RoofHalfDepth = 5.83f;
        float SoffitBottom => Eaves - .144f;
        const float RoofPitch = .36f;

        Vector3 RoofPoint(float x, float z)
        {
            if (settings.IsSchool) return new Vector3(x, SchoolDeckAt(z), z);
            if (settings.flatRoof) return new Vector3(x, Eaves + .11f, z);
            float run = Mathf.Min(RoofHalfLength - Mathf.Abs(x), RoofHalfDepth - Mathf.Abs(z));
            return new Vector3(x, Eaves + .11f + run * RoofPitch, z);
        }

        const float RoofSheetWidth = .65f;

        void StandingSeams(Geometry metal, float halfWidth, float halfRun, bool hip)
        {
            for (int i = 0; (i + .5f) * RoofSheetWidth < halfWidth - .14f; i++)
            {
                foreach (int side in new[] { -1, 1 })
                foreach (int slope in new[] { -1, 1 })
                {
                    float across = side * (i + .5f) * RoofSheetWidth;
                    float inner = Mathf.Max(0, halfRun - (halfWidth - Mathf.Abs(across))) + .065f;
                    Vector3 Point(float run) => hip ? RoofPoint(run * slope, across) : RoofPoint(across, run * slope);
                    var start = Point(halfRun - .035f);
                    var end = Point(inner);
                    var offset = Vector3.Cross(Vector3.up, (end - start).normalized).normalized * .022f;
                    var fold = Vector3.up * .038f;
                    metal.Face(start - offset, end - offset, end + fold, start + fold);
                    metal.Face(start + fold, end + fold, end + offset, start + offset);
                }
            }
        }

        void SnowCap(float x, float y, float z, float width, float depth, float thickness, bool pitched = false, bool canopy = false, bool round = false, float slope = 0, CornerBreak chip = default)
        {
            string group = SplitNine && !pitched && y < Eaves
                ? (x < 0 ? "Снег слева" : "Снег справа") : "Снег";
            var cap = Part(materials.snow, group);
            bool sill = slope != 0f;
            float spacing = canopy ? .065f : pitched ? .25f : .13f;
            int columns = Mathf.Max(4, Mathf.CeilToInt(width / spacing));
            int rows = Mathf.Max(4, Mathf.CeilToInt(depth / spacing));
            int first = cap.VertexCount;
            float lip = Mathf.Min(width * .45f, depth * .45f, thickness * .72f);
            var offset = materials.snow.GetVector("_WeatherOffset");
            // Dedicated edge rows roll the snow down to meet even a narrow handrail.
            float Axis(int i, int count, float size) => i == 0 ? -size / 2 : i == count ? size / 2 :
                Mathf.Lerp(-size / 2 + lip, size / 2 - lip, (i - 1f) / (count - 2f));
            for (int row = 0; row <= rows; row++)
            for (int col = 0; col <= columns; col++)
            {
                float dx = Axis(col, columns, width), dz = Axis(row, rows, depth);
                float localDepth = thickness;
                if (round)
                {
                    // Map the cap grid onto a disk, tapering to the rim of the pipe lid.
                    float u = 2f * col / columns - 1f, v = 2f * row / rows - 1f;
                    dx = width * .5f * u * Mathf.Sqrt(1f - .5f * v * v);
                    dz = depth * .5f * v * Mathf.Sqrt(1f - .5f * u * u);
                    localDepth *= Mathf.Sqrt(Mathf.Max(0, (1f - u * u) * (1f - v * v)));
                }
                else if (canopy && !sill)
                {
                    dx = width * ((float)col / columns - .5f);
                    dz = depth * ((float)row / rows - .5f);
                    float nx = dx / (width * .5f), nz = dz / (depth * .5f);
                    float patch = Mathf.PerlinNoise(offset.x + (x + dx) * 1.8f, offset.y + (z + dz) * 1.8f);
                    float edge = Mathf.Min(width * .5f - Mathf.Abs(dx), depth * .5f - Mathf.Abs(dz));
                    float edgeScale = Mathf.Min(1f, depth / .85f);
                    float bevel = Mathf.Lerp(.14f, .35f, patch) * edgeScale;
                    localDepth *= Mathf.SmoothStep(0, 1, edge / bevel) * (.90f + .17f * patch);
                    // Pull the perimeter inward unevenly and soften the rectangular corners.
                    dx -= nx * edgeScale * (.055f * patch + .08f * Mathf.Pow(Mathf.Abs(nz), 8));
                    dz -= nz * edgeScale * (.065f * (1 - patch) + .08f * Mathf.Pow(Mathf.Abs(nx), 8));
                }
                if (chip.hand != 0)
                {
                    float t = (width * .5f - chip.hand * dx) / chip.width;
                    if (t < 1)
                    {
                        float sample = Mathf.Max(0, t * CornerBreak.Steps);
                        int segment = Mathf.Min(CornerBreak.Steps - 1, (int)sample);
                        float cut = Mathf.Lerp(chip.Cut(segment), chip.Cut(segment + 1), sample - segment);
                        // Compress the front rows onto the broken edge, retaining the zero-depth rim.
                        dz += Mathf.Max(0, cut) * (.5f - dz / depth);
                    }
                }
                var point = pitched ? RoofPoint(x + dx, z + dz) : new Vector3(x + dx, y + slope * dz, z + dz);
                bool rim = col == 0 || row == 0 || col == columns || row == rows;
                cap.SnowVertex(point, rim ? 0 : localDepth, thickness, pitched, canopy, sill);
                if (col > 0 && row > 0)
                {
                    int i = first + row * (columns + 1) + col;
                    cap.SnowCell(i, columns + 1);
                }
            }
        }

        void FlatRoof()
        {
            float top = Eaves + .11f;
            float w = RoofHalfLength * 2, d = RoofHalfDepth * 2;
            Box(materials.concrete, 0, (SoffitBottom + top - .04f) / 2, 0, w, top - .04f - SoffitBottom, d);
            Box(materials.felt, 0, top - .02f, 0, w, .04f, d);
            for (int strip = -5; strip <= 5; strip++)
                Box(materials.felt, 0, top, strip, w - .6f, .014f, .065f);
            if (shadow != null)
                shadow.Box(new Vector3(0, Eaves, 0), new Vector3(w, .2f, d), Quaternion.identity);

            // Leave room outside the parapet for the existing gutters and ladder.
            void Parapet(float x, float z, float width, float depth)
            {
                Box(materials.concrete, x, top + .21f, z, width, .42f, depth, "Парапет");
                Box(materials.zinc, x, top + .435f, z, width + .04f, .03f, depth + .04f);
                SnowCap(x, top + .45f, z, width + .04f, depth + .04f, .11f);
            }
            foreach (int side in new[] { -1, 1 })
            {
                Parapet(0, side * 5.48f, Length + .20f, .20f);
                Parapet(side * Length / 2, 0, .20f, 10.72f);
            }
            SnowCap(0, top, 0, Length - .18f, 10.78f, .28f, pitched: true);
        }

        void PitchedRoof()
        {
            float ridgeEnd = RoofHalfLength - RoofHalfDepth;
            var frontLeft = RoofPoint(-RoofHalfLength, -RoofHalfDepth);
            var frontRight = RoofPoint(RoofHalfLength, -RoofHalfDepth);
            var backLeft = RoofPoint(-RoofHalfLength, RoofHalfDepth);
            var backRight = RoofPoint(RoofHalfLength, RoofHalfDepth);
            var ridgeLeft = RoofPoint(-ridgeEnd, 0);
            var ridgeRight = RoofPoint(ridgeEnd, 0);
            var metal = Part(materials.roof, null);
            void Slopes(Geometry mesh)
            {
                mesh.Face(frontLeft, ridgeLeft, ridgeRight, frontRight);
                mesh.Face(backRight, ridgeRight, ridgeLeft, backLeft);
                mesh.Face(frontLeft, backLeft, ridgeLeft);
                mesh.Face(frontRight, ridgeRight, backRight);
            }
            Slopes(metal);
            if (shadow != null) Slopes(shadow);

            SnowCap(0, 0, 0, RoofHalfLength * 2, RoofHalfDepth * 2, .28f, pitched: true);
            StandingSeams(metal, RoofHalfLength, RoofHalfDepth, false);
            StandingSeams(metal, RoofHalfDepth, RoofHalfLength, true);
            RoofGuardrail();

            // Fold the exposed metal down over the eaves.
            var drop = Vector3.down * .085f;
            float soffitTop = frontLeft.y + drop.y;
            Box(materials.roof, 0, (SoffitBottom + soffitTop) * .5f, 0,
                RoofHalfLength * 2, soffitTop - SoffitBottom, RoofHalfDepth * 2);
            metal.Face(frontRight, frontRight + drop, frontLeft + drop, frontLeft);
            metal.Face(backLeft, backLeft + drop, backRight + drop, backRight);
            metal.Face(frontLeft, frontLeft + drop, backLeft + drop, backLeft);
            metal.Face(backRight, backRight + drop, frontRight + drop, frontRight);

        }

        void Roof()
        {
            if (settings.flatRoof) FlatRoof();
            else PitchedRoof();

            float start = -(Length - 42f) / 2;
            VentedBox(start - 17.7f, 2.98f);
            VentedBox(start - 10.7f, -1.96f);
            VentedBox(start + .75f, -.47f);
            VentedBox(start + 11.92f, 2.95f);
            RoofPipe(start - 18.9f, -.2f);
            RoofPipe(start - 5.65f, 2.9f);
            RoofPipe(start + 6.15f, 1.42f);
            RoofPipe(start + 15.05f, -3.42f);
            for (int section = 3; section < settings.Sections; section++)
            {
                float x = -Length / 2 + section * 14 + 7;
                VentedBox(x - 2f, section % 2 == 0 ? 2f : -2f);
                RoofPipe(x + 3f, 1.5f);
            }

            var aerials = Part(materials.zinc, "Телевизионные антенны");
            var random = new System.Random(settings.seed ^ 0x74AC);
            var aim = Quaternion.Euler(0, 24f + 41f * (float)random.NextDouble(), 0) * Vector3.right;
            RoofAerial(start - 10.7f, -1.96f, aerials, aim, 2.9f + .4f * (float)random.NextDouble(), false);
            // The second mast is clamped to the last ventilation shaft, including on longer blocks.
            bool extended = settings.Sections > 3;
            RoofAerial(extended ? Length / 2 - 9f : start + 11.92f,
                extended ? ((settings.Sections - 1) % 2 == 0 ? 2f : -2f) : 2.95f,
                aerials, aim, 3.8f + .4f * (float)random.NextDouble(), true);
        }

        void RoofGuardrail()
        {
            var steel = Part(materials.iron, "Ограждение кровли");
            const float inset = .38f, halfOpening = .48f;
            float x = RoofHalfLength - inset, z = RoofHalfDepth - inset;
            // Follow the eaves from one side of the fire ladder to the other.
            var feet = new[] {
                RoofPoint(-x, -halfOpening), RoofPoint(-x, -z), RoofPoint(x, -z),
                RoofPoint(x, z), RoofPoint(-x, z), RoofPoint(-x, halfOpening)
            };
            var top = Vector3.up * .60f;
            for (int i = 1; i < feet.Length; i++)
            {
                var start = feet[i - 1];
                var end = feet[i];
                steel.RoundBar(new[] { start + top, end + top }, .018f);
                steel.RoundBar(new[] { start + top * .5f, end + top * .5f }, .013f);
                int spans = Mathf.CeilToInt(Vector3.Distance(start, end) / 1.8f);
                for (int j = 0; j < spans; j++)
                {
                    var foot = Vector3.Lerp(start, end, (float)j / spans);
                    steel.RoundBar(new[] { foot, foot + top }, .018f);
                }
            }
            var last = feet[feet.Length - 1];
            steel.RoundBar(new[] { last, last + top }, .018f);
        }

        void RoofAerial(float ventX, float z, Geometry metal, Vector3 aim, float height, bool doubleArray)
        {
            float x = ventX + .72f;
            var foot = RoofPoint(x, z);
            var tip = foot + Vector3.up * height;
            metal.RoundBar(new[] { foot, tip }, .028f);
            float ventY = RoofPoint(ventX, z).y;
            foreach (float bracket in new[] { .26f, .65f })
            {
                Box(materials.iron, ventX + .64f, ventY + bracket, z, .19f, .048f, .09f);
                metal.Cylinder(x, ventY + bracket, z, .038f, .056f);
            }
            var across = Vector3.Cross(aim, Vector3.up);
            void Array(Vector3 hub, int rods, float span, float halfWidth)
            {
                metal.RoundBar(new[] { hub - aim * span * .5f, hub + aim * span * .5f }, .023f);
                for (int i = 0; i < rods; i++)
                {
                    float t = (float)i / (rods - 1);
                    var center = hub + aim * ((t - .5f) * (span - .09f)) + Vector3.up * .023f;
                    var arm = across * Mathf.Lerp(halfWidth, halfWidth * .65f, t);
                    metal.RoundBar(new[] { center - arm, center + arm }, .014f);
                }
            }
            Array(tip - Vector3.up * .09f, doubleArray ? 6 : 4, doubleArray ? 1.65f : 1.15f, .56f);
            if (doubleArray) Array(tip - Vector3.up * 1.08f, 3, 1.28f, 1.04f);
        }

        void Icicles()
        {
            var ice = Part(materials.ice, "Сосульки");
            var random = new System.Random(settings.seed ^ 0x1C1C);
            float Roll() => (float)random.NextDouble();
            foreach (bool end in new[] { false, true })
            foreach (int side in new[] { -1, 1 })
            {
                float run = end ? RoofHalfDepth : RoofHalfLength;
                float edge = side * ((end ? RoofHalfLength : RoofHalfDepth) - .075f);
                float along = -run + .06f;
                while (along < run - .06f)
                {
                    int count = random.Next(3, 10);
                    for (int i = 0; i < count && along < run - .06f; i++)
                    {
                        // Embed the broad end in the underside of the drip edge on every facade.
                        var root = end ? new Vector3(edge, SoffitBottom + .008f, along)
                            : new Vector3(along, SoffitBottom + .008f, edge);
                        float length = .19f + 1.05f * Mathf.Pow(Roll(), 1.5f);
                        ice.Icicle(root, length, .024f + length * .042f, Roll() * .78f,
                            Roll() * Mathf.PI, new Vector3(Roll() - .5f, 0, Roll() - .5f) * .046f);
                        along += .11f + Roll() * .15f;
                    }
                    along += .25f + Roll() * .79f;
                }
            }
            for (int i = 0; i < settings.Sections; i++)
            {
                if (!canopies[i]) continue;
                var chip = breaks[i];
                float along = -1.25f + Roll() * .08f + (chip.hand < 0 ? chip.width : 0);
                const float underside = CanopyCenterY - CanopyThickness / 2;
                const float lip = CanopyCenterDepth + CanopyDepth / 2 - .022f;
                bool first = true;
                while (along < 1.27f - (chip.hand > 0 ? chip.width : 0))
                {
                    float length = .19f + .46f * Mathf.Pow(Roll(), 1.35f);
                    ice.Icicle(new Vector3(EntranceX(i) + along, underside + .002f, -lip), length * .5f,
                        .016f + .044f * length, first ? 0 : Roll() * .47f, Roll() * Mathf.PI,
                        new Vector3(Roll() - .5f, 0, Roll() - .5f) * .015f);
                    along += .078f + Roll() * .093f;
                    first = false;
                }
            }
        }

        void VentedBox(float x, float z)
        {
            float y = RoofPoint(x, z).y;
            var flashing = Part(materials.roofPatch, null);
            var lift = Vector3.up * .018f;
            flashing.Face(RoofPoint(x - .76f, z - .57f) + lift, RoofPoint(x - .76f, z + .57f) + lift,
                RoofPoint(x + .76f, z + .57f) + lift, RoofPoint(x + .76f, z - .57f) + lift);
            Box(materials.concrete, x, y + .23f, z, 1.12f, 1.05f, .82f);
            Box(materials.recess, x, y + .38f, z - .414f, .83f, .51f, .035f);
            for (int step = 0; step < 6; step++)
                Box(materials.zinc, x, y + .164f + step * .086f, z - .445f, .83f, .03f, .073f, angle: -19);
            Box(materials.concrete, x, y + .792f, z, 1.26f, .073f, .95f);
            Box(materials.zinc, x, y + .837f, z, 1.32f, .030f, .99f);
            SnowCap(x, y + .852f, z, 1.32f, .99f, .16f, canopy: true);
        }

        void FireLadder()
        {
            var steel = Part(materials.iron, "Пожарная лестница");
            const float bottom = 2.45f, halfWidth = .30f, bend = .37f;
            float wall = -Length / 2, front = -RoofHalfLength - .10f;
            float shoulder = Eaves + .64f, inner = front + 2 * bend;
            foreach (int side in new[] { -1, 1 })
            {
                float z = side * halfWidth;
                Vector3 Point(float x, float y) => new Vector3(x, y, z);
                var rail = new List<Vector3> { Point(front, bottom) };
                for (int i = 0; i <= 12; i++)
                {
                    float a = i * Mathf.PI / 12;
                    rail.Add(Point(front + bend * (1 - Mathf.Cos(a)), shoulder + bend * Mathf.Sin(a)));
                }
                rail.Add(Point(inner, RoofPoint(inner, z).y));
                steel.RoundBar(rail, .028f);
                for (float y = bottom + .23f; y < Eaves; y += 2.55f)
                {
                    steel.Box(Point(wall - .006f, y), new Vector3(.026f, .17f, .11f), Quaternion.identity);
                    steel.Box(Point((wall + front) / 2, y), new Vector3(wall - front, .042f, .042f), Quaternion.identity);
                }
            }
            for (float y = bottom + .075f; y <= Eaves + .24f; y += .31f)
                steel.RoundBar(new[] { new Vector3(front, y, -halfWidth), new Vector3(front, y, halfWidth) }, .018f);
        }

        void Downpipe(float x, int side)
        {
            const float radius = .074f;
            Vector3 Point(float height, float outward) => new Vector3(x, height, side * outward);
            var route = new[] {
                Point(Eaves + .07f, 5.77f), Point(Eaves - .13f, 5.77f),
                Point(Eaves - .27f, 5.66f), Point(Eaves - .34f, 5.645f),
                Point(1.27f, 5.645f), Point(1.18f, 5.69f), Point(1.04f, 5.83f),
                Point(.96f, 5.85f), Point(.44f, 5.85f), Point(.36f, 5.89f),
                Point(.31f, 5.97f), Point(.24f, 6.17f)
            };
            Part(materials.downpipe, null).Tube(route, radius, x * .35f);
            for (int f = 1; f <= 5; f++)
            {
                float y = f * 2.5f;
                Part(materials.iron, null).Cylinder(x, y, side * 5.645f, radius + .007f, .044f);
                Box(materials.iron, x, y, side * 5.55f, .046f, .042f, .11f);
            }
        }

        void RoofPipe(float x, float z)
        {
            float y = RoofPoint(x, z).y;
            var part = Part(materials.zinc, null);
            part.Cylinder(x, y, z, .23f, .20f);
            part.Cylinder(x, y + .32f, z, .12f, .58f);
            part.Cylinder(x, y + .613f, z, .19f, .065f);
            SnowCap(x, y + .6455f, z, .37f, .37f, .085f, canopy: true, round: true);
        }

        Geometry Part(Material material, string group)
        {
            var key = (group, material);
            if (!parts.TryGetValue(key, out var geometry)) parts[key] = geometry = new Geometry();
            geometry.endOffset = endOffset;
            return geometry;
        }

        void Box(Material material, float x, float y, float z, float w, float h, float d,
            string group = null, float angle = 0)
        {
            Part(material, group).Box(new Vector3(x, y, z), new Vector3(w, h, d),
                Quaternion.Euler(angle, 0, 0));
        }

        internal static void DestroyPreview(GameObject root)
        {
            if (!root) return;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
                if (!filter.GetComponentInParent<BenchMetalWear>() && filter.sharedMesh &&
                    (filter.sharedMesh.hideFlags & HideFlags.DontSaveInEditor) != 0)
                    Object.DestroyImmediate(filter.sharedMesh);
            Object.DestroyImmediate(root);
        }

        sealed class Geometry
        {
            internal float endOffset;
            internal Vector4 opening;
            bool seal;
            List<Vector4> windowCoords;

            // Hand-applied mastic. The two edges wander independently around a raised ridge.
            internal void Seal(float x, float y, float length, int side, bool vertical, int seed, float scale = 1f)
            {
                seal = true;
                int count = Mathf.CeilToInt(length / .14f);
                float phase = (seed & 1023) + (vertical ? x : y) * 7.3f + side * 19;
                for (int i = 0; i <= count; i++)
                {
                    float t = length * i / count;
                    float along = (vertical ? y : x) + t;
                    float Rough(float shift) => Mathf.PerlinNoise(phase + shift + 1250, along * 6 + 150) - .5f;
                    float drift = Rough(0) * .028f;
                    int start = vertices.Count;
                    for (int k = -1; k <= 1; k++)
                    {
                        float across = scale * (drift + k * (.047f + .043f * Rough(k * 13)));
                        float depth = k == 0 ? scale * (.016f + .013f * Rough(37)) : .002f;
                        if (!vertical) depth += .003f;
                        var point = new Vector3(x + (vertical ? across : t), y + (vertical ? t : across),
                            side * (5.5f + depth));
                        Vertex(point, new Vector3(0, 0, side));
                    }
                    if (i == 0) continue;
                    for (int j = start; j < start + 2; j++)
                    {
                        int a = j - 3, b = j - 2, c = j, d = j + 1;
                        if (vertical == (side > 0)) (b, c) = (c, b);
                        triangles.Add(a); triangles.Add(c); triangles.Add(b);
                        triangles.Add(b); triangles.Add(c); triangles.Add(d);
                    }
                }
            }
            readonly List<Vector3> vertices = new();
            readonly List<Vector3> normals = new();
            readonly List<Vector2> uv = new();
            readonly List<int> triangles = new();

            readonly List<Vector4> snowDepth = new();
            internal int VertexCount => vertices.Count;

            internal void SnowVertex(Vector3 point, float localDepth, float maxDepth, bool pitched, bool canopy, bool sill)
            {
                Vertex(point + Vector3.up * (.002f + (canopy ? localDepth : 0f)), Vector3.up);
                snowDepth.Add(new Vector4(localDepth, maxDepth, pitched ? 1f : 0f, sill ? 2f : canopy ? 1f : 0f));
            }

            readonly List<Vector2> iceGrowth = new();

            internal void Icicle(Vector3 root, float length, float radius, float threshold, float phase, Vector3 lean)
            {
                const int facets = 7;
                Vector3 Ring(int i, float depth, float width)
                {
                    float a = phase + i * (Mathf.PI * 2 / facets);
                    return root + lean * depth + Vector3.down * (length * depth) +
                        new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (radius * width);
                }
                int first = vertices.Count;
                for (int i = 0; i < facets; i++)
                {
                    var a = Ring(i, 0, 1);
                    var b = Ring(i + 1, 0, 1);
                    var c = Ring(i + 1, .35f, .63f);
                    var d = Ring(i, .35f, .63f);
                    Face(a, b, c, d);
                    Face(d, c, root + lean + Vector3.down * length);
                }
                for (int i = first; i < vertices.Count; i++)
                    iceGrowth.Add(new Vector2(threshold, root.y - vertices[i].y));
            }

            internal void SnowCell(int i, int stride)
            {
                int a = i - stride - 1, b = i - stride, c = i - 1;
                if (vertices[a].y + vertices[i].y > vertices[b].y + vertices[c].y)
                    triangles.AddRange(new[] { a, c, i, a, i, b });
                else triangles.AddRange(new[] { a, c, b, b, c, i });
            }

            internal void Box(Vector3 center, Vector3 size, Quaternion rotation)
            {
                var a = rotation * new Vector3(size.x / 2, 0, 0);
                var b = rotation * new Vector3(0, size.y / 2, 0);
                var c = rotation * new Vector3(0, 0, size.z / 2);
                Quad(center + a, b, c); Quad(center - a, b, -c);
                Quad(center + b, c, a); Quad(center - b, c, -a);
                Quad(center + c, a, b); Quad(center - c, a, -b);
            }

            internal void Panel(Vector3 center, Vector3 size, int pattern, float uvOffset = 0f)
            {
                int first = vertices.Count;
                Box(center, size, Quaternion.identity);
                for (int i = first; i < vertices.Count; i++)
                {
                    var local = vertices[i] - center;
                    bool end = size.z > size.x;
                    float across = end ? local.z + size.z / 2 : local.x + size.x / 2;
                    // Eight UV units per pattern. The returns use a separate section of the sheet.
                    uv[i] = new Vector2(pattern * 8f + uvOffset + across + (end ? 3f : 0f), local.y + size.y / 2);
                }
            }

            internal void Tube(Vector3[] route, float radius, float textureOffset)
            {
                const int sides = 16;
                var ring = new Vector3[sides];
                var previous = new Vector3[sides];
                float distance = 0;
                for (int row = 0; row < route.Length; row++)
                {
                    var incoming = row > 0 ? (route[row] - route[row - 1]).normalized : Vector3.zero;
                    var outgoing = row + 1 < route.Length ? (route[row + 1] - route[row]).normalized : Vector3.zero;
                    var axis = (incoming + outgoing).normalized;
                    var across = Vector3.Cross(Vector3.right, axis);
                    for (int i = 0; i < sides; i++)
                    {
                        float a = i * (2 * Mathf.PI / sides);
                        ring[i] = route[row] + radius * (Mathf.Cos(a) * Vector3.right + Mathf.Sin(a) * across);
                    }
                    if (row > 0)
                    {
                        float nextDistance = distance + Vector3.Distance(route[row - 1], route[row]);
                        for (int i = 0; i < sides; i++)
                        {
                            int next = (i + 1) % sides;
                            int first = vertices.Count;
                            Face(previous[i], ring[i], ring[next], previous[next]);
                            float u = textureOffset + i * (2 * Mathf.PI * radius / sides);
                            float uNext = textureOffset + (i + 1) * (2 * Mathf.PI * radius / sides);
                            uv[first] = new Vector2(u, distance - 7);
                            uv[first + 1] = new Vector2(u, nextDistance - 7);
                            uv[first + 2] = new Vector2(uNext, nextDistance - 7);
                            uv[first + 3] = new Vector2(uNext, distance - 7);
                        }
                        distance = nextDistance;
                    }
                    if (row == route.Length - 1)
                    {
                        for (int i = 0; i < sides; i++)
                        {
                            int next = (i + 1) % sides;
                            Vector3 inner = Vector3.Lerp(route[row], ring[i], .92f);
                            Vector3 innerNext = Vector3.Lerp(route[row], ring[next], .92f);
                            Face(ring[i], inner, innerNext, ring[next]);
                            Face(inner, inner - axis * .13f, innerNext - axis * .13f, innerNext);
                        }
                    }
                    (ring, previous) = (previous, ring);
                }
            }

            internal void RoundBar(IList<Vector3> path, float radius)
            {
                const int sides = 10;
                var firstDirection = (path[1] - path[0]).normalized;
                var reference = Mathf.Abs(firstDirection.z) < .9f ? Vector3.forward : Vector3.right;
                var previous = new Vector3[sides];
                var ring = new Vector3[sides];
                for (int row = 0; row < path.Count; row++)
                {
                    var before = row > 0 ? (path[row] - path[row - 1]).normalized : Vector3.zero;
                    var after = row + 1 < path.Count ? (path[row + 1] - path[row]).normalized : Vector3.zero;
                    var axis = (before + after).normalized;
                    var radial = Vector3.ProjectOnPlane(reference, axis).normalized;
                    var across = Vector3.Cross(axis, radial);
                    for (int i = 0; i < sides; i++)
                    {
                        float a = 2 * Mathf.PI * i / sides;
                        ring[i] = path[row] + radius * (radial * Mathf.Cos(a) + across * Mathf.Sin(a));
                    }
                    for (int i = 0; i < sides; i++)
                    {
                        int j = (i + 1) % sides;
                        if (row == 0) Face(path[row], ring[j], ring[i]);
                        else Face(previous[i], previous[j], ring[j], ring[i]);
                        if (row == path.Count - 1) Face(path[row], ring[i], ring[j]);
                    }
                    (previous, ring) = (ring, previous);
                }
            }

            internal void Cylinder(float x, float y, float z, float radius, float height)
            {
                var bottom = new Vector3(x, y - height * .5f, z);
                var top = new Vector3(x, y + height * .5f, z);
                const int sides = 12;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides, b = (i + 1) * Mathf.PI * 2 / sides;
                    var u = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
                    var v = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)) * radius;
                    Face(bottom + u, top + u, top + v, bottom + v);
                    Face(top + u, top, top + v);
                    Face(bottom + v, bottom, bottom + u);
                }
            }

            internal void Quad(Vector3 center, Vector3 u, Vector3 v)
            {
                Face(center - u - v, center + u - v, center + u + v, center - u + v);
            }

            internal void FeltStrip(Vector3 center, Vector3 run, float halfWidth, float phase)
            {
                int first = VertexCount;
                Quad(center, run, Vector3.right * halfWidth);
                // Offset each roll and sample on a bias so the same stain never lines up across rolls.
                for (int i = first; i < VertexCount; i++)
                {
                    var p = uv[i];
                    uv[i] = new Vector2(p.x * .82f + phase * 14, p.y + p.x * .13f + phase * 8);
                }
            }

            internal void TopSurface(Bounds slab, Bounds footprint)
            {
                int first = VertexCount;
                Quad(slab.center + Vector3.up * slab.extents.y,
                    Vector3.forward * slab.extents.z, Vector3.right * slab.extents.x);
                // Project the whole footprint once, preserving the scale across adjacent slabs.
                Vector2 center = new(footprint.center.x, footprint.center.z);
                float span = Mathf.Max(footprint.size.x, footprint.size.z);
                for (int i = first; i < VertexCount; i++)
                    uv[i] = (uv[i] - center) / span + Vector2.one * .5f;
            }

            internal void Decal(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int side)
            {
                int i = vertices.Count;
                var normal = Vector3.Cross(b - a, d - a).normalized * side;
                Vertex(a, normal); Vertex(b, normal); Vertex(c, normal); Vertex(d, normal);
                uv[i] = Vector2.zero;
                uv[i + 1] = Vector2.right;
                uv[i + 2] = Vector2.one;
                uv[i + 3] = Vector2.up;
                if (side > 0) triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                else triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            }

            internal void Face(Vector3 a, Vector3 b, Vector3 c, Vector3? d = null)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized;
                int i = vertices.Count;
                Vertex(a, normal); Vertex(b, normal); Vertex(c, normal);
                triangles.Add(i); triangles.Add(i + 1); triangles.Add(i + 2);
                if (!d.HasValue) return;
                Vertex(d.Value, normal);
                triangles.Add(i); triangles.Add(i + 2); triangles.Add(i + 3);
            }

            void Vertex(Vector3 point, Vector3 normal)
            {
                if (opening.z > 0 || windowCoords != null)
                {
                    windowCoords ??= new List<Vector4>();
                    windowCoords.Add(new Vector4(point.x - opening.x, point.y - opening.y, opening.z, opening.w));
                }
                if (endOffset != 0)
                {
                    point = new Vector3(point.z + endOffset, point.y, -point.x);
                    normal = new Vector3(normal.z, normal.y, -normal.x);
                }
                vertices.Add(point);
                normals.Add(normal);
                uv.Add(Mathf.Abs(normal.y) > .6f ? new Vector2(point.x, point.z)
                    : Mathf.Abs(normal.x) > .6f ? new Vector2(point.z, point.y)
                    : new Vector2(point.x, point.y));
            }

            internal int AppendInterior(Geometry source)
            {
                int offset = vertices.Count;
                vertices.AddRange(source.vertices);
                normals.AddRange(source.normals);
                uv.AddRange(source.uv);
                foreach (int i in source.triangles) triangles.Add(offset + i);
                return source.triangles.Count;
            }

            internal Bounds LocalBounds()
            {
                var bounds = new Bounds(vertices[0], Vector3.zero);
                foreach (var vertex in vertices) bounds.Encapsulate(vertex);
                return bounds;
            }

            internal Mesh ToMesh(string name, out Vector3 center, Vector3? sharedCenter = null)
            {
                var format = sharedCenter.HasValue && vertices.Count <= ushort.MaxValue
                    ? IndexFormat.UInt16 : IndexFormat.UInt32;
                var mesh = new Mesh { name = name, indexFormat = format };
                center = sharedCenter ?? LocalBounds().center;
                for (int i = 0; i < vertices.Count; i++) vertices[i] -= center;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0);
                if (windowCoords != null) mesh.SetUVs(2, windowCoords);
                if (iceGrowth.Count > 0) mesh.SetUVs(1, iceGrowth);
                if (snowDepth.Count > 0)
                {
                    mesh.SetUVs(1, snowDepth);
                    mesh.RecalculateNormals();
                    var displacedBounds = mesh.bounds;
                    displacedBounds.Expand(new Vector3(0, .6f, 0));
                    mesh.bounds = displacedBounds;
                }
                if (seal) mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                return mesh;
            }
        }
    }
}
