using UnityEngine;

namespace Driving
{
    public sealed class PlaygroundPopulation : MonoBehaviour
    {
        static int? selectedCount;
        static int brakingPercent = 100;
        static int traceCentimetres = 35;
        const int DefaultFriction = 65;
        static int frictionPercent = DefaultFriction;
        PhysicsMaterial bodyMaterial;
        PhysicsMaterial bumperMaterial;
        internal PhysicsMaterial BumperMaterial
        {
            get
            {
                if (!bumperMaterial)
                {
                    bumperMaterial = new PhysicsMaterial("Playground bumper contact") { frictionCombine = PhysicsMaterialCombine.Minimum };
                    SetFriction(frictionPercent);
                }
                return bumperMaterial;
            }
        }

        internal PhysicsMaterial BodyMaterial
        {
            get
            {
                if (!bodyMaterial)
                {
                    bodyMaterial = new PhysicsMaterial("Playground pedestrian");
                    SetFriction(frictionPercent);
                }
                return bodyMaterial;
            }
        }

        internal void SetFriction(int percent)
        {
            frictionPercent = Mathf.Clamp(percent, 0, 100);
            float friction = frictionPercent / 100f;
            if (bumperMaterial)
                bumperMaterial.staticFriction = bumperMaterial.dynamicFriction = .06f * friction;
            if (!bodyMaterial) return;
            bodyMaterial.staticFriction = friction;
            bodyMaterial.dynamicFriction = friction;
            // The track and chassis use Unity's default 0.6 friction.
            bodyMaterial.frictionCombine = friction <= .6f ? PhysicsMaterialCombine.Minimum : PhysicsMaterialCombine.Maximum;
        }

        void OnDestroy()
        {
            if (Application.isPlaying) { Destroy(bodyMaterial); Destroy(bumperMaterial); }
            else { DestroyImmediate(bodyMaterial); DestroyImmediate(bumperMaterial); }
        }

        internal float BrakingScale => brakingPercent / 100f;
        internal float TraceMetres => traceCentimetres / 100f;

        const int MaxPedestrians = 200;
        readonly WalkingPlayer[] pedestrians = new WalkingPlayer[MaxPedestrians];
        readonly Pose[] starts = new Pose[MaxPedestrians];
        [SerializeField] Material originalBodyMaterial;
        [SerializeField] Material clothingMaterial;
        MaterialPropertyBlock clothingColors;
        static readonly int Jacket = Shader.PropertyToID("_Jacket");
        static readonly int Trousers = Shader.PropertyToID("_Trousers");
        static readonly Color32[] JacketPalette =
        {
            new(175, 107, 74, 255), new(70, 119, 168, 255), new(119, 147, 82, 255),
            new(171, 87, 104, 255), new(75, 148, 149, 255), new(184, 149, 96, 255),
            new(131, 97, 148, 255), new(98, 106, 122, 255)
        };
        static readonly Color32[] TrouserPalette =
        {
            new(74, 91, 108, 255), new(102, 98, 85, 255), new(75, 92, 78, 255),
            new(104, 84, 72, 255), new(88, 95, 107, 255)
        };
        WalkingPlayer template;
        int placedCount;
        int activeCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void BeginSession()
        {
            selectedCount = null;
            brakingPercent = 100;
            traceCentimetres = 35;
            frictionPercent = DefaultFriction;
        }

        void Awake()
        {
            clothingColors = new MaterialPropertyBlock();
            var placed = GetComponentsInChildren<WalkingPlayer>(true);
            placedCount = placed.Length;
            System.Array.Copy(placed, pedestrians, placedCount);
            for (int i = 0; i < placedCount; i++)
            {
                var t = pedestrians[i].transform;
                starts[i] = new Pose(t.position, t.rotation);
            }
            // Capture the original rig before any pedestrian can walk or fall.
            template = Instantiate(placed[0], transform);
            template.name = "Pedestrian template";
            template.gameObject.SetActive(false);
            for (int i = 0; i < placedCount; i++) Dress(pedestrians[i], i);
            activeCount = placedCount;
            SetCount(selectedCount ?? activeCount);
        }

