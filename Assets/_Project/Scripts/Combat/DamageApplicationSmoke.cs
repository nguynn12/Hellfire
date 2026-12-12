#if HELLFIRE_PHASE1_SMOKE
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hellfire.Combat
{
    // Scoped to the real server shot path in the loopback smoke build.
    internal static class DamageApplicationSmoke
    {
        private static readonly bool Enabled = Environment.GetEnvironmentVariable("HF_DRESS_DAMAGE") == "1";
        private static readonly HashSet<(ulong Owner, int Seed, int Pellet)> Forwarded = new();

        internal static Sample Begin(Health target, ulong owner, int seed, int pellet, string weapon)
        {
            if (!Enabled || target == null) return null;
            bool first = Forwarded.Add((owner, seed, pellet));
            return new Sample(target, owner, seed, pellet, weapon, first);
        }

        internal sealed class Sample
        {
            private readonly Health _target;
            private readonly ulong _owner;
            private readonly int _seed, _pellet;
            private readonly string _weapon;
            private readonly bool _first;
            private readonly float _before;
            private int _writes;

            internal Sample(Health target, ulong owner, int seed, int pellet, string weapon, bool first)
            {
                _target = target;
                _owner = owner;
                _seed = seed;
                _pellet = pellet;
                _weapon = weapon;
                _first = first;
                _before = _target.CurrentHealth.Value;
                _target.CurrentHealth.OnValueChanged += CountWrite;
            }

            private void CountWrite(float previous, float current) => _writes++;

            internal void Record()
            {
                _target.CurrentHealth.OnValueChanged -= CountWrite;
                float after = _target.CurrentHealth.Value;
                bool valid = _first && _writes <= 1 && (_writes == 1 ? after < _before : after == _before);
                var line = FormattableString.Invariant($"[DAMAGE_AUDIT] owner={_owner} seed={_seed} pellet={_pellet} weapon={_weapon} target={_target.NetworkObjectId} before={_before:F3} after={after:F3} writes={_writes} repeated={!_first} valid={valid}");
                if (valid) Debug.Log(line);
                else Debug.LogError(line);
            }
        }
    }
}
#endif
