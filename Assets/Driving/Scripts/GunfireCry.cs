using UnityEngine;

namespace Driving
{
    internal sealed class GunfireCry
    {
        readonly AudioSource source;
        readonly AudioLowPassFilter lowPass;
        readonly AudioHighPassFilter highPass;
        readonly CourtyardReflections reflections;

        internal GunfireCry(Transform parent, AudioClip clip)
        {
            var voice = new GameObject("Крик о помощи");
            voice.transform.SetParent(parent, false);
            voice.transform.localPosition = Vector3.up * 1.55f;
            source = voice.AddComponent<AudioSource>();
            GameAudio.Route(source, SoundGroup.Combat);
            source.playOnAwake = false;
            source.clip = clip;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 5f;
            source.maxDistance = 60f;

            lowPass = voice.AddComponent<AudioLowPassFilter>();
            lowPass.lowpassResonanceQ = .62f;
            highPass = voice.AddComponent<AudioHighPassFilter>();
            highPass.highpassResonanceQ = .707f;
            reflections = voice.AddComponent<CourtyardReflections>();
            reflections.Prepare(AudioSettings.outputSampleRate);
            reflections.enabled = !CourtyardReflections.Bypassed;
        }

        internal void Play()
        {
            if (BypassFilters())
            {
                source.Play();
                return;
            }
            var camera = Camera.main;
            float distance = SetPerspective(camera ? camera.transform.position : source.transform.position);
            reflections.ResetHistory();
            source.PlayDelayed(distance / 330f);
        }

        internal void Stop() => source.Stop();

        internal void Update()
        {
            if (source.isPlaying && !BypassFilters() && Camera.main is { } camera)
            {
                // Smooth camera cuts without delaying the initial settings on Play.
                SetPerspective(camera.transform.position, 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime));
            }
        }

        bool BypassFilters()
        {
            bool bypass = CourtyardReflections.Bypassed;
            if (lowPass.enabled == bypass)
            {
                lowPass.enabled = highPass.enabled = !bypass;
                if (bypass) source.volume = 1f;
                else reflections.ResetHistory();
            }
            return bypass;
        }

        internal float SetPerspective(Vector3 listener, float blend = 1f)
        {
            float perspective = reflections.SetPerspective(listener, blend, nativeDistanceFilter: true);

            // Lose close-mic bass and consonant detail at the upper windows.
            // Interpolate gain in dB on top of the source's built-in 3D rolloff.
            lowPass.cutoffFrequency = CourtyardReflections.Cutoff(perspective);
            highPass.cutoffFrequency = Mathf.Lerp(10f, 370f, perspective);
            source.volume = CourtyardReflections.Gain(perspective);
            return Vector3.Distance(listener, source.transform.position);
        }
    }
}
