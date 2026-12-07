// Script: GameSettings.cs
// Mục đích: Quản lý thiết lập trò chơi (FOV, Âm lượng tổng, Giảm rung màn hình, Độ nhạy chuột) (Mục 16.9 đặc tả kỹ thuật).
// Môi trường thực thi: Client-only.

using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Hellfire.Player
{
    public enum EnvironmentVfxQuality { Off, Low, High }

    public static class GameSettings
    {
        public const string KeyFOV = "FieldOfView";
        public const string KeyMasterVolume = "MasterVolume";
        public const string KeyReduceScreenShake = "ReduceScreenShake";
        public const string KeyMouseSensitivity = "MouseSensitivity";
        private const string KeyEnvironmentVfx = "EnvironmentVfxQuality";
        private const string KeyGraphicsProfile = "GraphicsProfile";
        private const string PerformanceProfile = "Mobile";
        private const string StandardProfile = "PC";
        private const float MacPerformanceRenderScale = .70f;
        private const int MacPerformanceDefaultMaxMemoryMb = 8192;

        public static bool CanSwitchGraphicsProfile =>
            Array.IndexOf(QualitySettings.names, PerformanceProfile) >= 0 &&
            Array.IndexOf(QualitySettings.names, StandardProfile) >= 0;

        public static bool UsesPerformanceProfile =>
            QualitySettings.GetQualityLevel() == Array.IndexOf(QualitySettings.names, PerformanceProfile);
        public const EnvironmentVfxQuality DefaultEnvironmentVfx = EnvironmentVfxQuality.Low;

        public const float DefaultFOV = 90.0f;
        public const float MinFOV = 70.0f;
        public const float MaxFOV = 110.0f;

        public const float DefaultVolume = 1.0f;
        public const float DefaultSensitivity = 2.0f;

        private static bool _initialized = false;
        private static float _fieldOfView = DefaultFOV;
        private static float _masterVolume = DefaultVolume;
        private static bool _reduceScreenShake = false;
        private static float _mouseSensitivity = DefaultSensitivity;
        private static EnvironmentVfxQuality _environmentVfx;

        public static event Action<float> OnFOVChanged;
        public static event Action<float> OnMasterVolumeChanged;
        public static event Action<bool> OnReduceScreenShakeChanged;

        public static float FieldOfView
        {
            get
            {
                EnsureInitialized();
                return _fieldOfView;
            }
        }

        public static float MasterVolume
        {
            get
            {
                EnsureInitialized();
                return _masterVolume;
            }
        }

        public static bool ReduceScreenShake
        {
            get
            {
                EnsureInitialized();
                return _reduceScreenShake;
            }
        }

        public static float MouseSensitivity
        {
            get
            {
                EnsureInitialized();
                return _mouseSensitivity;
            }
        }

        public static EnvironmentVfxQuality EnvironmentVfx
        {
            get
            {
                EnsureInitialized();
                return _environmentVfx;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _fieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat(KeyFOV, DefaultFOV), MinFOV, MaxFOV);
            _masterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMasterVolume, DefaultVolume));
            _reduceScreenShake = PlayerPrefs.GetInt(KeyReduceScreenShake, 0) == 1;
            _mouseSensitivity = Mathf.Max(0.1f, PlayerPrefs.GetFloat(KeyMouseSensitivity, DefaultSensitivity));
            int vfx = PlayerPrefs.GetInt(KeyEnvironmentVfx, (int)DefaultEnvironmentVfx);
            _environmentVfx = vfx >= 0 && vfx <= (int)EnvironmentVfxQuality.High ? (EnvironmentVfxQuality)vfx : DefaultEnvironmentVfx;

            AudioListener.volume = _masterVolume;
            // Keep the saved profile. Start unconfigured low-memory Macs on the lighter pipeline.
            bool preferPerformance = Application.platform == RuntimePlatform.OSXPlayer &&
                SystemInfo.systemMemorySize is > 0 and <= MacPerformanceDefaultMaxMemoryMb;
            string graphicsProfile = PlayerPrefs.GetString(KeyGraphicsProfile,
                preferPerformance ? PerformanceProfile : string.Empty);
            int quality = Array.IndexOf(QualitySettings.names, graphicsProfile);
            if (quality >= 0 && quality != QualitySettings.GetQualityLevel())
                QualitySettings.SetQualityLevel(quality);
            ApplyPlatformRenderScale();
        }

        public static void SetPerformanceProfile(bool performance)
        {
            string profile = performance ? PerformanceProfile : StandardProfile;
            int quality = Array.IndexOf(QualitySettings.names, profile);
            if (quality < 0) return;
            QualitySettings.SetQualityLevel(quality);
            ApplyPlatformRenderScale();
            PlayerPrefs.SetString(KeyGraphicsProfile, profile);
            PlayerPrefs.Save();
        }

        internal static void ApplyPlatformRenderScale()
        {
            // The two profiles use separate assets. Adjust the runtime instance on macOS Player.
            if (Application.platform != RuntimePlatform.OSXPlayer || !UsesPerformanceProfile) return;
            if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset pipeline &&
                pipeline.renderScale > MacPerformanceRenderScale)
                pipeline.renderScale = MacPerformanceRenderScale;
        }

        public static void SetFOV(float value)
        {
            EnsureInitialized();
            _fieldOfView = Mathf.Clamp(value, MinFOV, MaxFOV);
            PlayerPrefs.SetFloat(KeyFOV, _fieldOfView);
            PlayerPrefs.Save();
            OnFOVChanged?.Invoke(_fieldOfView);
        }

        public static void SetMasterVolume(float value)
        {
            EnsureInitialized();
            _masterVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(KeyMasterVolume, _masterVolume);
            PlayerPrefs.Save();
            AudioListener.volume = _masterVolume;
            OnMasterVolumeChanged?.Invoke(_masterVolume);
        }

        public static void SetReduceScreenShake(bool value)
        {
            EnsureInitialized();
            _reduceScreenShake = value;
            PlayerPrefs.SetInt(KeyReduceScreenShake, _reduceScreenShake ? 1 : 0);
            PlayerPrefs.Save();
            OnReduceScreenShakeChanged?.Invoke(_reduceScreenShake);
        }

        public static void SetMouseSensitivity(float value)
        {
            EnsureInitialized();
            _mouseSensitivity = Mathf.Max(0.1f, value);
            PlayerPrefs.SetFloat(KeyMouseSensitivity, _mouseSensitivity);
            PlayerPrefs.Save();
        }

        public static void SetEnvironmentVfx(EnvironmentVfxQuality value)
        {
            EnsureInitialized();
            _environmentVfx = value;
            PlayerPrefs.SetInt(KeyEnvironmentVfx, (int)value);
            PlayerPrefs.Save();
        }
    }
}
