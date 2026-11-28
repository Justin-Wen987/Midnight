using System.Collections.Generic;
using UnityEngine;

namespace Midnight
{
    public sealed partial class Theatre
    {
        const float AudioFadeSeconds = .45f;
        readonly Dictionary<string, AudioClip> audioClips = new();
        readonly Dictionary<string, float> lastCueTimes = new();
        readonly System.Random audioRandom = new();
        readonly AudioSource[] effects = new AudioSource[8];
        AudioBed musicBed, ambienceBed;
        float duckUntil, musicDuck = 1;
        bool audioFocused;

        sealed class AudioBed
        {
            readonly AudioSource[] voices;
            readonly float[] fades = new float[2];
            int active = -1;
            AudioClip current;

            public AudioBed(AudioSource first, AudioSource second)
            {
                voices = new[] { first, second };
            }

            public void Set(AudioClip clip, bool loop)
            {
                if (current == clip) return;
                current = clip;
                if (clip == null) { active = -1; return; }

                int next = active < 0 ? (fades[0] <= fades[1] ? 0 : 1) : 1 - active;
                active = next;
                var voice = voices[next];
                voice.Stop();
                voice.clip = clip;
                voice.loop = loop;
                voice.volume = 0;
                fades[next] = 0;
                voice.Play();
            }

            public void Tick(float delta, float gain)
            {
                for (int i = 0; i < voices.Length; i++)
                {
                    var voice = voices[i];
                    fades[i] = Mathf.MoveTowards(fades[i], i == active ? 1 : 0, delta / AudioFadeSeconds);
                    voice.volume = Mathf.Sin(fades[i] * Mathf.PI * .5f) * gain;
                    if (i != active && fades[i] == 0 && voice.clip != null)
                    {
                        voice.Stop();
                        voice.clip = null;
                    }
                }
            }
        }

        AudioSource CreateAudioVoice()
        {
            var voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0;
            voice.dopplerLevel = 0;
            return voice;
        }

        void InitializeAudio()
        {
            if (FindAnyObjectByType<AudioListener>() == null) gameObject.AddComponent<AudioListener>();
            musicBed = new AudioBed(CreateAudioVoice(), CreateAudioVoice());
            ambienceBed = new AudioBed(CreateAudioVoice(), CreateAudioVoice());
            for (int i = 0; i < effects.Length; i++) effects[i] = CreateAudioVoice();
            ApplyAudio(Application.isFocused);
        }

        static float SliderGain(float value) => value * value;

        void ApplyAudio(bool focused)
        {
            audioFocused = focused;
            AudioListener.volume = !audioFocused && backgroundMute ? 0 : SliderGain(volumes[0]);
            TickAudio(0);
        }

        void TickAudio(float delta)
        {
            if (musicBed == null) return;
            float target = Time.unscaledTime < duckUntil ? .73f : 1;
            musicDuck = Mathf.MoveTowards(musicDuck, target, delta * (target < musicDuck ? 11 : 1.65f));
            musicBed.Tick(delta, SliderGain(volumes[1]) * .81f * musicDuck);
            ambienceBed.Tick(delta, SliderGain(volumes[3]) * .63f);
            float effectGain = SliderGain(volumes[2]) * .68f;
            foreach (var voice in effects) voice.volume = effectGain;
        }

        AudioClip LoadAudio(string key)
        {
            if (!audioClips.TryGetValue(key, out var clip))
            {
                clip = Resources.Load<AudioClip>("Audio/" + key);
                audioClips[key] = clip;
            }
            return clip;
        }

        void SetSoundscape(string music, string ambience, bool loop = true)
        {
            musicBed.Set(LoadAudio("Music/" + music), loop);
            ambienceBed.Set(ambience == null ? null : LoadAudio("Ambience/" + ambience), true);
        }

        void SetRoomAudio(RunRoom roomType)
        {
            switch (roomType)
            {
                case RunRoom.Combat:
                    string actTheme = Act == 0 ? "FrontHall" : Act == 1 ? "ProjectionRoom" : "Screen";
                    SetSoundscape(BattleInAct == BattlesPerAct - 1 ? "Boss" : actTheme,
                        Act == 0 ? "Backstage" : Act == 1 ? "Projector" : "Screen");
                    break;
                case RunRoom.Reward: SetSoundscape("Reward", "Backstage"); break;
                case RunRoom.Shop:
                case RunRoom.Event: SetSoundscape("Rooms", "Workshop"); break;
                case RunRoom.Treasure: SetSoundscape("Rooms", "Backstage"); break;
                default: SetSoundscape("Rooms", "Lobby"); break;
            }
        }

        void PlayCue(string name, float gain = 1, float pan = 0, float spacing = .045f, bool duck = false)
        {
            if (musicBed == null || volumes[2] == 0 || (!audioFocused && backgroundMute)) return;
            float now = Time.unscaledTime;
            if (lastCueTimes.TryGetValue(name, out float last) && now - last < spacing) return;
            var clip = LoadAudio("Sfx/" + name);
            if (clip == null) return;

            // Give foreground cues room by dropping excess voices during bursts.
            AudioSource voice = null;
            int playing = 0;
            foreach (var candidate in effects)
            {
                if (candidate.isPlaying) playing++;
                else if (voice == null) voice = candidate;
            }
            if (voice == null)
            {
                if (!duck) return;
                foreach (var candidate in effects)
                    if (candidate.priority == 160) { voice = candidate; break; }
                if (voice == null) return;
                voice.Stop();
            }
            lastCueTimes[name] = now;
            voice.priority = duck ? 96 : 160;
            voice.pitch = .975f + .05f * (float)audioRandom.NextDouble();
            voice.panStereo = pan;
            voice.volume = SliderGain(volumes[2]) * .68f;
            float overlapGain = 1 / Mathf.Sqrt(1 + playing * .35f);
            voice.PlayOneShot(clip, gain * overlapGain * (.94f + .06f * (float)audioRandom.NextDouble()));
            if (duck) duckUntil = Mathf.Max(duckUntil, now + .17f);
        }
    }
}

