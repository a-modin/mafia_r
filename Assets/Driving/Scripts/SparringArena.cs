using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [DefaultExecutionOrder(100)]
    public sealed class SparringArena : MonoBehaviour
    {
        public GameObject heroPrefab;
        public RuntimeAnimatorController heroController;
        WalkingPlayer hero;
        [SerializeField] BoxingOpponent gopnikPrefab;
        BoxingOpponent opponent;
        Camera view, mirror;
        const float DefaultDistance = 10.3f;
        float cameraDistance = DefaultDistance, targetDistance = DefaultDistance;
        Renderer floorRenderer;
        bool whiteFloor;
        RenderTexture reflection;
        SceneModeSwitch modes;
        Texture2D dot;
        readonly List<Material> materials = new();
        internal enum Scheme { Fixed, Drag, Auto, Movement }
        static readonly string[] Labels = { "1   Фикс.", "2   Колесо", "3   Авто", "4   Шаг" };
        static readonly string[] Tips = {
            "Камера фиксирована. Удар по курсору.",
            "Зажми колесо для обзора. Вблизи — помощь с прицелом.",
            "До стойки — обзор. Первый удар по взгляду, затем по точке.",
            "Мышь — обзор. Стрелки или WASD задают направление удара."
        };
        Scheme scheme = Scheme.Drag;
        bool menu, dragging, aiming, captured;
        Vector2 aimPixel;
        bool Relative => scheme == Scheme.Auto || scheme == Scheme.Movement;
        bool Suspended => menu || SceneModeSwitch.IsPaused || !Application.isFocused ||
            Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        static Rect Panel => new Rect((Screen.width - Mathf.Min(620, Screen.width - 16)) / 2f,
            Screen.height - 96, Mathf.Min(620, Screen.width - 16), 88);
        bool OverUI
        {
            get
            {
                var pixel = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                return (modes && modes.PointerOverControls(pixel)) ||
                    (SceneModeSwitch.InterfaceVisible && Panel.Contains(pixel));
            }
        }

        void Capture(bool value)
        {
            if (captured == value && (!value || Cursor.lockState == CursorLockMode.Locked)) return;
            captured = value;
            Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !value;
        }

        internal void Select(Scheme next)
        {
            if (next == scheme) return;
            scheme = next;
            menu = dragging = aiming = false;
            Capture(false);
        }

        internal bool ReadControls()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) menu = !menu;
            for (int i = 0; i < Labels.Length; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) Select((Scheme)i);
            if (Suspended)
            {
                dragging = false;
                Capture(false);
                return false;
            }
            if (scheme == Scheme.Drag && Input.GetMouseButtonDown(2) && !OverUI) dragging = true;
            if (!Input.GetMouseButton(2)) dragging = false;
            bool wasCaptured = captured && Cursor.lockState == CursorLockMode.Locked;
            Capture(Relative || dragging);
            if (!captured) return view.pixelRect.Contains(Input.mousePosition) && !OverUI;
            if (wasCaptured)
                Look(new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")));
            return !dragging;
        }

        internal void Look(Vector2 delta)
        {
            if (!Relative && !dragging) return;
            if (scheme == Scheme.Auto && hero.InGuard)
            {
                if (aiming)
                {
                    aimPixel += delta * 10f;
                    aimPixel.x = Mathf.Clamp(aimPixel.x, 6, Screen.width - 6);
                    aimPixel.y = Mathf.Clamp(aimPixel.y, 6, Screen.height - 6);
                }
            }
            else
            {
                view.transform.Rotate(Vector3.up, delta.x * 3f, Space.World);
                Follow();
            }
        }

        internal void ApplyAim(Vector2 movement)
        {
            if (!hero.InGuard) { aiming = false; return; }
            if (scheme == Scheme.Auto && !aiming)
            {
                aimPixel = view.WorldToScreenPoint(hero.transform.position + Vector3.up + hero.transform.forward * 1.6f);
                aiming = true;
            }
            // Keep the cursor live, but do not steer the character while guarding a hit.
            if (hero.Blocking) return;
            if (scheme == Scheme.Movement)
            {
                if (movement.sqrMagnitude > .01f)
                    hero.transform.rotation = Quaternion.Euler(0, view.transform.eulerAngles.y, 0) *
                        Quaternion.LookRotation(new Vector3(movement.x, 0, movement.y));
                return;
            }
            FacePointer(hero.transform, scheme == Scheme.Auto ? aimPixel : (Vector2)Input.mousePosition);
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.F3)) ToggleFloor();
            if (Input.GetKeyDown(KeyCode.F4)) ToggleOpponent();
        }

        internal void ToggleFloor()
        {
            whiteFloor = !whiteFloor;
            floorRenderer.sharedMaterial.SetFloat("_WhiteFloor", whiteFloor ? 1f : 0f);
        }

        internal void ToggleOpponent()
        {
            if (!opponent)
            {
                opponent = BoxingOpponent.SpawnInArena(hero, gopnikPrefab);
                return;
            }
            opponent.gameObject.SetActive(false);
            Destroy(opponent.gameObject);
            opponent = null;
        }

        void Start()
        {
            modes = FindFirstObjectByType<SceneModeSwitch>();
            var floor = new Material(Resources.Load<Shader>("SparringFloor"));
            var trim = new Material(Shader.Find("Standard")) { color = new Color(.075f, .085f, .095f) };
            materials.Add(floor);
            materials.Add(trim);
            float side = 18f * Mathf.Sqrt(20f);
            floorRenderer = Box("Пол", Vector3.down * .1f, new Vector3(side,.2f,side), floor).GetComponent<Renderer>();
            for (int i = 0; i < 4; i++)
            {
                var turn = Quaternion.Euler(0, i * 90, 0);
                Box("Борт", turn * Vector3.forward * (side * .5f - .1f), new Vector3(side,.6f,.2f), trim).rotation = turn;
            }

            var light = Child("Свет").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(55,-35,0);
            light.intensity = 1.15f;
            light.shadows = LightShadows.Soft;
            view = Child("Камера").AddComponent<Camera>();
            view.tag = "MainCamera";
            view.gameObject.AddComponent<AudioListener>();
            view.orthographic = false;
            view.fieldOfView = 48f;
            view.transform.rotation = Quaternion.Euler(55,0,0);
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = trim.color;
            mirror = Child("Отражение пола").AddComponent<Camera>();
            mirror.enabled = false;
            mirror.clearFlags = CameraClearFlags.SolidColor;
            mirror.backgroundColor = Color.clear;
            mirror.allowHDR = false;
            mirror.useOcclusionCulling = false;

            hero = Child("Игрок").AddComponent<WalkingPlayer>();
            hero.Arena = this;
            hero.walkSpeed = 1.1f;
            hero.runSpeed = 5f;
            hero.controller = hero.GetComponent<CharacterController>();
            hero.controller.height = 1.8f;
            hero.controller.radius = .32f;
            hero.controller.center = Vector3.up * .9f;
            hero.controller.minMoveDistance = 0;
            hero.visual = Instantiate(heroPrefab, hero.transform, false).transform;
            hero.visual.localScale = Vector3.one * 1.8f;
            hero.animator = hero.visual.GetComponent<Animator>();
            hero.animator.runtimeAnimatorController = heroController;
            hero.animator.applyRootMotion = false;
            hero.SetWalking(true, Vector3.up * .02f);
            Follow();
            dot = new Texture2D(32,32,TextureFormat.RGBA32,false);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float r = new Vector2(x-15.5f,y-15.5f).magnitude;
                    dot.SetPixel(x,y,r < 10 ? Color.white : r < 15 ? Color.black : Color.clear);
                }
            dot.Apply();
        }

        GameObject Child(string label)
        {
            var obj = new GameObject(label);
            obj.transform.SetParent(transform,false);
            return obj;
        }

        Transform Box(string label, Vector3 position, Vector3 size, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = label;
            obj.transform.SetParent(transform,false);
            obj.transform.position = position;
            obj.transform.localScale = size;
            var mesh = obj.GetComponent<Renderer>();
            mesh.sharedMaterial = material;
            return obj.transform;
        }

        internal void Zoom(float scroll, float dt)
        {
            targetDistance = Mathf.Clamp(targetDistance * Mathf.Pow(.9f, scroll), 5.5f, 19f);
            cameraDistance = Mathf.Lerp(cameraDistance, targetDistance, 1f - Mathf.Exp(-15f * dt));
            Follow();
        }

        void Follow() => view.transform.position = hero.transform.position + Vector3.up - view.transform.forward * cameraDistance;

        internal void FacePointer(Transform actor, Vector2 pixel)
        {
            var pivot = actor.position + Vector3.up;
            var direction = Aim(view, pivot, pixel, actor.rotation);
            if (scheme == Scheme.Drag && opponent && opponent.CanSpar &&
                (pixel - (Vector2)view.WorldToScreenPoint(pivot)).sqrMagnitude >= 16f)
            {
                var offset = opponent.transform.position - actor.position;
                offset.y = 0f;
                direction = Assist(direction, offset);
            }
            actor.rotation = direction;
        }

        internal static Quaternion Assist(Quaternion cursor, Vector3 offset)
        {
            float range = offset.magnitude;
            if (range < .001f || range >= 3f) return cursor;
            var target = Quaternion.LookRotation(offset);
            float angle = Quaternion.Angle(cursor, target);
            // Always measure from the raw pointer so the correction cannot accumulate into a lock.
            float alignment = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(35f, 60f, angle));
            float proximity = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.6f, 3f, range));
            return Quaternion.Slerp(cursor, target, .88f * alignment * proximity);
        }

        internal static Quaternion Aim(Camera camera, Vector3 pivot, Vector2 pixel, Quaternion previous)
        {
            if ((pixel - (Vector2)camera.WorldToScreenPoint(pivot)).sqrMagnitude < 16f) return previous;
            var ray = camera.ScreenPointToRay(pixel);
            if (!new Plane(Vector3.up, pivot).Raycast(ray, out float distance)) return previous;
            return Quaternion.LookRotation(Vector3.ProjectOnPlane(ray.GetPoint(distance) - pivot, Vector3.up));
        }

        void ReflectArena()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            int width = Mathf.Clamp(view.pixelWidth / 2, 512, 1024);
            int height = Mathf.Max(1, Mathf.RoundToInt(width / view.aspect));
            if (!reflection || reflection.width != width || reflection.height != height)
            {
                if (reflection) Destroy(reflection);
                reflection = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32)
                {
                    wrapMode = TextureWrapMode.Clamp, name = "Sparring floor reflection",
                    useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear
                };
                mirror.targetTexture = reflection;
                floorRenderer.sharedMaterial.SetTexture("_Reflection", reflection);
            }
            var eye = view.transform;
            mirror.projectionMatrix = view.projectionMatrix;
            mirror.transform.SetPositionAndRotation(Vector3.Reflect(eye.position, Vector3.up),
                Quaternion.LookRotation(Vector3.Reflect(eye.forward, Vector3.up), Vector3.Reflect(eye.up, Vector3.up)));
            // The mirrored camera reverses the horizontal axis. The shader flips it back.
            floorRenderer.forceRenderingOff = true;
            try { mirror.Render(); }
            finally { floorRenderer.forceRenderingOff = false; }
        }

        void LateUpdate()
        {
            bool canZoom = !Suspended && (captured || (view.pixelRect.Contains(Input.mousePosition) && !OverUI));
            Zoom(canZoom ? Input.mouseScrollDelta.y : 0f, Time.deltaTime);
            ReflectArena();
            if (Suspended) Capture(false);
            if (!hero.InGuard) aiming = false;
            Cursor.visible = !captured && (Suspended || OverUI || !view.pixelRect.Contains(Input.mousePosition));
        }

        void OnGUI()
        {
            if (SceneModeSwitch.InterfaceVisible)
            {
                var panel = Panel;
                GUI.Box(panel, GUIContent.none);
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && !captured;
                float buttonWidth = Mathf.Min(178, panel.width * .32f);
                int next = GUI.Toolbar(new Rect(panel.x + 6, panel.y + 5, panel.width - buttonWidth - 18, 26), (int)scheme, Labels);
                if (GUI.Button(new Rect(panel.xMax - buttonWidth - 6, panel.y + 5, buttonWidth, 26),
                    opponent ? "Убрать гопника · F4" : "Вызвать гопника · F4"))
                    ToggleOpponent();
                if (GUI.Button(new Rect(panel.xMax - buttonWidth - 6, panel.y + 34, buttonWidth, 23),
                    whiteFloor ? "Тёмный пол · F3" : "Белый пол · F3"))
                    ToggleFloor();
                GUI.enabled = enabled;
                if (next != (int)scheme) Select((Scheme)next);
                GUI.Label(new Rect(panel.x + 10, panel.y + 34, panel.width - buttonWidth - 20, 23),
                    menu ? "Esc — вернуться к управлению" : Tips[(int)scheme]);
                GUI.Label(new Rect(panel.x + 10, panel.y + 57, panel.width - 20, 23),
                    "ЛКМ — удар  ·  ПКМ — блок  ·  Q — нога  ·  Пробел — рывок  ·  Колесо — зум  ·  Alt — меню");
            }
            if (!dot || Suspended || dragging || scheme == Scheme.Movement ||
                (Relative ? !aiming : OverUI)) return;
            var pixel = Relative ? aimPixel : (Vector2)Input.mousePosition;
            GUI.depth = -100;
            GUI.DrawTexture(new Rect(pixel.x - 6, Screen.height - pixel.y - 6,12,12), dot);
        }

        void OnDisable()
        {
            Capture(false);
            Cursor.visible = true;
            dragging = false;
        }

        void OnDestroy()
        {
            foreach (var material in materials) Destroy(material);
            if (dot) Destroy(dot);
            if (reflection) Destroy(reflection);
        }
    }
}
