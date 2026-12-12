using UnityEngine;

namespace Hellfire.Combat
{
    // One voice for accepted shots and one for handling cues. Retriggering replaces a voice.
    internal sealed class WeaponPresentationAudio
    {
        private readonly AudioSource _fire;
        private readonly AudioSource _handling;
        private bool _playingReload;

#if HELLFIRE_PHASE1_SMOKE
        internal int FirePlays { get; private set; }
        internal int ReloadPlays { get; private set; }
        internal int EquipPlays { get; private set; }
        internal AudioSource HandlingSource => _handling;
#endif

        internal WeaponPresentationAudio(AudioSource fire)
        {
            _fire = fire;
            var handling = new GameObject("Weapon Handling Audio");
            handling.transform.SetParent(fire.transform, false);
            _handling = handling.AddComponent<AudioSource>();
            _handling.playOnAwake = false;
            _handling.spatialBlend = 0f;
            _handling.outputAudioMixerGroup = fire.outputAudioMixerGroup;
        }

        internal void Fire(WeaponData weapon)
        {
            if (weapon == null || weapon.FireSound == null) return;
            float volume = weapon.WeaponId switch
            {
                "smg" => .46f,
                "shotgun" => .68f,
                "rifle" => .60f,
                _ => .59f
            };
            Play(_fire, weapon.FireSound, volume, 1f);
#if HELLFIRE_PHASE1_SMOKE
            FirePlays++;
#endif
        }

        internal void Reload(WeaponData weapon, float duration)
        {
            if (weapon == null || weapon.ReloadSound == null || duration <= 0f) return;
            _playingReload = true;
            Play(_handling, weapon.ReloadSound, .31f, weapon.ReloadSound.length / duration);
#if HELLFIRE_PHASE1_SMOKE
            ReloadPlays++;
#endif
        }

        internal void EndReload()
        {
            if (!_playingReload) return;
            _playingReload = false;
            _handling.Stop();
        }

        internal void Equip(WeaponData weapon)
        {
            if (weapon == null || weapon.EquipSound == null) return;
            _playingReload = false;
            Play(_handling, weapon.EquipSound, .25f, 1f);
#if HELLFIRE_PHASE1_SMOKE
            EquipPlays++;
#endif
        }

        internal void Stop()
        {
            _playingReload = false;
            _fire.Stop();
            _handling.Stop();
        }

        private static void Play(AudioSource source, AudioClip clip, float volume, float pitch)
        {
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.Play();
        }
    }
}
