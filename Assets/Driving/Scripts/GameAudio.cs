using System;
using UnityEngine;
using UnityEngine.Audio;

namespace Driving
{
    internal enum SoundGroup { Master, Steps, Engine, Tires, Doors, Impacts, Combat, Wind }

    internal static class GameAudio
    {
        const string Prefix = "Driving.Audio.";
        const string DelayKey = Prefix + "StepDelay";
        const int DefaultDelay = 370;
        static readonly string[] Names = Enum.GetNames(typeof(SoundGroup));
        static readonly string[] Labels = { "Общая", "Шаги", "Двигатель", "Шины и тормоза", "Двери и посадка", "Столкновения", "Бой", "Ветер" };
        static readonly int[] levels = new int[Names.Length];
        static readonly AudioMixerGroup[] outputs = new AudioMixerGroup[Names.Length];
        static AudioMixer mixer;
        static bool dirty;
        internal static int StepDelay { get; private set; } = DefaultDelay;
        internal static int DefaultLevel(SoundGroup group) => group == SoundGroup.Engine ? 80 : group == SoundGroup.Tires ? 0 : 100;
        internal static bool TiresEnabled => levels[(int)SoundGroup.Tires] > 0;
        static int MaxLevel(SoundGroup group) => group == SoundGroup.Master ? 100 : 200;
        internal static float Decibels(int percent) => percent <= 0 ? -80f : 20f * Mathf.Log10(percent / 100f);

        static void LoadMixer()
        {
            if (mixer) return;
            mixer = Resources.Load<AudioMixer>("DrivingAudio");
            foreach (var group in mixer.FindMatchingGroups(""))
            {
                int index = Array.IndexOf(Names, group.name);
                if (index >= 0) outputs[index] = group;
            }
        }

        internal static void Route(AudioSource source, SoundGroup group)
        {
            if (!source) return;
            LoadMixer();
            source.outputAudioMixerGroup = outputs[(int)group];
        }

        // Attach on first playback, after any engine generator and native
        // filters, once the source has been moved to the actual sound origin.
        internal static void PlayOutside(this AudioSource source, float delay = 0f)
        {
            CourtyardReflections.Begin(source, false);
            if (delay > 0f) source.PlayDelayed(delay);
            else source.Play();
        }

        internal static void PlayOneShotOutside(this AudioSource source, AudioClip clip, float volume = 1f)
        {
            CourtyardReflections.Begin(source, true);
            source.PlayOneShot(clip, volume);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ReadPreferences()
        {
            for (int i = 0; i < Names.Length; i++)
            {
                var group = (SoundGroup)i;
                levels[i] = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + Names[i], DefaultLevel(group)), 0, MaxLevel(group));
            }
            CourtyardReflections.Bypassed = CourtyardReflections.DefaultBypass;
            StepDelay = Mathf.Clamp(PlayerPrefs.GetInt(DelayKey, DefaultDelay), 0, 1000);
            dirty = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static async void ApplyPreferences()
        {
            // Unity restores the initial mixer snapshot after scene initialization.
            var exit = Application.exitCancellationToken;
            await Awaitable.NextFrameAsync();
            if (exit.IsCancellationRequested) return;
            LoadMixer();
            for (int i = 0; i < Names.Length; i++) mixer.SetFloat(Names[i], Decibels(levels[i]));
        }

        internal static void SaveChanges()
        {
            if (!dirty) return;
            PlayerPrefs.Save();
            dirty = false;
        }

        internal static void SetLevel(SoundGroup group, int level)
        {
            int index = (int)group;
            level = Mathf.Clamp(level, 0, MaxLevel(group));
            if (levels[index] == level) return;
            levels[index] = level;
            LoadMixer();
            mixer.SetFloat(Names[index], Decibels(level));
            PlayerPrefs.SetInt(Prefix + Names[index], level);
            dirty = true;
        }

        internal static void DrawSettings(FootstepAudio steps)
        {
            for (int i = 0; i < Names.Length; i++)
            {
                int y = 44 + i * 21;
                GUI.Label(new Rect(14, y, 116, 22), Labels[i]);
                int level = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(131, y+6, 145, 16),
                    levels[i], 0, MaxLevel((SoundGroup)i)));
                SetLevel((SoundGroup)i, level);
                GUI.Label(new Rect(283, y, 51, 22), level + "%");
            }
            GUI.Label(new Rect(14, 215, 310, 22), $"Задержка шагов · {StepDelay} мс");
            float delay = GUI.HorizontalSlider(new Rect(15, 240, 310, 18), StepDelay, 0, 1000);
            if (GUI.Button(new Rect(15, 264, 66, 29), "−10 мс")) delay -= 10;
            if (GUI.Button(new Rect(85, 264, 50, 29), "0 мс")) delay = 0;
            if (GUI.Button(new Rect(139, 264, 66, 29), "+10 мс")) delay += 10;
            if (GUI.Button(new Rect(211, 264, 114, 29), "Сброс аудио"))
            {
                CourtyardReflections.Bypassed = CourtyardReflections.DefaultBypass;
                for (int i = 0; i < Names.Length; i++) SetLevel((SoundGroup)i, DefaultLevel((SoundGroup)i));
                delay = DefaultDelay;
            }
            SetStepDelay(steps, Mathf.RoundToInt(delay / 10f) * 10);
            CourtyardReflections.Bypassed = GUI.Toggle(new Rect(15, 301, 310, 24),
                CourtyardReflections.Bypassed, "Отключить акустику улицы");
        }

        internal static void SetStepDelay(FootstepAudio steps, int ms)
        {
            ms = Mathf.Clamp(ms, 0, 1000);
            if (ms == StepDelay) return;
            StepDelay = ms;
            if (steps) steps.delayMs = ms;
            PlayerPrefs.SetInt(DelayKey, ms);
            dirty = true;
        }
    }
}
