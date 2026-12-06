using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Throwaway comparison arena. Deliberately independent of the driving scene.
    public sealed class CombatSandbox : MonoBehaviour
    {
        public enum CombatMode { Tactical, Balanced, Action }
        public CombatMode mode = CombatMode.Balanced;
        public bool coverEnabled = true;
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
        Vector3 aimPoint;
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
            controller.height=1.8f; controller.radius=.35f; controller.center=Vector3.up*.9f;
            var body=Primitive("Тело игрока",PrimitiveType.Capsule,new Vector3(0,.9f,0),new Vector3(.65f,.9f,.65f),new Color(.18f,.7f,.9f),false);
            body.transform.SetParent(player,false);
            gun=Box("Оружие",Vector3.zero,new Vector3(.15f,.15f,.8f),new Color(.12f,.13f,.15f),false).transform;
            gun.SetParent(player,false); gun.localPosition=new Vector3(.3f,1.1f,.5f);
            traceMaterial=MakeMaterial(Color.white,true);
            aimLine=NewLine("Линия прицеливания",.035f);
            view=new GameObject("Combat camera").AddComponent<Camera>();
            view.transform.SetParent(world,false); view.tag="MainCamera";
            view.transform.position=new Vector3(0,30,-20);
            view.transform.rotation=Quaternion.Euler(60,0,0);
            view.orthographic=true; view.orthographicSize=19;
            view.gameObject.AddComponent<AudioListener>();
            audioSource=gameObject.AddComponent<AudioSource>();
            shotSound=CreateShotSound();
            view.backgroundColor=new Color(.12f,.16f,.21f); view.clearFlags=CameraClearFlags.SolidColor;
            var light=new GameObject("Arena light").AddComponent<Light>();
            light.transform.SetParent(world,false); light.type=LightType.Directional; light.intensity=1.3f;
            light.transform.rotation=Quaternion.Euler(55,-30,0);
            AddEnemy(new Vector3(-9,.05f,11),false);
            AddEnemy(new Vector3(1,.05f,14),false);
            AddEnemy(new Vector3(11,.05f,8),true);
            ResetRound();
        }
        Material MakeMaterial(Color color,bool unlit=false)
        {
            var shader=Shader.Find(unlit?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit");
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
            controller.enabled=false; player.position=Spawn; player.rotation=Quaternion.identity; controller.enabled=true;
            health=100; ammo=12; reloadUntil=nextShot=0; down=false; elapsed=0; damageFlash=0; shots=hits=0;
            foreach(var enemy in enemies)
            {
                enemy.health=100; enemy.body.SetActive(true); enemy.body.transform.position=enemy.start;
                enemy.nextShot=1.5f; enemy.alertAt=1.5f;
            }
            foreach(var cover in covers) cover.SetActive(coverEnabled);
            foreach(var trace in traces) if(trace.line) Destroy(trace.line.gameObject);
            traces.Clear();
            Physics.SyncTransforms();
        }
        void Update()
        {
            if(SceneModeSwitch.IsPaused) return;
            if(!view || !controller) return;
            panel=showPanel?new Rect(12,112,Mathf.Min(500,Screen.width-24),254):new Rect(12,112,190,28);
            if(Input.GetKeyDown(KeyCode.Tab)) showPanel=!showPanel;
            if(Input.GetKeyDown(KeyCode.Alpha1)) SetMode(CombatMode.Tactical);
            if(Input.GetKeyDown(KeyCode.Alpha2)) SetMode(CombatMode.Balanced);
            if(Input.GetKeyDown(KeyCode.Alpha3)) SetMode(CombatMode.Action);
            if(Input.GetKeyDown(KeyCode.C)) ToggleCover();
            if(Input.GetKeyDown(KeyCode.Return)) ResetRound();
            for(int i=traces.Count-1;i>=0;i--) if(Time.time>=traces[i].expires)
            { Destroy(traces[i].line.gameObject); traces.RemoveAt(i); }
            if(down || Won) { aimLine.enabled=false; return; }
            elapsed+=Time.deltaTime;
            if(reloadUntil>0 && elapsed>=reloadUntil) { ammo=12; reloadUntil=0; }
            if(Input.GetKeyDown(KeyCode.R) && ammo<12 && reloadUntil==0) reloadUntil=elapsed+1.4f;
            var pointer=new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y);
            bool overUI=(SceneModeSwitch.InterfaceVisible && pointer.y<106) || panel.Contains(pointer);
            bool aiming=Input.GetMouseButton(1) && !overUI;
            var input=new Vector3((Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),0,(Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0));
            float speed=aiming?Current.speed*.55f:Input.GetKey(KeyCode.LeftShift)?Current.sprint:Current.speed;
            controller.Move((Vector3.ClampMagnitude(input,1)*speed+Vector3.down*4)*Time.deltaTime);
            var plane=new Plane(Vector3.up,Vector3.up*1.1f);
            var ray=view.ScreenPointToRay(Input.mousePosition);
            if(plane.Raycast(ray,out float distance)) aimPoint=ray.GetPoint(distance);
            Vector3 direction=aimPoint-player.position; direction.y=0;
            if(direction.sqrMagnitude>.01f) player.rotation=Quaternion.LookRotation(direction);
            var muzzle=gun.position+gun.forward*.4f;
            var desired=aimPoint-muzzle;
            // Check from the body first: a protruding muzzle must never shoot through cover.
            var origin=player.position+Vector3.up*1.1f;
            blocked=Physics.Linecast(origin,muzzle,out var obstruction,~0,QueryTriggerInteraction.Ignore) && obstruction.collider!=controller;
            aimLine.enabled=aiming;
            aimLine.SetPosition(0,muzzle);
            aimLine.SetPosition(1,blocked?obstruction.point:Physics.Raycast(muzzle,desired.normalized,out var hit,Mathf.Min(40,desired.magnitude),~0,QueryTriggerInteraction.Ignore)?hit.point:aimPoint);
            aimLine.startColor=aimLine.endColor=blocked?Color.red:new Color(.3f,.8f,1,.6f);
            if(Input.GetMouseButton(0) && !overUI && elapsed>=nextShot && reloadUntil==0 && ammo>0)
            {
                ammo--; shots++; nextShot=elapsed+.22f;
                audioSource.PlayOneShot(shotSound,.35f);
                if(blocked) DrawTrace(origin,obstruction.point,Color.yellow);
                else FirePlayer(muzzle,desired,aiming?1f:5f);
            }
            foreach(var enemy in enemies) UpdateEnemy(enemy);
        }
        bool Won => enemies.Count>0 && enemies.TrueForAll(e=>e.health<=0);
        void SetMode(CombatMode value) { mode=value; ResetRound(); }
        void ToggleCover() { coverEnabled=!coverEnabled; ResetRound(); }
        internal void FirePlayer(Vector3 origin,Vector3 desired,float spread)
        {
            Vector3 direction=Quaternion.Euler(0,Random.Range(-spread,spread),0)*desired.normalized;
            Vector3 end=origin+direction*40;
            if(Physics.Raycast(origin,direction,out var hit,40,~0,QueryTriggerInteraction.Ignore))
            {
                end=hit.point;
                foreach(var enemy in enemies) if(enemy.health>0 && hit.collider.gameObject==enemy.body)
                {
                    hits++; hitMarkerUntil=Time.time+.15f; enemy.health-=34;
                    if(enemy.health<=0) enemy.body.SetActive(false);
                    break;
                }
            }
            DrawTrace(origin,end,Color.yellow);
        }
        void UpdateEnemy(Enemy enemy)
        {
            if(enemy.health<=0 || elapsed<enemy.alertAt) return;
            if(enemy.flanker)
            {
                var destination=new Vector3(12,.95f,player.position.z+3);
                Vector3 movement=Vector3.MoveTowards(enemy.body.transform.position,destination,Time.deltaTime*1.6f)-enemy.body.transform.position;
                // Stop against obstacles; never slide through cover during the simple flank.
                if(movement.sqrMagnitude>0 && !Physics.SphereCast(enemy.body.transform.position,.4f,movement.normalized,out _,movement.magnitude+.05f,~0,QueryTriggerInteraction.Ignore))
                    enemy.body.transform.position+=movement;
            }
            Vector3 origin=enemy.body.transform.position+Vector3.up*.2f;
            Vector3 target=player.position+Vector3.up*1.1f;
            Vector3 delta=target-origin;
            // Only fire when the player is the first object on the sight line.
            if(!Physics.Raycast(origin,delta.normalized,out var sight,delta.magnitude+.5f,~0,QueryTriggerInteraction.Ignore) || sight.collider!=controller) return;
            if(elapsed<enemy.nextShot) return;
            enemy.nextShot=elapsed+Current.enemyInterval;
            Vector3 direction=Quaternion.Euler(0,Random.Range(-Current.enemySpread,Current.enemySpread),0)*delta.normalized;
            Vector3 end=origin+direction*40;
            if(Physics.Raycast(origin,direction,out var hit,40,~0,QueryTriggerInteraction.Ignore))
            {
                end=hit.point;
                if(hit.collider==controller)
                {
                    health=Mathf.Max(0,health-Current.damage); damageFlash=Time.time+.14f;
                    if(health<=0) down=true;
                }
            }
            audioSource.PlayOneShot(shotSound,.10f);
            DrawTrace(origin,end,new Color(1,.3f,.15f));
        }
        LineRenderer NewLine(string label,float width)
        {
            var line=new GameObject(label).AddComponent<LineRenderer>(); line.transform.SetParent(world,false);
            line.sharedMaterial=traceMaterial; line.positionCount=2; line.startWidth=line.endWidth=width;
            line.useWorldSpace=true; line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off; return line;
        }
        void DrawTrace(Vector3 from,Vector3 to,Color color)
        {
            var line=NewLine("Выстрел",.06f); line.startColor=line.endColor=color;
            line.SetPosition(0,from); line.SetPosition(1,to); traces.Add(new Trace { line=line,expires=Time.time+.09f });
        }
        void OnGUI()
        {
            if(!view) return;
            if(!SceneModeSwitch.InterfaceVisible) { DrawCrosshair(); return; }
            title ??=new GUIStyle(GUI.skin.label) { fontSize=18,fontStyle=FontStyle.Bold };
            text ??=new GUIStyle(GUI.skin.label) { fontSize=14,wordWrap=true };
            if(down || Won) GUI.Box(new Rect(Screen.width*.5f-190,Screen.height*.5f-45,380,90),down?"Ты ранен. Enter — повторить\nПопробуй другой темп или укрытия.":"Все противники побеждены!\nEnter — повторить · 1/2/3 — сменить режим");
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
            GUILayout.Label("WASD — ходьба · Shift — бег · мышь — цель\nЛКМ — огонь · ПКМ — точнее · R — перезарядка",text);
            GUILayout.EndArea();
            GUI.enabled=controlsEnabled;

            if(damageFlash>Time.time) { var old=GUI.color; GUI.color=new Color(1,.1f,.1f,.35f); GUI.DrawTexture(new Rect(0,Screen.height-12,Screen.width,12),Texture2D.whiteTexture); GUI.color=old; }
            DrawCrosshair();
        }
        void DrawCrosshair()
        {
            if(!panel.Contains(Event.current.mousePosition))
            {
                Vector2 p=Event.current.mousePosition; var old=GUI.color; GUI.color=hitMarkerUntil>Time.time?Color.green:blocked?Color.red:Color.white;
                GUI.DrawTexture(new Rect(p.x-7,p.y-1,14,2),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(p.x-1,p.y-7,2,14),Texture2D.whiteTexture); GUI.color=old;
            }
        }
        AudioClip CreateShotSound()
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
