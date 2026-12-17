// Script: LoadingScreenUI.cs
// Mục đích: Màn hình loading khi GameState == Generating, spinner 360°/s, ReadyCount x/y, mẹo chơi đổi mỗi 4s, fade chuyển cảnh 0.3s-0.5s (Mục 16.4 đặc tả kỹ thuật).
// Môi trường thực thi: Client-only.

using System.Collections;
using Hellfire.Dungeon;
using Hellfire.Networking;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Hellfire.UI
{
    [DisallowMultipleComponent]
    public class LoadingScreenUI : MonoBehaviour
    {
        public static LoadingScreenUI Instance { get; private set; }

        [Header("UI Panels & Groups")]
        [SerializeField] private GameObject _loadingPanel;
        [SerializeField] private CanvasGroup _loadingCanvasGroup;
        [SerializeField] private Image _fadeOverlayImage;

        [Header("Loading Elements (Mục 16.4)")]
        [SerializeField] private RectTransform _spinnerRect;
        [SerializeField] private TextMeshProUGUI _titleText;
        [SerializeField] private TextMeshProUGUI _readyStatusText;
        [SerializeField] private TextMeshProUGUI _tipText;
        private RectTransform _progressFill;

        [Header("Tips (Mục 16.4: tối thiểu 6 mẹo tiếng Việt)")]
        private static readonly string[] GameplayTips = new string[]
        {
            "Headshots deal extra damage.",
            "Stay close to your allies. Hold E near a downed ally to revive them.",
            "Power-ups can restore health, boost speed, or grant temporary immunity.",
            "Press Tab to open the dungeon map and locate the boss.",
            "Press R to reload before entering a fight.",
            "The Hellfire Lord grows faster and summons reinforcements in his second phase.",
            "Adjust field of view, volume, and screen shake in Settings."
        };

        private int _currentTipIndex = 0;
        private float _tipTimer = 0f;
        private Coroutine _fadeCoroutine;
        private Coroutine _sceneFadeCoroutine;
        private bool _isGameManagerHooked = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoEnsureInstance()
        {
            if (Instance == null)
            {
                var existing = FindFirstObjectByType<LoadingScreenUI>();
                if (existing == null)
                {
                    var go = new GameObject("LoadingScreenCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(LoadingScreenUI));
                    var canvas = go.GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.sortingOrder = 999; // Trên cùng mọi UI khác

                    var scaler = go.GetComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920, 1080);
                    scaler.matchWidthOrHeight = 0.5f;

                    DontDestroyOnLoad(go);
                }
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            BuildUIHierarchyIfMissing();
            InfernalTheme.Paint(_loadingPanel.transform, "Loading", Color.white, false);
            var centre = new Vector2(.5f, .5f);
            var panel = _loadingPanel.transform;
            InfernalTheme.Panel(panel, 948, 272, -406, -272);
            InfernalTheme.Paint(_spinnerRect, "Sigil", Color.white, false);
            InfernalTheme.Place(_spinnerRect, centre, -808, -189, 45, 45);
            InfernalTheme.Place(_titleText.transform, centre, -444, -187, 668, 78);
            InfernalTheme.Type(_titleText, 52, InfernalTheme.Bone, true);
            InfernalTheme.Display(_titleText);
            _titleText.alignment = TextAlignmentOptions.MidlineLeft;
            InfernalTheme.Place(_readyStatusText.transform, centre, -406, -250, 850, 41);
            InfernalTheme.Type(_readyStatusText, 26, InfernalTheme.Gold, true);
            _readyStatusText.alignment = TextAlignmentOptions.MidlineLeft;
            InfernalTheme.Place(_tipText.transform, centre, -406, -354, 850, 67);
            InfernalTheme.Type(_tipText, 24, InfernalTheme.Muted);
            _tipText.alignment = TextAlignmentOptions.MidlineLeft;
            var track = InfernalTheme.Surface(panel, "LoadingProgress", InfernalTheme.DarkPanel);
            InfernalTheme.Place(track.transform, centre, -406, -291, 852, 7);
            var fill = InfernalTheme.Surface(track.transform, "ProgressFill", InfernalTheme.Gold);
            _progressFill = fill.rectTransform;
            _progressFill.anchorMin = Vector2.zero;
            _progressFill.anchorMax = Vector2.up;
            _progressFill.offsetMin = _progressFill.offsetMax = Vector2.zero;
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
            SceneManager.sceneLoaded -= HandleSceneLoaded;

            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnGameStateChanged -= HandleGameStateChanged;
            }
        }

        private void Start()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;
                HandleGameStateChanged(GameState.Lobby, GameManager.Instance.CurrentState.Value);
            }
            else
            {
                // Mặc định ẩn loading nếu đang ở MainMenu hoặc Lobby
                if (_loadingPanel != null) _loadingPanel.SetActive(false);
            }

            StartSceneFadeIn(0.3f);
        }

        private void Update()
        {
            // 2. Cập nhật mẹo chơi đổi mỗi 4 giây (Mục 16.4)
            if (_loadingPanel != null && _loadingPanel.activeSelf)
            {
                _tipTimer += Time.unscaledDeltaTime;
                if (_tipTimer >= 4.0f)
                {
                    _tipTimer = 0f;
                    _currentTipIndex = (_currentTipIndex + 1) % GameplayTips.Length;
                    if (_tipText != null)
                    {
                        _tipText.text = GameplayTips[_currentTipIndex];
                    }
                }

                // 3. Cập nhật trạng thái ReadyCount {ReadyCount}/{Tổng số người}
                UpdateReadyStatus();
            }

            // Đảm bảo gắn kết GameManager nếu GameManager vừa được spawn
            if (GameManager.Instance != null && !_isGameManagerHooked)
            {
                _isGameManagerHooked = true;
                GameManager.Instance.OnGameStateChanged += HandleGameStateChanged;
            }
        }

        private (int ready, int total, int shaderPercent) _lastReadyStatus = (-1, -1, -2);

        private void UpdateReadyStatus()
        {
            if (_readyStatusText == null) return;

            int ready = 0;
            int total = 1;

            if (DungeonManager.Instance != null)
            {
                ready = DungeonManager.Instance.ReadyCount.Value;
            }

            if (GameManager.Instance != null)
            {
                total = Mathf.Max(1, GameManager.Instance.LockedPlayerCount.Value, ready);
            }

            int shaderPercent = DungeonManager.Instance?.ShaderWarmupPercent ?? -1;
            var status = (ready, total, shaderPercent);
            if (status == _lastReadyStatus) return;
            _lastReadyStatus = status;
            _readyStatusText.text = shaderPercent >= 0
                ? $"Preparing graphics {shaderPercent}%"
                : $"Building the dungeon | {ready}/{total} ready";
            if (_progressFill != null)
            {
                float fraction = shaderPercent >= 0 ? shaderPercent * .01f : ready / (float)total;
                _progressFill.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1f);
            }
        }

        private void HandleGameStateChanged(GameState prev, GameState next)
        {
            if (next == GameState.Generating)
            {
                ShowLoading();
            }
            else if (next == GameState.Playing)
            {
                FadeOutLoading(0.5f);
            }
            else
            {
                if (_loadingPanel != null && _fadeCoroutine == null)
                {
                    _loadingPanel.SetActive(false);
                }
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            StartSceneFadeIn(0.3f);
        }

        public void ShowLoading()
        {
            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
                _fadeCoroutine = null;
            }

            if (_loadingPanel != null)
            {
                _loadingPanel.SetActive(true);
            }

            if (_loadingCanvasGroup != null)
            {
                _loadingCanvasGroup.alpha = 1f;
            }

            _tipTimer = 0f;
            _currentTipIndex = Random.Range(0, GameplayTips.Length);
            if (_tipText != null)
            {
                _tipText.text = GameplayTips[_currentTipIndex];
            }

            UpdateReadyStatus();
        }

        public void FadeOutLoading(float duration = 0.5f)
        {
            if (_loadingPanel == null || !_loadingPanel.activeSelf) return;

            if (_fadeCoroutine != null)
            {
                StopCoroutine(_fadeCoroutine);
            }
            _fadeCoroutine = StartCoroutine(FadeOutRoutine(duration));
        }

        private IEnumerator FadeOutRoutine(float duration)
        {
            float elapsed = 0f;
            float startAlpha = _loadingCanvasGroup != null ? _loadingCanvasGroup.alpha : 1f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (_loadingCanvasGroup != null)
                {
                    _loadingCanvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, t);
                }
                yield return null;
            }

            if (_loadingCanvasGroup != null)
            {
                _loadingCanvasGroup.alpha = 0f;
            }

            if (_loadingPanel != null)
            {
                _loadingPanel.SetActive(false);
            }

            _fadeCoroutine = null;
        }

        public void StartSceneFadeIn(float duration = 0.3f)
        {
            if (_fadeOverlayImage == null) return;
            if (_sceneFadeCoroutine != null) StopCoroutine(_sceneFadeCoroutine);
            _sceneFadeCoroutine = StartCoroutine(SceneFadeInRoutine(duration));
        }

        private IEnumerator SceneFadeInRoutine(float duration)
        {
            _fadeOverlayImage.gameObject.SetActive(true);
            float elapsed = 0f;
            Color color = _fadeOverlayImage.color;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = Mathf.Lerp(1f, 0f, elapsed / duration);
                _fadeOverlayImage.color = new Color(color.r, color.g, color.b, alpha);
                yield return null;
            }

            _fadeOverlayImage.color = new Color(color.r, color.g, color.b, 0f);
            _fadeOverlayImage.gameObject.SetActive(false);
            _sceneFadeCoroutine = null;
        }

        private void BuildUIHierarchyIfMissing()
        {
            if (_loadingPanel == null)
            {
                var panelObj = new GameObject("LoadingPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
                panelObj.transform.SetParent(transform, false);
                var pRect = panelObj.GetComponent<RectTransform>();
                pRect.anchorMin = Vector2.zero;
                pRect.anchorMax = Vector2.one;
                pRect.offsetMin = Vector2.zero;
                pRect.offsetMax = Vector2.zero;

                var img = panelObj.GetComponent<Image>();
                img.color = new Color(0.04f, 0.04f, 0.06f, 1f); // Nền tối hầm ngục

                _loadingCanvasGroup = panelObj.GetComponent<CanvasGroup>();
                _loadingPanel = panelObj;

                // Spinner
                var spinObj = new GameObject("Spinner", typeof(RectTransform), typeof(Image));
                spinObj.transform.SetParent(panelObj.transform, false);
                _spinnerRect = spinObj.GetComponent<RectTransform>();
                _spinnerRect.anchorMin = new Vector2(0.5f, 0.55f);
                _spinnerRect.anchorMax = new Vector2(0.5f, 0.55f);
                _spinnerRect.pivot = new Vector2(0.5f, 0.5f);
                _spinnerRect.sizeDelta = new Vector2(72f, 72f);
                _spinnerRect.anchoredPosition = Vector2.zero;

                var spinImg = spinObj.GetComponent<Image>();
                spinImg.color = new Color(1f, 0.5f, 0.1f, 0.9f); // Màu cam lửa Hellfire

                // Title Text
                var titleObj = new GameObject("TitleText", typeof(RectTransform), typeof(TextMeshProUGUI));
                titleObj.transform.SetParent(panelObj.transform, false);
                var tRect = titleObj.GetComponent<RectTransform>();
                tRect.anchorMin = new Vector2(0.5f, 0.65f);
                tRect.anchorMax = new Vector2(0.5f, 0.65f);
                tRect.sizeDelta = new Vector2(600f, 60f);
                _titleText = titleObj.GetComponent<TextMeshProUGUI>();
                _titleText.text = "HELLFIRE";
                _titleText.fontSize = 42;
                _titleText.fontStyle = FontStyles.Bold;
                _titleText.alignment = TextAlignmentOptions.Center;
                _titleText.color = new Color(1f, 0.35f, 0.1f, 1f);

                // Ready Status Text
                var readyObj = new GameObject("ReadyStatusText", typeof(RectTransform), typeof(TextMeshProUGUI));
                readyObj.transform.SetParent(panelObj.transform, false);
                var rRect = readyObj.GetComponent<RectTransform>();
                rRect.anchorMin = new Vector2(0.5f, 0.45f);
                rRect.anchorMax = new Vector2(0.5f, 0.45f);
                rRect.sizeDelta = new Vector2(600f, 40f);
                _readyStatusText = readyObj.GetComponent<TextMeshProUGUI>();
                _readyStatusText.text = "Building the dungeon | 0/1 ready";
                _readyStatusText.fontSize = 22;
                _readyStatusText.alignment = TextAlignmentOptions.Center;
                _readyStatusText.color = new Color(0.9f, 0.9f, 0.9f, 1f);

                // Tips Text (ở đáy màn hình)
                var tipObj = new GameObject("TipText", typeof(RectTransform), typeof(TextMeshProUGUI));
                tipObj.transform.SetParent(panelObj.transform, false);
                var tipRect = tipObj.GetComponent<RectTransform>();
                tipRect.anchorMin = new Vector2(0.5f, 0.15f);
                tipRect.anchorMax = new Vector2(0.5f, 0.15f);
                tipRect.sizeDelta = new Vector2(1000f, 60f);
                _tipText = tipObj.GetComponent<TextMeshProUGUI>();
                _tipText.text = GameplayTips[0];
                _tipText.fontSize = 20;
                _tipText.alignment = TextAlignmentOptions.Center;
                _tipText.color = new Color(0.75f, 0.85f, 0.95f, 0.85f);

                _loadingPanel.SetActive(false);
            }

            if (_fadeOverlayImage == null)
            {
                var fadeObj = new GameObject("FadeOverlay", typeof(RectTransform), typeof(Image));
                fadeObj.transform.SetParent(transform, false);
                var fRect = fadeObj.GetComponent<RectTransform>();
                fRect.anchorMin = Vector2.zero;
                fRect.anchorMax = Vector2.one;
                fRect.offsetMin = Vector2.zero;
                fRect.offsetMax = Vector2.zero;

                _fadeOverlayImage = fadeObj.GetComponent<Image>();
                _fadeOverlayImage.color = new Color(0f, 0f, 0f, 0f);
                _fadeOverlayImage.raycastTarget = false;
                fadeObj.SetActive(false);
            }
        }
    }
}
