#if HELLFIRE_PHASE1_SMOKE
using System;
using System.IO;
using UnityEngine;

namespace Hellfire.Networking
{
    // QA evidence from the live listener's DSP path. This filter leaves the output samples untouched.
    internal sealed class WeaponAudioCapture : MonoBehaviour
    {
        private readonly object _gate = new();
        private float[] _samples;
        private int _used;
        private int _channels;

        internal void Begin()
        {
            var buffer = new float[AudioSettings.outputSampleRate * 90 * 2];
            lock (_gate) _samples = buffer;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            lock (_gate)
            {
                if (_samples == null || (_channels != 0 && _channels != channels)) return;
                _channels = channels;
                int count = Math.Min(data.Length, _samples.Length - _used);
                Array.Copy(data, 0, _samples, _used, count);
                _used += count;
            }
        }

        internal bool Save(string path, out float peak, out int samples)
        {
            float[] buffer;
            int channels;
            lock (_gate)
            {
                buffer = _samples;
                _samples = null;
                samples = _used;
                channels = _channels;
            }
            peak = 0f;
            if (buffer == null || channels == 0 || samples == buffer.Length || samples == 0) return false;
            int rate = AudioSettings.outputSampleRate;
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write(0x46464952); // RIFF
            writer.Write(36 + samples * 2);
            writer.Write(0x45564157); // WAVE
            writer.Write(0x20746d66); // fmt
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)channels);
            writer.Write(rate);
            writer.Write(rate * channels * 2);
            writer.Write((short)(channels * 2));
            writer.Write((short)16);
            writer.Write(0x61746164); // data
            writer.Write(samples * 2);
            for (int i = 0; i < samples; i++)
            {
                peak = Mathf.Max(peak, Mathf.Abs(buffer[i]));
                writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(buffer[i], -1f, 1f) * short.MaxValue));
            }
            return peak is > .01f and < 1f && samples / (rate * channels) >= 8;
        }
    }
}
#endif
