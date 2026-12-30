using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    // Throwaway comparison arena. Deliberately independent of the driving scene.
    public sealed class CombatSandbox : MonoBehaviour
    {
        public enum CombatMode { Tactical, Balanced, Action }
        public CombatMode mode = CombatMode.Balanced;
        public bool coverEnabled = true;
        public GameObject heroPrefab;
        public RuntimeAnimatorController heroController;
        WalkingPlayer walker;
        float recoil;
        static readonly Vector3 Grip=new(0,1.22f,.54f);
        public struct Tuning
        {
            public float speed, sprint, damage, enemyInterval, enemySpread;
            public Tuning(float speed, float sprint, float damage, float interval, float spread)
            { this.speed=speed; this.sprint=sprint; this.damage=damage; enemyInterval=interval; enemySpread=spread; }
        }
        public static Tuning Settings(CombatMode value)
        {
            switch(value)
            {
                case CombatMode.Tactical: return new Tuning(3.8f,6f,34f,1.15f,5f);
                case CombatMode.Action: return new Tuning(6f,8.5f,10f,.65f,10f);
                default: return new Tuning(4.8f,7f,20f,.9f,7f);
            }
        }
        sealed class Enemy
        {
            public GameObject body;
            public float health=100, nextShot, alertAt;
            public Vector3 start;
            public bool flanker;
        }
        sealed class Trace
        {
            public LineRenderer line;
            public float expires;
        }
        sealed class Round
        {
            public LineRenderer trail;
            public Vector3 position,velocity;
            public bool friendly;
            public float remaining=50;
        }
        readonly List<Round> rounds=new();
        readonly List<Enemy> enemies=new();
        readonly List<GameObject> covers=new();
        readonly List<Trace> traces=new();
        readonly List<Material> materials=new();
        Transform world, player, gun;
        CharacterController controller;
        Camera view;
        AudioSource audioSource;
        AudioClip shotSound;
        LineRenderer aimLine;
        Material traceMaterial;
        Vector3 aimPoint, lastMouse;
        bool stickAim, overUI;
        float health=100, nextShot, reloadUntil, elapsed, damageFlash;
        int ammo=12, shots, hits;
        bool down, blocked, showPanel=true;
        float hitMarkerUntil;
        internal int AliveEnemies => enemies.FindAll(e=>e.health>0).Count;
        internal float PlayerHealth => health;
        GUIStyle title, text;
        Rect panel;
        Tuning Current => Settings(mode);
        static readonly Vector3 Spawn=new(0,.05f,-11);
        static readonly string[] ModeNames={"1 · Тактика", "2 · Баланс", "3 · Экшен"};

        void Start()
        {
            Cursor.lockState=CursorLockMode.None;
            Cursor.visible=true;
            world=new GameObject("Combat comparison arena").transform;
            world.SetParent(transform,false);
            Box("Асфальт",new Vector3(0,-.3f,0),new Vector3(36,.6f,38),new Color(.23f,.27f,.3f));
            Box("North wall",new Vector3(0,1.5f,19),new Vector3(36,3,1),Color.gray);
            Box("South wall",new Vector3(0,1.5f,-19),new Vector3(36,3,1),Color.gray);
            Box("West wall",new Vector3(-18,1.5f,0),new Vector3(1,3,38),Color.gray);
            Box("East wall",new Vector3(18,1.5f,0),new Vector3(1,3,38),Color.gray);
            Cover("Укрытие у старта",new Vector3(-2,1,-6),new Vector3(5,2,1.3f));
            Cover("Центральный блок",new Vector3(3,1,0),new Vector3(1.5f,2,5));
            Cover("Левый блок",new Vector3(-8,1,3),new Vector3(4,2,1.5f));
            Cover("Дальний блок",new Vector3(5,1,9),new Vector3(5,2,1.5f));
            player=new GameObject("Игрок").transform;
            player.SetParent(world,false); player.position=Spawn;
            controller=player.gameObject.AddComponent<CharacterController>();
            controller.minMoveDistance=0;
            controller.height=1.8f; controller.radius=.35f; controller.center=Vector3.up*.9f;
            walker=player.gameObject.AddComponent<WalkingPlayer>();
            walker.enabled=false; // The arena supplies movement and aim independently.
            walker.controller=controller;
            walker.visual=Instantiate(heroPrefab,player,false).transform;
            walker.visual.localScale=Vector3.one*1.8f;
            walker.animator=walker.visual.GetComponent<Animator>();
            walker.animator.runtimeAnimatorController=heroController;
            walker.animator.applyRootMotion=false;
            walker.animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            gun=Box("Оружие",Vector3.zero,new Vector3(.09f,.11f,.38f),new Color(.12f,.13f,.15f),false).transform;
            gun.SetParent(player,false);
            gun.localPosition=Grip;
            traceMaterial=MakeMaterial(Color.white,true);
            aimLine=NewLine("Линия прицеливания",.035f);
            view=new GameObject("Combat camera").AddComponent<Camera>();
            view.transform.SetParent(world,false); view.tag="MainCamera";
            view.transform.position=Spawn+new Vector3(0,22,-18);
            view.transform.rotation=Quaternion.Euler(50,0,0);
            view.orthographic=true; view.orthographicSize=10;
            view.gameObject.AddComponent<AudioListener>();
            audioSource=gameObject.AddComponent<AudioSource>();
            GameAudio.Route(audioSource, SoundGroup.Combat);
            shotSound=CreateShotSound();
            view.backgroundColor=new Color(.12f,.16f,.21f); view.clearFlags=CameraClearFlags.SolidColor;
            var light=new GameObject("Arena light").AddComponent<Light>();
            light.transform.SetParent(world,false); light.type=LightType.Directional; light.intensity=1.3f;
            light.transform.rotation=Quaternion.Euler(55,-30,0);
            AddEnemy(new Vector3(-9,.05f,11),false);
            AddEnemy(new Vector3(1,.05f,14),false);
            AddEnemy(new Vector3(9,.05f,-3),true);
            ResetRound();
        }
        Material MakeMaterial(Color color,bool unlit=false)
        {
            var shader=Shader.Find(unlit?"Sprites/Default":"Universal Render Pipeline/Lit");
            if(!shader) shader=Shader.Find(unlit?"Unlit/Color":"Standard");
            var material=new Material(shader); material.color=color; materials.Add(material); return material;
        }
        GameObject Primitive(string label,PrimitiveType type,Vector3 position,Vector3 scale,Color color,bool collision=true)
        {
            var obj=GameObject.CreatePrimitive(type); obj.name=label; obj.transform.SetParent(world,false);
            obj.transform.localPosition=position; obj.transform.localScale=scale;
            obj.GetComponent<Renderer>().sharedMaterial=MakeMaterial(color);
            if(!collision) { var collider=obj.GetComponent<Collider>(); collider.enabled=false; Destroy(collider); }
            return obj;
        }
        GameObject Box(string label,Vector3 pos,Vector3 scale,Color color,bool collision=true) => Primitive(label,PrimitiveType.Cube,pos,scale,color,collision);
        void Cover(string label,Vector3 pos,Vector3 scale) => covers.Add(Box(label,pos,scale,new Color(.55f,.48f,.34f)));
        void AddEnemy(Vector3 position,bool flanker)
        {
            var obj=Primitive(flanker?"Враг: обход справа":"Враг",PrimitiveType.Capsule,position+Vector3.up*.9f,new Vector3(.7f,.9f,.7f),flanker?new Color(1,.6f,.2f):new Color(.8f,.22f,.22f));
            enemies.Add(new Enemy { body=obj,start=obj.transform.position,flanker=flanker });
        }
        public void ResetRound()
        {
            if(!controller) return;
            gun.gameObject.SetActive(true);
            player.rotation=Quaternion.identity;
            walker.SetWalking(true,Spawn);
            recoil=0;
            gun.localPosition=Grip;
            FollowHero();
            lastMouse=DesktopInput.Position;
            stickAim=GamepadControls.Connected;
            hitMarkerUntil=0;
            aimLine.enabled=false;
            health=100; ammo=12; reloadUntil=nextShot=0; down=false; elapsed=0; damageFlash=0; shots=hits=0;
            foreach(var enemy in enemies)
            {
                enemy.health=100; enemy.body.SetActive(true); enemy.body.transform.position=enemy.start;
                enemy.nextShot=1.5f; enemy.alertAt=1.5f;
            }
            foreach(var cover in covers) cover.SetActive(coverEnabled);
            foreach(var trace in traces) if(trace.line) { trace.line.enabled=false; Destroy(trace.line.gameObject); }
            traces.Clear();
            foreach(var round in rounds) { round.trail.enabled=false; Destroy(round.trail.gameObject); }
            rounds.Clear();
            Physics.SyncTransforms();
            controller.Move(Vector3.down*.2f);
        }
        void Update()
        {
            if(SceneModeSwitch.IsPaused) return;
            if(!view || !controller) return;
            panel=showPanel?new Rect(12,112,Mathf.Min(500,Screen.width-24),254):new Rect(12,112,190,28);
            if(DesktopInput.Pressed(Key.Tab)) showPanel=!showPanel;
            if(DesktopInput.Pressed(Key.Digit1)) SetMode(CombatMode.Tactical);
            if(DesktopInput.Pressed(Key.Digit2)) SetMode(CombatMode.Balanced);
            if(DesktopInput.Pressed(Key.Digit3)) SetMode(CombatMode.Action);
            if(DesktopInput.Pressed(Key.C)) ToggleCover();
            var pad=GamepadControls.Current;
            if(DesktopInput.Pressed(Key.Enter) || ((down || Won) && pad.RestartPressed)) ResetRound();
            for(int i=traces.Count-1;i>=0;i--) if(Time.time>=traces[i].expires)
            { Destroy(traces[i].line.gameObject); traces.RemoveAt(i); }
            AdvanceRounds(Time.deltaTime);
            if(down || Won)
            {
                if (!down) walker.MoveWithStick(Vector2.zero,Quaternion.identity,Time.deltaTime);
                aimLine.enabled=false;
                return;
            }
            elapsed+=Time.deltaTime;
            if(reloadUntil>0 && elapsed>=reloadUntil) { ammo=12; reloadUntil=0; }
            if((DesktopInput.Pressed(Key.R) || pad.ReloadPressed) && ammo<12 && reloadUntil==0)
                reloadUntil=elapsed+1.4f;

            var mouse=DesktopInput.Position;
            var pointer=new Vector2(mouse.x,Screen.height-mouse.y);
            overUI=SceneModeSwitch.InterfaceVisible && (pointer.y<106 || panel.Contains(pointer));
            if(!GamepadControls.Connected || mouse!=lastMouse || DesktopInput.LeftHeld || DesktopInput.RightHeld)
                stickAim=false;
            lastMouse=mouse;
            if(pad.Look.sqrMagnitude>.01f || pad.FireHeld ||
                (pad.Move.sqrMagnitude>.01f && !DesktopInput.LeftHeld && !DesktopInput.RightHeld))
                stickAim=true;

            bool aiming=!stickAim && DesktopInput.RightHeld && !overUI;
            var input=new Vector2((DesktopInput.Held(Key.D)?1:0)-(DesktopInput.Held(Key.A)?1:0),
                                  (DesktopInput.Held(Key.W)?1:0)-(DesktopInput.Held(Key.S)?1:0));
            bool useStick=input==Vector2.zero && pad.Move!=Vector2.zero;
            if(useStick) input=pad.Move;
            walker.walkSpeed=Current.speed*(1.5f/4.8f);
            walker.runSpeed=Current.sprint*(5f/7f);
            bool run=useStick ? input.magnitude>.55f : DesktopInput.Held(Key.LeftShift);
            var previousAim=player.forward;
            walker.MoveWithStick(input,Quaternion.identity,Time.deltaTime,run && !aiming);
            view.orthographicSize=Mathf.Clamp(view.orthographicSize-DesktopInput.Scroll,5f,19f);
            FollowHero();

            var origin=player.position+Vector3.up*Grip.y;
            if(stickAim)
            {
                // The fixed camera foreshortens the arena along Z. Match the stick on screen.
                var direction=StickDirection(pad.Look,previousAim,view.transform.up.z);
                aimPoint=origin+direction*40;
            }
            else
            {
                var plane=new Plane(Vector3.up,origin);
                var ray=view.ScreenPointToRay(mouse);
                if(plane.Raycast(ray,out float distance)) aimPoint=ray.GetPoint(distance);
            }
            var facing=aimPoint-origin;
            if(facing.sqrMagnitude>.01f) player.rotation=Quaternion.LookRotation(facing);
            var muzzle=player.TransformPoint(Grip+Vector3.forward*.19f);
            var desired=aimPoint-muzzle;
            if(Vector3.Dot(desired,player.forward)<=0) desired=player.forward;
            // Check from the body first: a protruding muzzle must never shoot through cover.
            blocked=Physics.Linecast(origin,muzzle,out var obstruction,~0,QueryTriggerInteraction.Ignore) && obstruction.collider!=controller;
            aimLine.enabled=aiming;
            aimLine.SetPosition(0,muzzle);
            aimLine.SetPosition(1,blocked?obstruction.point:Physics.Raycast(muzzle,desired.normalized,out var hit,Mathf.Min(40,desired.magnitude),~0,QueryTriggerInteraction.Ignore)?hit.point:aimPoint);
            aimLine.startColor=aimLine.endColor=blocked?Color.red:new Color(.3f,.8f,1,.6f);
            bool firing=pad.FireHeld || (!stickAim && DesktopInput.LeftHeld && !overUI);
            if(firing && elapsed>=nextShot && reloadUntil==0 && ammo>0)
            {
                recoil=1; ammo--; shots++; nextShot=elapsed+.22f;
                audioSource.PlayOneShot(shotSound,.35f);
                if(blocked) DrawTrace(origin,obstruction.point,Color.yellow);
                else FirePlayer(muzzle,desired,stickAim || aiming?1f:5f);
                if(ammo==0 && stickAim) reloadUntil=elapsed+1.4f;
            }
            foreach(var enemy in enemies) UpdateEnemy(enemy);
        }
        void FollowHero()
        {
            var focus=player.position;
            float margin=Mathf.Max(0,19-view.orthographicSize/view.transform.up.z);
            focus.z=Mathf.MoveTowards(focus.z,Mathf.Clamp(focus.z,-margin,margin),view.orthographicSize*.3f);
            view.transform.position=focus-view.transform.forward*29f;
        }

        void LateUpdate()
        {
            if(!walker || !gun || SceneModeSwitch.IsPaused) return;
            if (down)
            {
                walker.CurrentRagdoll?.ApplyPose();
                return;
            }
            recoil=Mathf.MoveTowards(recoil,0,Time.deltaTime*9);
            gun.localPosition=Grip+new Vector3(0,.04f,-.06f)*recoil;
            gun.localRotation=Quaternion.Euler(-9*recoil,0,0);
            // Preserve the locomotion clip below the waist while turning the arms toward the reticle.
            PoseArm(HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,1);
            PoseArm(HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,-1);
        }
        void PoseArm(HumanBodyBones upper,HumanBodyBones lower,HumanBodyBones hand,float side)
        {
            var shoulder=walker.animator.GetBoneTransform(upper);
            var elbow=walker.animator.GetBoneTransform(lower);
            var wrist=walker.animator.GetBoneTransform(hand);
            var bend=player.TransformPoint(new Vector3(.23f*side,1.06f,.23f));
            var target=gun.position+player.right*(.045f*side)-Vector3.up*.05f;
            shoulder.rotation=Quaternion.FromToRotation(elbow.position-shoulder.position,bend-shoulder.position)*shoulder.rotation;
            elbow.rotation=Quaternion.FromToRotation(wrist.position-elbow.position,target-elbow.position)*elbow.rotation;
        }
        internal static Vector3 StickDirection(Vector2 look,Vector3 previous,float verticalScale)
        {
            if(look.sqrMagnitude<=.01f) return previous;
            return new Vector3(look.x,0,look.y/verticalScale).normalized;
        }
        bool Won => enemies.Count>0 && enemies.TrueForAll(e=>e.health<=0);
        void SetMode(CombatMode value) { mode=value; ResetRound(); }
        void ToggleCover() { coverEnabled=!coverEnabled; ResetRound(); }
        internal void FirePlayer(Vector3 origin,Vector3 desired,float spread)
        {
            Vector3 direction=Quaternion.Euler(0,Random.Range(-spread,spread),0)*desired.normalized;
            Launch(origin,direction,true);
        }
        void Launch(Vector3 origin,Vector3 direction,bool friendly)
        {
            var trail=NewLine("Пуля",.045f);
            trail.startWidth=.008f;
            trail.startColor=new Color(1,.4f,.08f,0);
            trail.endColor=friendly?new Color(1,.92f,.55f):new Color(1,.35f,.12f);
            trail.SetPosition(0,origin);
            trail.SetPosition(1,origin);
            rounds.Add(new Round { trail=trail,position=origin,velocity=direction*86f,friendly=friendly });
            DrawTrace(origin,origin+direction*.18f,trail.endColor,.035f,.12f);
        }
        internal void AdvanceRounds(float dt)
        {
            for(int i=rounds.Count-1;i>=0;i--)
            {
                var round=rounds[i];
                var step=round.velocity*dt+Physics.gravity*(.5f*dt*dt);
                round.velocity+=Physics.gravity*dt;
                var distance=Mathf.Min(round.remaining,step.magnitude);
                if(down || Won || round.remaining<=0)
                {
                    round.trail.enabled=false;
                    Destroy(round.trail.gameObject);
                    rounds.RemoveAt(i);
                    continue;
                }
                if(Physics.Raycast(round.position,step.normalized,out var hit,distance,~0,QueryTriggerInteraction.Ignore))
                {
                    Impact(round,hit);
                    round.trail.enabled=false;
                    Destroy(round.trail.gameObject);
                    rounds.RemoveAt(i);
                    continue;
                }
                round.position+=step;
                round.remaining-=distance;
                round.trail.SetPosition(0,round.position-step.normalized*Mathf.Min(.72f,50-round.remaining));
                round.trail.SetPosition(1,round.position);
            }
        }
        internal void TakeHit(Vector3 direction = default)
        {
            if(down) return;
            health=Mathf.Max(0,health-Current.damage);
            damageFlash=Time.time+.14f;
            if(health>0) return;
            down=true;
            gun.gameObject.SetActive(false);
            walker.FallFromShot(direction == Vector3.zero ? -player.forward : direction.normalized);
        }
        void Impact(Round round,RaycastHit hit)
        {
            if(round.friendly)
            {
                foreach(var enemy in enemies)
                {
                    if(enemy.health<=0 || hit.collider.gameObject!=enemy.body) continue;
                    hits++;
                    hitMarkerUntil=Time.time+.15f;
                    enemy.health-=34;
                    if(enemy.health<=0) enemy.body.SetActive(false);
                    return;
                }
            }
            else if(hit.collider==controller)
            {
                TakeHit(round.velocity);
                return;
            }
            for(int i=0;i<5;i++)
            {
                var scatter=hit.normal+Random.insideUnitSphere;
                DrawTrace(hit.point,hit.point+scatter*Random.Range(.06f,.23f),new Color(1,.72f,.34f),.07f,.022f);
            }
        }
        void UpdateEnemy(Enemy enemy)
        {
            if(enemy.health<=0 || elapsed<enemy.alertAt) return;
            if(enemy.flanker)
            {
                var destination=new Vector3(9,.95f,Mathf.Min(17,player.position.z+3));
                Vector3 movement=Vector3.MoveTowards(enemy.body.transform.position,destination,Time.deltaTime*1.6f)-enemy.body.transform.position;
                // Stop against obstacles; never slide through cover during the simple flank.
                if(movement.sqrMagnitude>0 && !Physics.SphereCast(enemy.body.transform.position,.4f,movement.normalized,out _,movement.magnitude+.05f,~0,QueryTriggerInteraction.Ignore))
                    enemy.body.transform.position+=movement;
            }
            Vector3 origin=enemy.body.transform.position+Vector3.up*.2f;
            var screen=view.WorldToViewportPoint(origin);
            if(screen.x<.03f || screen.x>.97f || screen.y<.04f || screen.y>.96f)
            {
                enemy.nextShot=elapsed+.5f;
                return;
            }
            Vector3 target=player.position+Vector3.up*1.1f;
            Vector3 delta=target-origin;
            // Only fire when the player is the first object on the sight line.
            if(!Physics.Raycast(origin,delta.normalized,out var sight,delta.magnitude+.5f,~0,QueryTriggerInteraction.Ignore) || sight.collider!=controller) return;
            if(elapsed<enemy.nextShot) return;
            enemy.nextShot=elapsed+Current.enemyInterval;
            Vector3 direction=Quaternion.Euler(0,Random.Range(-Current.enemySpread,Current.enemySpread),0)*delta.normalized;
            audioSource.PlayOneShot(shotSound,.10f);
            Launch(origin,direction,false);
        }
        LineRenderer NewLine(string label,float width)
        {
            var line=new GameObject(label).AddComponent<LineRenderer>(); line.transform.SetParent(world,false);
            line.sharedMaterial=traceMaterial; line.positionCount=2; line.startWidth=line.endWidth=width;
            line.useWorldSpace=true; line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; return line;
        }
        void DrawTrace(Vector3 from,Vector3 to,Color color,float life=.09f,float width=.06f)
        {
            var line=NewLine("Выстрел",width); line.startColor=line.endColor=color;
            line.SetPosition(0,from); line.SetPosition(1,to); traces.Add(new Trace { line=line,expires=Time.time+life });
        }
        void OnGUI()
        {
            if (ReelsMode.Active) return;
            if(!view) return;
            if(!SceneModeSwitch.InterfaceVisible) { DrawCrosshair(); return; }
            using var flatButtons = FlatButtons.Use();
            title ??=new GUIStyle(GUI.skin.label) { fontSize=18,fontStyle=FontStyle.Bold };
            text ??=new GUIStyle(GUI.skin.label) { fontSize=14,wordWrap=true };
            if (Won && !down) GUI.Box(new Rect(Screen.width*.5f-190,Screen.height*.5f-45,380,90),
                GamepadControls.Connected ? "Победа! A / × — повторить" : "Все противники побеждены!\nEnter — повторить · 1/2/3 — сменить режим");
            if(!showPanel)
            {
                if(GUI.Button(panel,"Показать настройки · Tab")) showPanel=true;
                GUI.Box(new Rect(Screen.width*.5f-170,Screen.height-40,340,30),$"Здоровье: {health:0} · Патроны: {ammo}/12 · Враги: {AliveEnemies}");
                DrawCrosshair();
                return;
            }
            GUI.Box(panel,GUIContent.none);
            bool controlsEnabled=GUI.enabled;
            GUI.enabled=controlsEnabled&&!SceneModeSwitch.IsPaused;
            GUILayout.BeginArea(new Rect(panel.x+12,panel.y+8,panel.width-24,panel.height-16));
            GUILayout.Label("ПЕРЕСТРЕЛКА · Tab скрывает панель",title);
            int choice=GUILayout.Toolbar((int)mode,ModeNames,GUILayout.Height(30));
            if(choice!=(int)mode) SetMode((CombatMode)choice);
            GUILayout.Label(mode==CombatMode.Tactical?"Опасно: 3 попадания. Используй укрытия.":mode==CombatMode.Action?"Свободнее: 10 попаданий, быстрые перебежки.":"Средний темп: 5 попаданий, укрытия помогают.",text);
            GUILayout.Label($"Здоровье: {health:0}    Патроны: {ammo}/12    Враги: {enemies.FindAll(e=>e.health>0).Count}/3",text);
            GUILayout.Label(reloadUntil>0?"Перезарядка…":$"Попадания: {hits}/{shots}    Время: {elapsed:0.0} с",text);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button(coverEnabled?"Укрытия: ВКЛ · C":"Укрытия: ВЫКЛ · C",GUILayout.Height(28))) ToggleCover();
            if(GUILayout.Button("Заново · Enter",GUILayout.Height(28))) ResetRound();
            GUILayout.EndHorizontal();
            GUILayout.Label(GamepadControls.Connected
                ? "Левый стик — бег · правый — прицел\nRT / R2 — огонь · X / □ — перезарядка"
                : "WASD — ходьба · Shift — бег · мышь — цель\nЛКМ — огонь · ПКМ — точнее · R — перезарядка",text);
            GUILayout.EndArea();
            GUI.enabled=controlsEnabled;

            if(damageFlash>Time.time) { var old=GUI.color; GUI.color=new Color(1,.1f,.1f,.35f); GUI.DrawTexture(new Rect(0,Screen.height-12,Screen.width,12),Texture2D.whiteTexture); GUI.color=old; }
            DrawCrosshair();
        }
        void DrawCrosshair()
        {
            if(down || Won || SceneModeSwitch.IsPaused || (!stickAim && overUI)) return;
            Vector2 p=Event.current.mousePosition;
            if(stickAim)
            {
                var point=Vector3.MoveTowards(player.position+Vector3.up*Grip.y,aimLine.GetPosition(1),view.orthographicSize*.64f);
                var screen=view.WorldToScreenPoint(point);
                p=new Vector2(screen.x,Screen.height-screen.y);
            }
            var old=GUI.color; GUI.color=hitMarkerUntil>Time.time?Color.green:blocked?Color.red:Color.white;
            GUI.DrawTexture(new Rect(p.x-7,p.y-1,14,2),Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(p.x-1,p.y-7,2,14),Texture2D.whiteTexture); GUI.color=old;
        }
        internal static AudioClip CreateShotSound()
        {
            const int sampleRate=22050;
            var samples=new float[2205];
            uint noise=719;
            for(int i=0;i<samples.Length;i++)
            {
                noise=noise*1664525u+1013904223u;
                float t=(float)i/sampleRate;
                samples[i]=((noise>>8)/8388607.5f-1f)*Mathf.Exp(-t*65)*.7f+Mathf.Sin(t*2*Mathf.PI*100)*Mathf.Exp(-t*45)*.3f;
            }
            var clip=AudioClip.Create("Prototype gunshot",samples.Length,1,sampleRate,false);
            clip.SetData(samples,0); return clip;
        }
        void OnDestroy()
        {
            foreach(var material in materials) if(material) Destroy(material);
            if(shotSound) Destroy(shotSound);
        }
    }
}
