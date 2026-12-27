using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Driving
{
    public sealed class SoundLibrary : MonoBehaviour
    {
        [System.Serializable]
        public class Entry
        {
            public string category, title;
            public AudioClip clip;
            public float[] waveform; // Precomputed for compressed clips.
            public EngineSoundBank bank;
        }

        [SerializeField] Entry[] entries;
        readonly List<string> categories = new();
        readonly List<List<Entry>> groups = new();
        readonly List<Entry> loops = new();
        readonly float[] peaks = new float[128];
        int group, index, car;
        bool browsingLoops, repeat, paused, gas, brake;
        float volume = .55f, rpm, load;
        Vector2 scroll, categoryScroll;
        AudioSource player, engine;
        EngineAudioOutput output;
        AudioClip carrier;
        GUIStyle heading, small, row;
        List<Entry> Items => browsingLoops ? loops : groups[group];
        Entry Current => Items[index];
        AudioSource Source => Current.bank ? engine : player;

        void Awake()
        {
            var cam = gameObject.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.055f,.065f,.08f);
            cam.cullingMask = 0;
            gameObject.AddComponent<AudioListener>();
            player = gameObject.AddComponent<AudioSource>();
            var motor = new GameObject("Engine preview");
            motor.transform.SetParent(transform, false);
            engine = motor.AddComponent<AudioSource>();
            output = motor.AddComponent<EngineAudioOutput>();
            carrier = EngineAudioOutput.CreateCarrier(AudioSettings.outputSampleRate);
            engine.clip = carrier;
            engine.loop = true;
            engine.playOnAwake = player.playOnAwake = false;
            foreach (var entry in entries)
            {
                if (!categories.Contains(entry.category))
                {
                    categories.Add(entry.category);
                    groups.Add(new List<Entry>());
                }
                groups[categories.IndexOf(entry.category)].Add(entry);
            }
            Select(0, false);
        }

        void OnDisable()
        {
            player.Stop();
            engine.Stop();
            paused = gas = brake = false;
        }

        void OnDestroy()
        {
            if (carrier) Destroy(carrier);
        }

        void Select(int next, bool play = true)
        {
            player.Stop();
            engine.Stop();
            paused = gas = brake = false;
            output.mixer = null;
            index = (next + Items.Count) % Items.Count;
            var bank = Current.bank;
            if (bank)
            {
                rpm = bank.Idle;
                load = 0;
                output.mixer = bank.CreateMixer();
                output.mixer.outputRate = AudioSettings.outputSampleRate;
            }
            else
            {
                player.clip = Current.clip;
                player.loop = repeat || browsingLoops;
                if (Current.waveform?.Length == peaks.Length) Current.waveform.CopyTo(peaks, 0);
                else Measure(Current.clip);
            }
            Source.volume = volume;
            if (play) Source.Play();
        }

        void Measure(AudioClip clip)
        {
            System.Array.Clear(peaks, 0, peaks.Length);
            var samples = new float[clip.samples * clip.channels];
            if (!clip.GetData(samples, 0)) return;
            for (int i = 0; i < samples.Length; i++)
            {
                int bin = (int)((long)i * peaks.Length / samples.Length);
                peaks[bin] = Mathf.Max(peaks[bin], Mathf.Abs(samples[i]));
            }
        }

        void Toggle()
        {
            if (Source.isPlaying) { Source.Pause(); paused = true; }
            else
            {
                if (paused) Source.UnPause();
                else Source.Play();
                paused = false;
            }
        }

        void Update()
        {
            if (SceneModeSwitch.IsPaused) return;
            if (DesktopInput.Pressed(Key.Space)) Toggle();
            if (DesktopInput.Pressed(Key.LeftArrow)) Step(-1);
            if (DesktopInput.Pressed(Key.RightArrow)) Step(1);
            var bank = Current.bank;
            if (!bank) return;
            bool stopping = brake || DesktopInput.Held(Key.S);
            bool accelerating = !stopping && (gas || DesktopInput.Held(Key.W));
            if (accelerating && !engine.isPlaying) Toggle();
            if (!engine.isPlaying) return;
            float dt = Time.unscaledDeltaTime;
            load = Mathf.MoveTowards(load, accelerating ? 1 : 0, dt * 4);
            float speed = stopping ? 1.25f : accelerating ? .38f : .23f;
            rpm = Mathf.MoveTowards(rpm, accelerating ? bank.Limit : bank.Idle,
                dt * speed * (bank.Limit - bank.Idle));
            output.mixer.SetControls(rpm, load);
        }

        void Step(int delta)
        {
            Select(index + delta);
            scroll.y = Mathf.Max(0, index * 36 - 72);
        }

        void ToggleLoops()
        {
            if (!browsingLoops)
            {
                car = index;
                var bank = Current.bank;
                loops.Clear();
                for (int i = 0; i < bank.Count; i++)
                    loops.Add(new Entry { title = bank.LoopTitle(i), clip = bank.Loop(i) });
            }
            browsingLoops = !browsingLoops;
            Select(browsingLoops ? 0 : car);
            scroll.y = index * 36;
        }

        static void Fill(Rect area, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = old;
        }

        void OnGUI()
        {
            if (!SceneModeSwitch.InterfaceVisible) { gas = brake = false; return; }
            using var skin = FlatButtons.Use();
            heading ??= new GUIStyle(GUI.skin.label) { fontSize = 23, fontStyle = FontStyle.Bold };
            small ??= new GUIStyle(GUI.skin.label) { fontSize = 13 };
            row ??= new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10,4,0,0) };
            float top = SceneModeSwitch.ControlsBottom + 14;
            float scale = Mathf.Min(1, Screen.width / 910f, Mathf.Max(.1f, (Screen.height - top) / 400));
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width/2f,top,0), Quaternion.identity, Vector3.one * scale);
            float w = Mathf.Min(1160, Screen.width / scale - 24);
            float h = Mathf.Min(610, (Screen.height - top) / scale - 10);
            GUI.BeginGroup(new Rect(-w/2,0,w,h));
            GUI.Label(new Rect(0,0,300,36), "Фонотека", heading);
            GUI.Label(new Rect(310,9,w-310,24), "Пробел   /   Пуск и пауза                 Стрелки влево и вправо   /   Смена звука", small);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !SceneModeSwitch.IsPaused;
            categoryScroll = GUI.BeginScrollView(new Rect(0,48,195,h-48),categoryScroll,new Rect(0,0,174,groups.Count*36));
            for (int i=0;i<groups.Count;i++)
            {
                if (GUI.Button(new Rect(0,i*36,174,32),categories[i]+"   "+groups[i].Count,FlatButtons.Style(group==i)))
                {
                    group=i;
                    browsingLoops=false;
                    scroll=Vector2.zero;
                    Select(0,false);
                }
            }
            GUI.EndScrollView();
            scroll = GUI.BeginScrollView(new Rect(202,48,262,h-48),scroll,new Rect(0,0,241,Items.Count*36));
            for (int i=0;i<Items.Count;i++)
            {
                if (i*36+32 < scroll.y || i*36 > scroll.y+h) continue;
                if (GUI.Button(new Rect(0,i*36,241,32),Items[i].title,i==index ? FlatButtons.Style(true) : row))
                    Select(i);
            }
            GUI.EndScrollView();
            Fill(new Rect(476,48,w-476,h-48),new Color(.105f,.12f,.15f));
            GUI.BeginGroup(new Rect(496,62,w-516,h-64));
            DrawPlayer(w-516);
            GUI.EndGroup();
            GUI.enabled = enabled;
            GUI.EndGroup();
            GUI.matrix = previous;
        }

        void DrawPlayer(float width)
        {
            var bank = Current.bank;
            string section = browsingLoops ? groups[group][car].title + "   /   Петли" : categories[group];
            GUI.Label(new Rect(0,0,width,23),$"{section}     {index+1:00} / {Items.Count:00}",small);
            GUI.Label(new Rect(0,25,width,36),Current.title,heading);
            if (bank)
            {
                GUI.Label(new Rect(0,71,width,24),$"{rpm:0} об/мин     •     Нагрузка {load*100:0}%     •     Макс. {bank.Limit:0}",small);
                for (int i=0;i<48;i++)
                {
                    float t = i/48f;
                    var color = t>.84f ? new Color(1,.32f,.22f) : FlatButtons.Selected;
                    Fill(new Rect(width*t,104,width/48-2,26), t<rpm/bank.Limit ? color : Color.gray*.45f);
                }
                bool pressGas = GUI.RepeatButton(new Rect(0,146,width/2-4,44),"Газ   W",FlatButtons.Style(gas || DesktopInput.Held(Key.W)));
                bool pressBrake = GUI.RepeatButton(new Rect(width/2+4,146,width/2-4,44),"Тормоз   S",FlatButtons.Style(brake || DesktopInput.Held(Key.S)));
                if (Event.current.type == EventType.Repaint)
                {
                    gas = pressGas;
                    brake = pressBrake;
                }
            }
            else
            {
                var clip = Current.clip;
                GUI.Label(new Rect(0,61,width,24),clip.name,small);
                float progress = player.timeSamples/(float)clip.samples;
                for (int i=0;i<peaks.Length;i++)
                {
                    float height = Mathf.Max(2,peaks[i]*54);
                    Fill(new Rect(i*width/peaks.Length,116-height/2,width/peaks.Length-1,height),
                        i<progress*peaks.Length ? FlatButtons.Selected : new Color(.48f,.64f,.76f));
                }
                float time = player.time;
                float seek = GUI.HorizontalSlider(new Rect(0,149,width,18),time,0,clip.length);
                if (seek!=time) player.timeSamples=Mathf.Min(clip.samples-1,(int)(seek*clip.frequency));
                GUI.Label(new Rect(0,169,width,23),$"{time:0.00} / {clip.length:0.00} с     •     {clip.frequency} Гц     •     {(clip.channels==1?"Моно":"Стерео")}",small);
            }
            if (GUI.Button(new Rect(0,204,86,35),"Назад")) Step(-1);
            if (GUI.Button(new Rect(92,204,width-184,35),Source.isPlaying?"Пауза":paused?"Продолжить":"Слушать",FlatButtons.Style(true))) Toggle();
            if (GUI.Button(new Rect(width-86,204,86,35),"Дальше")) Step(1);
            GUI.Label(new Rect(0,254,134,24),$"Громкость  {volume*100:0}%",small);
            volume = GUI.HorizontalSlider(new Rect(136,260,width-136,18),volume,0,1);
            Source.volume = volume;
            if (bank || browsingLoops)
            {
                if (GUI.Button(new Rect(0,289,width,32),bank?$"Все петли двигателя   /   {bank.Count}":"Вернуться к педалям")) ToggleLoops();
            }
            else if (GUI.Button(new Rect(0,289,width,32),repeat?"Повтор включён":"Повтор выключен",FlatButtons.Style(repeat)))
                player.loop = repeat = !repeat;
        }
    }
}