        internal void SetCount(int count)
        {
            count = Mathf.Clamp(count, 0, MaxPedestrians);
            for (int i = count; i < activeCount; i++)
                pedestrians[i].gameObject.SetActive(false);

            for (int i = activeCount; i < count; i++)
            {
                if (!pedestrians[i]) CreatePedestrian(i);
                var pedestrian = pedestrians[i];
                pedestrian.transform.SetPositionAndRotation(starts[i].position, starts[i].rotation);
                pedestrian.gameObject.SetActive(true);
                pedestrian.SetWalking(true, starts[i].position);
            }
            activeCount = count;
            selectedCount = count;
        }

        void CreatePedestrian(int index)
        {
            // Visit the 180 grid slots in a dispersed order as the slider increases.
            int slot = ((index - placedCount) * 71) % 180;
            var localPosition = new Vector3((slot % 9 - 4) * 4f, .055f, -33f + slot / 9 * 4f);
            float direction = slot % 2 == 0 ? 1f : -1f;
            starts[index] = new Pose(transform.TransformPoint(localPosition),
                transform.rotation * Quaternion.Euler(0f, direction * 90f, 0f));
            var pedestrian = Instantiate(template, transform);
            pedestrian.name = $"Пешеход {index + 1:00}";
            pedestrian.patrolOffset = new Vector2(direction * 2.5f, 0f);
            Dress(pedestrian, index);
            pedestrians[index] = pedestrian;
        }

        void Dress(WalkingPlayer pedestrian, int index)
        {
            if (!originalBodyMaterial || !clothingMaterial) return;
            Color baseColor = JacketPalette[index % JacketPalette.Length];
            float shade = Mathf.Repeat(.47f + (index / JacketPalette.Length) * .618034f, 1f);
            Color jacket = Color.Lerp(baseColor, new Color(.66f, .65f, .62f), shade * .25f);
            Color trousers = TrouserPalette[index % TrouserPalette.Length];
            foreach (var renderer in pedestrian.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                int slot = System.Array.IndexOf(materials, originalBodyMaterial);
                if (slot < 0) slot = System.Array.IndexOf(materials, CharacterMeshes.ForDetail(originalBodyMaterial));
                if (slot < 0) continue;
                materials[slot] = materials[slot] != originalBodyMaterial
                    ? CharacterMeshes.ForDetail(clothingMaterial) : clothingMaterial;
                renderer.sharedMaterials = materials;
                renderer.GetPropertyBlock(clothingColors, slot);
                clothingColors.SetColor(Jacket, jacket);
                clothingColors.SetColor(Trousers, trousers);
                renderer.SetPropertyBlock(clothingColors, slot);
            }
        }

        static Rect PanelRect(out float scale)
        {
            const float width = 320f;
            const float height = 197f;
            scale = Mathf.Min(1.5f, Screen.width / (width + 24f));
            scale = Mathf.Min(scale, Mathf.Max(1f, Screen.height - 100f) / (height + 16f));
            return new Rect((Screen.width / scale - width) * .5f, Screen.height / scale - height - 16f, width, height);
        }

        internal bool PointerOverPanel(Vector2 pixel) => PanelRect(out var scale).Contains(pixel / scale);

        void OnGUI()
        {
            if (!SceneModeSwitch.InterfaceVisible) return;
            using var flatButtons = FlatButtons.Use();
            var panel = PanelRect(out var scale);
            var previousMatrix = GUI.matrix;
            GUI.matrix = previousMatrix * Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUI.Box(panel, GUIContent.none);
            int count = Slider(panel, 4, $"Пешеходы на полигоне   {activeCount} / {MaxPedestrians}", activeCount, MaxPedestrians);
            if (count != activeCount) SetCount(count);
            brakingPercent = Slider(panel, 51, $"Торможение при ударе   {brakingPercent}%", brakingPercent, 300);
            traceCentimetres = Slider(panel, 98, $"Макс. длина следа   {traceCentimetres} см", traceCentimetres, 200);
            int friction = Slider(panel, 145, $"Трение тела   {frictionPercent}%", frictionPercent, 100);
            if (friction != frictionPercent) SetFriction(friction);
            GUI.matrix = previousMatrix;
        }

        static int Slider(Rect panel, float top, string label, int value, int max)
        {
            GUI.Label(new Rect(panel.x + 12, panel.y + top, panel.width - 24, 22), label);
            return Mathf.RoundToInt(GUI.HorizontalSlider(
                new Rect(panel.x + 12, panel.y + top + 24, panel.width - 24, 20), value, 0, max));
        }
    }
}
