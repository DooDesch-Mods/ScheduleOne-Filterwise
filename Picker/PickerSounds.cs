using System;
using System.Collections.Generic;
using Il2CppScheduleOne.Audio;
using Il2CppScheduleOne.Core.Audio;
using Il2CppScheduleOne.DevUtilities;

namespace Filterwise.Picker
{
    /// <summary>
    /// What the picker sounds like: the game's own page, tick and marker clips, at the player's effects volume.
    /// The same clips and values as Clipwise's picker, so both mods sound alike.
    /// </summary>
    internal static class PickerSounds
    {
        /// <summary>The window opening or closing.</summary>
        internal static readonly Sound Page = new("page", 0.45f, 0.05f, null, "Page flip");

        /// <summary>The pointer arriving on an item, or an item coming off the filter. Quiet, because a sweep over the
        /// grid plays several.</summary>
        internal static readonly Sound Tick = new("tick", 0.12f, 0.04f, null, "Tick 1", "Tick 2", "Tick 3");

        /// <summary>An item going onto the filter.</summary>
        internal static readonly Sound Mark = new("mark", 0.5f, 0.04f, "growing/sporesyringe/SporeSyringe_StationItem", "Marker_Remove_Cap_02");

        internal sealed class Sound
        {
            internal readonly string Name;
            internal readonly string[] Clips;
            internal readonly float Volume;
            internal readonly float PitchSpread;
            /// <summary>The game resource that holds the clip when no loaded object does.</summary>
            internal readonly string Resource;

            internal Sound(string name, float volume, float pitchSpread, string resource, params string[] clips)
            {
                Name = name;
                Volume = volume;
                PitchSpread = pitchSpread;
                Resource = resource;
                Clips = clips;
            }
        }

        /// <summary>Ticks closer together than this are dropped: a sweep across a row is a rustle, not a rattle.</summary>
        private const float TickGap = 0.045f;

        private static readonly Dictionary<string, AudioClip> Found = new(StringComparer.Ordinal);
        private static readonly HashSet<string> Warned = new(StringComparer.Ordinal);
        private static AudioSource _source;
        private static float _lastTick;
        private static int _turn;

        /// <summary>How often each sound was played, for the state command.</summary>
        internal static int Pages, Ticks, Marks;

        /// <summary>
        /// Finds every clip at once and loads its samples. Searching all loaded clips takes long enough to be felt, so
        /// it happens while the window is built and never while the pointer moves.
        /// </summary>
        internal static void Prepare()
        {
            try
            {
                var wanted = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (Sound s in new[] { Page, Tick, Mark })
                    foreach (string clip in s.Clips)
                        if (!Found.TryGetValue(clip, out AudioClip known) || known == null) wanted[clip] = s.Resource;
                if (wanted.Count == 0) return;

                var loaded = Resources.FindObjectsOfTypeAll<AudioClip>();
                for (int i = 0; loaded != null && i < loaded.Length && wanted.Count > 0; i++)
                    if (loaded[i] != null && wanted.Remove(loaded[i].name)) Found[loaded[i].name] = loaded[i];

                foreach (KeyValuePair<string, string> w in wanted)
                {
                    AudioClip clip = w.Value != null ? InResource(w.Key, w.Value) : null;
                    if (clip != null) Found[w.Key] = clip;
                    else WarnOnce(w.Key, "The game sound '" + w.Key + "' was not found, so it stays silent.");
                }
                foreach (AudioClip clip in Found.Values) if (clip != null) clip.LoadAudioData();
                Source();
            }
            catch (Exception e) { WarnOnce("prepare", "The picker's sounds could not be prepared, so it stays silent: " + e.Message); }
        }

        /// <summary>Never throws: a sound that fails must not stop the click that caused it.</summary>
        internal static void Play(Sound sound)
        {
            try
            {
                if (sound == Tick)
                {
                    if (Time.unscaledTime - _lastTick < TickGap) return;
                    _lastTick = Time.unscaledTime;
                }

                // A clip that Prepare did not find was reported there.
                if (!Found.TryGetValue(sound.Clips[_turn++ % sound.Clips.Length], out AudioClip clip) || clip == null) return;

                AudioSource source = Source();
                source.volume = Singleton<AudioManager>.InstanceExists ? Singleton<AudioManager>.Instance.GetVolume(EAudioType.FX) : 1f;
                source.pitch = UnityEngine.Random.Range(1f - sound.PitchSpread, 1f + sound.PitchSpread);
                source.PlayOneShot(clip, sound.Volume);
                if (sound == Page) Pages++;
                else if (sound == Tick) Ticks++;
                else Marks++;
            }
            catch (Exception e) { WarnOnce(sound.Name, "The '" + sound.Name + "' sound could not be played: " + e.Message); }
        }

        private static AudioClip InResource(string clipName, string resource)
        {
            GameObject holder = Resources.Load<GameObject>(resource);
            var sources = holder != null ? holder.GetComponentsInChildren<AudioSource>(true) : null;
            for (int i = 0; sources != null && i < sources.Length; i++)
                if (sources[i].clip != null && sources[i].clip.name == clipName) return sources[i].clip;
            return null;
        }

        /// <summary>A flat source of the mod's own. A bare Unity source ignores the player's sound sliders, so it is
        /// routed through the game's mixer and its volume follows the effects slider.</summary>
        private static AudioSource Source()
        {
            if (_source != null) return _source;

            var holder = new GameObject("Filterwise.PickerSounds");
            UnityEngine.Object.DontDestroyOnLoad(holder);
            _source = holder.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            if (Singleton<AudioManager>.InstanceExists) _source.outputAudioMixerGroup = Singleton<AudioManager>.Instance.MainGameMixer;
            else WarnOnce("mixer", "No audio manager, so the picker's sounds bypass the game's mixer.");
            return _source;
        }

        private static void WarnOnce(string key, string message)
        {
            if (Warned.Add(key)) Core.Log.Warning(message);
        }
    }
}
