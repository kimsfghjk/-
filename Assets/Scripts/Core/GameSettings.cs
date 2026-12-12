using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Nyangrak
{
    /// <summary>
    /// 오디오 · 그래픽 · 카메라 감도 설정을 중앙 관리하고 PlayerPrefs로 영속화한다.
    /// 런타임 API(AudioListener, SoundManager, QualitySettings, UniversalAdditionalCameraData, Screen)만
    /// 제어하므로 에디터 프로젝트 에셋(.asset)을 오염시키지 않는다.
    /// </summary>
    public static class GameSettings
    {
        public enum ShadowQualityOption
        {
            Off = 0,
            Low = 1,
            Medium = 2,
            High = 3
        }

        public enum AntiAliasingOption
        {
            Off = 0,
            FXAA = 1,
            SMAA = 2
        }

        public enum DisplayModeOption
        {
            FullScreen = 0,
            Borderless = 1,
            Windowed = 2
        }

        public readonly struct ResolutionOption
        {
            public readonly int Width;
            public readonly int Height;

            public ResolutionOption(int width, int height)
            {
                Width = width;
                Height = height;
            }

            public string Label => Width + " × " + Height;
        }

        // PlayerPrefs 키
        private const string KeyPrefix = "Nyangrak.Settings.";
        private const string KeyMasterVolume = KeyPrefix + "MasterVolume";
        private const string KeySfxVolume = KeyPrefix + "SfxVolume";
        private const string KeyMuted = KeyPrefix + "Muted";
        private const string KeyMouseSensitivity = KeyPrefix + "MouseSensitivity";
        private const string KeyQualityLevel = KeyPrefix + "QualityLevel";
        private const string KeyShadowQuality = KeyPrefix + "ShadowQuality";
        private const string KeyAntiAliasing = KeyPrefix + "AntiAliasing";
        private const string KeyPostProcessing = KeyPrefix + "PostProcessing";
        private const string KeyDisplayMode = KeyPrefix + "DisplayMode";
        private const string KeyResolutionWidth = KeyPrefix + "ResWidth";
        private const string KeyResolutionHeight = KeyPrefix + "ResHeight";
        private const string KeyVSync = KeyPrefix + "VSync";
        private const string KeyTargetFpsIndex = KeyPrefix + "TargetFpsIndex";

        // 기본값
        public const float DefaultMasterVolume = 0.85f;
        public const float DefaultSfxVolume = 1.0f;
        public const bool DefaultMuted = false;
        public const float DefaultMouseSensitivity = 1.0f;
        public const float MinMouseSensitivity = 0.4f;
        public const float MaxMouseSensitivity = 2.5f;
        public const ShadowQualityOption DefaultShadowQuality = ShadowQualityOption.High;
        public const AntiAliasingOption DefaultAntiAliasing = AntiAliasingOption.FXAA;
        public const bool DefaultPostProcessing = true;
        public const DisplayModeOption DefaultDisplayMode = DisplayModeOption.Borderless;
        public const bool DefaultVSync = true;
        public const int DefaultTargetFpsIndex = 3; // 무제한 (-1)

        public static readonly int[] FpsCapValues = { 60, 120, 144, -1 };
        public static readonly string[] FpsCapLabels = { "60 FPS", "120 FPS", "144 FPS", "무제한" };

        private static bool _loaded;
        private static bool _sceneHookRegistered;
        private static List<ResolutionOption> _resolutions;

        public static float MasterVolume { get; private set; } = DefaultMasterVolume;
        public static float SfxVolume { get; private set; } = DefaultSfxVolume;
        public static bool IsMuted { get; private set; } = DefaultMuted;
        public static float MouseSensitivityScale { get; private set; } = DefaultMouseSensitivity;
        public static int QualityLevelIndex { get; private set; }
        public static ShadowQualityOption ShadowQuality { get; private set; } = DefaultShadowQuality;
        public static AntiAliasingOption AntiAliasing { get; private set; } = DefaultAntiAliasing;
        public static bool PostProcessingEnabled { get; private set; } = DefaultPostProcessing;
        public static DisplayModeOption DisplayMode { get; private set; } = DefaultDisplayMode;
        public static int ResolutionIndex { get; private set; }
        public static bool VSyncEnabled { get; private set; } = DefaultVSync;
        public static int TargetFpsIndex { get; private set; } = DefaultTargetFpsIndex;

        public static event Action OnSettingsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            if (_sceneHookRegistered)
            {
                SceneManager.sceneLoaded -= HandleSceneLoaded;
                _sceneHookRegistered = false;
            }

            _loaded = false;
            _resolutions = null;
            OnSettingsChanged = null;
            MasterVolume = DefaultMasterVolume;
            SfxVolume = DefaultSfxVolume;
            IsMuted = DefaultMuted;
            MouseSensitivityScale = DefaultMouseSensitivity;
            QualityLevelIndex = 0;
            ShadowQuality = DefaultShadowQuality;
            AntiAliasing = DefaultAntiAliasing;
            PostProcessingEnabled = DefaultPostProcessing;
            DisplayMode = DefaultDisplayMode;
            ResolutionIndex = 0;
            VSyncEnabled = DefaultVSync;
            TargetFpsIndex = DefaultTargetFpsIndex;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializeOnBoot()
        {
            EnsureLoaded();
            ApplyAll(applyDisplayResolution: false);

            if (!_sceneHookRegistered)
            {
                SceneManager.sceneLoaded += HandleSceneLoaded;
                _sceneHookRegistered = true;
            }
        }

        private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyAudio();
            ApplyCameraGraphics();
        }

        public static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;

            BuildResolutionList();

            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMasterVolume, DefaultMasterVolume));
            SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeySfxVolume, DefaultSfxVolume));
            IsMuted = PlayerPrefs.GetInt(KeyMuted, DefaultMuted ? 1 : 0) != 0;
            MouseSensitivityScale = Mathf.Clamp(
                PlayerPrefs.GetFloat(KeyMouseSensitivity, DefaultMouseSensitivity),
                MinMouseSensitivity, MaxMouseSensitivity);

            int maxQuality = Mathf.Max(0, QualitySettings.names.Length - 1);
            int defaultQuality = maxQuality; // PC(최상 품질) 기본
            QualityLevelIndex = Mathf.Clamp(PlayerPrefs.GetInt(KeyQualityLevel, defaultQuality), 0, maxQuality);

            ShadowQuality = (ShadowQualityOption)Mathf.Clamp(
                PlayerPrefs.GetInt(KeyShadowQuality, (int)DefaultShadowQuality), 0, 3);
            AntiAliasing = (AntiAliasingOption)Mathf.Clamp(
                PlayerPrefs.GetInt(KeyAntiAliasing, (int)DefaultAntiAliasing), 0, 2);
            PostProcessingEnabled = PlayerPrefs.GetInt(KeyPostProcessing, DefaultPostProcessing ? 1 : 0) != 0;
            DisplayMode = (DisplayModeOption)Mathf.Clamp(
                PlayerPrefs.GetInt(KeyDisplayMode, (int)DefaultDisplayMode), 0, 2);

            int savedW = PlayerPrefs.GetInt(KeyResolutionWidth, Screen.currentResolution.width);
            int savedH = PlayerPrefs.GetInt(KeyResolutionHeight, Screen.currentResolution.height);
            ResolutionIndex = FindClosestResolutionIndex(savedW, savedH);

            VSyncEnabled = PlayerPrefs.GetInt(KeyVSync, DefaultVSync ? 1 : 0) != 0;
            TargetFpsIndex = Mathf.Clamp(
                PlayerPrefs.GetInt(KeyTargetFpsIndex, DefaultTargetFpsIndex), 0, FpsCapValues.Length - 1);
        }

        public static IReadOnlyList<ResolutionOption> AvailableResolutions
        {
            get
            {
                EnsureLoaded();
                return _resolutions;
            }
        }

        public static string CurrentQualityLabel
        {
            get
            {
                EnsureLoaded();
                string[] names = QualitySettings.names;
                if (names == null || names.Length == 0) return "기본";
                int idx = Mathf.Clamp(QualityLevelIndex, 0, names.Length - 1);
                string raw = names[idx];
                if (raw.Equals("Mobile", StringComparison.OrdinalIgnoreCase)) return "낮음 (모바일)";
                if (raw.Equals("PC", StringComparison.OrdinalIgnoreCase)) return "높음 (PC)";
                return raw;
            }
        }

        public static string CurrentShadowLabel => ShadowQuality switch
        {
            ShadowQualityOption.Off => "끄기",
            ShadowQualityOption.Low => "낮음",
            ShadowQualityOption.Medium => "보통",
            _ => "높음"
        };

        public static string CurrentAntiAliasingLabel => AntiAliasing switch
        {
            AntiAliasingOption.Off => "끄기",
            AntiAliasingOption.FXAA => "FXAA",
            _ => "SMAA"
        };

        public static string CurrentDisplayModeLabel => DisplayMode switch
        {
            DisplayModeOption.FullScreen => "전체 화면",
            DisplayModeOption.Borderless => "테두리 없는 창",
            _ => "창 모드"
        };

        public static string CurrentResolutionLabel
        {
            get
            {
                EnsureLoaded();
                if (_resolutions == null || _resolutions.Count == 0) return Screen.width + " × " + Screen.height;
                int idx = Mathf.Clamp(ResolutionIndex, 0, _resolutions.Count - 1);
                return _resolutions[idx].Label;
            }
        }

        public static string CurrentFpsCapLabel
        {
            get
            {
                EnsureLoaded();
                int idx = Mathf.Clamp(TargetFpsIndex, 0, FpsCapLabels.Length - 1);
                return FpsCapLabels[idx];
            }
        }

        // ── Audio ──

        public static void SetMasterVolume(float value)
        {
            EnsureLoaded();
            MasterVolume = Mathf.Clamp01(value);
            if (MasterVolume > 0.001f && IsMuted) IsMuted = false;
            ApplyAudio();
            SaveAndNotify();
        }

        public static void SetSfxVolume(float value)
        {
            EnsureLoaded();
            SfxVolume = Mathf.Clamp01(value);
            ApplyAudio();
            SaveAndNotify();
        }

        public static void SetMuted(bool muted)
        {
            EnsureLoaded();
            IsMuted = muted;
            ApplyAudio();
            SaveAndNotify();
        }

        // ── Controls ──

        public static void SetMouseSensitivityScale(float scale)
        {
            EnsureLoaded();
            MouseSensitivityScale = Mathf.Clamp(scale, MinMouseSensitivity, MaxMouseSensitivity);
            SaveAndNotify();
        }

        // ── Graphics ──

        public static void StepQualityLevel(int delta)
        {
            EnsureLoaded();
            int count = QualitySettings.names != null ? QualitySettings.names.Length : 0;
            if (count <= 1) return;
            QualityLevelIndex = (QualityLevelIndex + delta % count + count) % count;
            ApplyQualityAndShadows();
            SaveAndNotify();
        }

        public static void StepShadowQuality(int delta)
        {
            EnsureLoaded();
            const int count = 4;
            int next = ((int)ShadowQuality + delta % count + count) % count;
            ShadowQuality = (ShadowQualityOption)next;
            ApplyQualityAndShadows();
            SaveAndNotify();
        }

        public static void StepAntiAliasing(int delta)
        {
            EnsureLoaded();
            const int count = 3;
            int next = ((int)AntiAliasing + delta % count + count) % count;
            AntiAliasing = (AntiAliasingOption)next;
            ApplyCameraGraphics();
            SaveAndNotify();
        }

        public static void SetPostProcessing(bool enabled)
        {
            EnsureLoaded();
            PostProcessingEnabled = enabled;
            ApplyCameraGraphics();
            SaveAndNotify();
        }

        public static void StepDisplayMode(int delta)
        {
            EnsureLoaded();
            const int count = 3;
            int next = ((int)DisplayMode + delta % count + count) % count;
            DisplayMode = (DisplayModeOption)next;
            ApplyDisplaySettings();
            SaveAndNotify();
        }

        public static void StepResolution(int delta)
        {
            EnsureLoaded();
            if (_resolutions == null || _resolutions.Count <= 1) return;
            int count = _resolutions.Count;
            ResolutionIndex = (ResolutionIndex + delta % count + count) % count;
            ApplyDisplaySettings();
            SaveAndNotify();
        }

        public static void SetVSync(bool enabled)
        {
            EnsureLoaded();
            VSyncEnabled = enabled;
            ApplyFramePacing();
            SaveAndNotify();
        }

        public static void StepTargetFps(int delta)
        {
            EnsureLoaded();
            int count = FpsCapValues.Length;
            TargetFpsIndex = (TargetFpsIndex + delta % count + count) % count;
            ApplyFramePacing();
            SaveAndNotify();
        }

        public static void ResetToDefaults()
        {
            EnsureLoaded();
            MasterVolume = DefaultMasterVolume;
            SfxVolume = DefaultSfxVolume;
            IsMuted = DefaultMuted;
            MouseSensitivityScale = DefaultMouseSensitivity;
            QualityLevelIndex = Mathf.Max(0, QualitySettings.names.Length - 1);
            ShadowQuality = DefaultShadowQuality;
            AntiAliasing = DefaultAntiAliasing;
            PostProcessingEnabled = DefaultPostProcessing;
            DisplayMode = DefaultDisplayMode;
            ResolutionIndex = FindClosestResolutionIndex(Screen.currentResolution.width, Screen.currentResolution.height);
            VSyncEnabled = DefaultVSync;
            TargetFpsIndex = DefaultTargetFpsIndex;

            ApplyAll(applyDisplayResolution: true);
            SaveAndNotify();
        }

        // ── Apply Helpers ──

        public static void ApplyAll(bool applyDisplayResolution)
        {
            EnsureLoaded();
            ApplyAudio();
            ApplyQualityAndShadows();
            ApplyCameraGraphics();
            ApplyFramePacing();
            if (applyDisplayResolution)
            {
                ApplyDisplaySettings();
            }
        }

        public static void ApplyAudio()
        {
            float effectiveMaster = IsMuted ? 0f : MasterVolume;
            AudioListener.volume = effectiveMaster;

            if (SoundManager.Instance != null)
            {
                // AudioListener.volume이 전체 볼륨을 제어하므로 SoundManager.masterVolume은 1로 유지해 이중 감쇠를 방지한다.
                SoundManager.Instance.masterVolume = 1f;
                SoundManager.Instance.sfxVolume = SfxVolume;
            }
        }

        private static void ApplyQualityAndShadows()
        {
            int count = QualitySettings.names != null ? QualitySettings.names.Length : 0;
            if (count > 0)
            {
                int clamped = Mathf.Clamp(QualityLevelIndex, 0, count - 1);
                if (QualitySettings.GetQualityLevel() != clamped)
                {
                    QualitySettings.SetQualityLevel(clamped, true);
                }
            }

            switch (ShadowQuality)
            {
                case ShadowQualityOption.Off:
                    QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
                    break;
                case ShadowQualityOption.Low:
                    QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
                    QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Low;
                    break;
                case ShadowQualityOption.Medium:
                    QualitySettings.shadows = UnityEngine.ShadowQuality.All;
                    QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Medium;
                    break;
                default:
                    QualitySettings.shadows = UnityEngine.ShadowQuality.All;
                    QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
                    break;
            }

            // QualitySettings.SetQualityLevel이 vSyncCount를 덮어쓸 수 있으므로 프레임 페이싱을 다시 적용한다.
            ApplyFramePacing();
        }

        public static void ApplyCameraGraphics()
        {
            AntialiasingMode aaMode = AntiAliasing switch
            {
                AntiAliasingOption.Off => AntialiasingMode.None,
                AntiAliasingOption.FXAA => AntialiasingMode.FastApproximateAntialiasing,
                _ => AntialiasingMode.SubpixelMorphologicalAntiAliasing
            };

            Camera[] cameras = UnityEngine.Object.FindObjectsByType<Camera>();
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera cam = cameras[i];
                if (cam == null) continue;
                UniversalAdditionalCameraData data = cam.GetComponent<UniversalAdditionalCameraData>();
                if (data == null) continue;

                data.renderPostProcessing = PostProcessingEnabled;
                data.antialiasing = aaMode;
            }
        }

        private static void ApplyFramePacing()
        {
            QualitySettings.vSyncCount = VSyncEnabled ? 1 : 0;
            int idx = Mathf.Clamp(TargetFpsIndex, 0, FpsCapValues.Length - 1);
            Application.targetFrameRate = FpsCapValues[idx];
        }

        private static void ApplyDisplaySettings()
        {
            FullScreenMode mode = DisplayMode switch
            {
                DisplayModeOption.FullScreen => FullScreenMode.ExclusiveFullScreen,
                DisplayModeOption.Borderless => FullScreenMode.FullScreenWindow,
                _ => FullScreenMode.Windowed
            };

            if (_resolutions != null && _resolutions.Count > 0)
            {
                int idx = Mathf.Clamp(ResolutionIndex, 0, _resolutions.Count - 1);
                ResolutionOption res = _resolutions[idx];
                Screen.SetResolution(res.Width, res.Height, mode);
            }
            else
            {
                Screen.fullScreenMode = mode;
            }
        }

        private static void SaveAndNotify()
        {
            PlayerPrefs.SetFloat(KeyMasterVolume, MasterVolume);
            PlayerPrefs.SetFloat(KeySfxVolume, SfxVolume);
            PlayerPrefs.SetInt(KeyMuted, IsMuted ? 1 : 0);
            PlayerPrefs.SetFloat(KeyMouseSensitivity, MouseSensitivityScale);
            PlayerPrefs.SetInt(KeyQualityLevel, QualityLevelIndex);
            PlayerPrefs.SetInt(KeyShadowQuality, (int)ShadowQuality);
            PlayerPrefs.SetInt(KeyAntiAliasing, (int)AntiAliasing);
            PlayerPrefs.SetInt(KeyPostProcessing, PostProcessingEnabled ? 1 : 0);
            PlayerPrefs.SetInt(KeyDisplayMode, (int)DisplayMode);
            if (_resolutions != null && _resolutions.Count > 0)
            {
                int idx = Mathf.Clamp(ResolutionIndex, 0, _resolutions.Count - 1);
                PlayerPrefs.SetInt(KeyResolutionWidth, _resolutions[idx].Width);
                PlayerPrefs.SetInt(KeyResolutionHeight, _resolutions[idx].Height);
            }
            PlayerPrefs.SetInt(KeyVSync, VSyncEnabled ? 1 : 0);
            PlayerPrefs.SetInt(KeyTargetFpsIndex, TargetFpsIndex);
            PlayerPrefs.Save();

            OnSettingsChanged?.Invoke();
        }

        private static void BuildResolutionList()
        {
            _resolutions = new List<ResolutionOption>(16);
            Resolution[] native = Screen.resolutions;

            if (native != null && native.Length > 0)
            {
                HashSet<long> seen = new HashSet<long>();
                for (int i = 0; i < native.Length; i++)
                {
                    int w = native[i].width;
                    int h = native[i].height;
                    if (w < 800 || h < 600) continue;
                    long key = ((long)w << 32) | (uint)h;
                    if (seen.Add(key))
                    {
                        _resolutions.Add(new ResolutionOption(w, h));
                    }
                }
            }

            if (_resolutions.Count == 0)
            {
                _resolutions.Add(new ResolutionOption(Mathf.Max(1280, Screen.width), Mathf.Max(720, Screen.height)));
            }

            // 높은 해상도부터 보기 쉽게 정렬
            _resolutions.Sort((a, b) =>
            {
                int cmp = b.Width.CompareTo(a.Width);
                return cmp != 0 ? cmp : b.Height.CompareTo(a.Height);
            });
        }

        private static int FindClosestResolutionIndex(int width, int height)
        {
            if (_resolutions == null || _resolutions.Count == 0) return 0;

            int bestIdx = 0;
            long bestScore = long.MaxValue;
            for (int i = 0; i < _resolutions.Count; i++)
            {
                long dw = _resolutions[i].Width - width;
                long dh = _resolutions[i].Height - height;
                long score = dw * dw + dh * dh;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }
    }
}
