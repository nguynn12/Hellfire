// Script: UIHudRoot.cs
// Mục đích: Bộ điều phối trung tâm cho Master Prefab UI_HUD.prefab.
//           Tự đảm bảo EventSystem, quản lý vòng đời & hiển thị độc quyền giữa PlayerHUD, TabStatusHUD,
//           ShrineChoiceModal và WeaponChoiceModal trên mọi Scene (Offline & LAN) mà không cần gán tay.
// Môi trường thực thi: Client-only (Zero-GC).

using Hellfire.Items;
using Hellfire.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Hellfire.UI
{
    [DefaultExecutionOrder(-500)]
    [DisallowMultipleComponent]
    public sealed class UIHudRoot : MonoBehaviour
    {
        public static UIHudRoot Instance { get; private set; }

        [Header("Nested HUD & Modal References")]
        [SerializeField] private PlayerHUD _playerHud;
        [SerializeField] private GameplayHUD _gameplayHud;
        [SerializeField] private CanvasGroup _playerHudCanvasGroup;
        [SerializeField] private TabStatusHUD _tabStatusHud;
        [SerializeField] private ShrineChoiceModalUI _shrineChoiceModal;
        [SerializeField] private ShrineChoiceModalUI _weaponChoiceModal;

        [Header("Cursor Relock")]
        [SerializeField] private int _relockCursorFrames = 3;

        private bool _playerHudHidden;
        private bool _playerHudVisibilityInitialized;
        private int _pendingRelockFrames;

        public PlayerHUD PlayerHud => _playerHud;
        public GameplayHUD GameplayHud => _gameplayHud;
        public CanvasGroup PlayerHudCanvasGroup => _playerHudCanvasGroup;
        public TabStatusHUD TabStatusHud => _tabStatusHud;
        public ShrineChoiceModalUI ShrineChoiceModal => _shrineChoiceModal;
        public ShrineChoiceModalUI WeaponChoiceModal => _weaponChoiceModal;

        /// <summary>
        /// Kiểm tra có bất kỳ modal nâng cấp (Tế Đàn / Bàn Vũ Khí) nào đang mở không.
        /// </summary>
        public bool IsAnyChoiceModalOpen =>
            (_shrineChoiceModal != null && _shrineChoiceModal.IsOpen) ||
            (_weaponChoiceModal != null && _weaponChoiceModal.IsOpen) ||
            (ShrineChoiceModalUI.Instance != null && ShrineChoiceModalUI.Instance.IsOpen);

        /// <summary>
        /// Thuộc tính dùng chung cho WeaponController và PlayerMovement:
        /// trả về true khi bất kỳ bảng chặn input nào (Shrine, WeaponChoice, TabStatus, Pause) đang mở.
        /// </summary>
        public bool IsAnyBlockingModalOpen =>
            IsAnyChoiceModalOpen ||
            TabStatusHUD.IsOpen ||
            (_gameplayHud != null && _gameplayHud.IsPaused);

        /// <summary>
        /// Kiểm tra nhanh toàn cục (an toàn ngay cả khi scene chưa đặt UI_HUD).
        /// </summary>
        public static bool IsAnyModalOpen =>
            (Instance != null && Instance.IsAnyBlockingModalOpen) ||
            TabStatusHUD.IsOpen ||
            (ShrineChoiceModalUI.Instance != null && ShrineChoiceModalUI.Instance.IsOpen) ||
            (GameplayHUD.Instance != null && GameplayHUD.Instance.IsPaused);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning($"[UIHudRoot] Phát hiện trùng lặp UI_HUD trên '{gameObject.name}', giữ nguyên bản hợp lệ '{Instance.gameObject.name}' và tắt bản thừa.");
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }

            Instance = this;
            AutoResolveChildren();
            EnsureEventSystem();
            InitializeChildStates();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void LateUpdate()
        {
            RefreshPlayerHudVisibility();

            if (_pendingRelockFrames > 0)
            {
                if (IsAnyBlockingModalOpen)
                {
                    _pendingRelockFrames = 0;
                }
                else if (Application.isFocused)
                {
                    ApplyCursorLockedImmediate();
                    _pendingRelockFrames--;
                }
            }
        }

        /// <summary>
        /// Gọi tập trung khi bất kỳ modal nào (WeaponChoiceModal, ShrineChoiceModal, TabStatusHUD, Pause) vừa đóng:
        /// xóa focus UI, hiện lại PlayerHUD và khóa hoặc giữ nguyên con trỏ chuột theo lockCursorAfterClose (Zero-GC).
        /// </summary>
        public void OnModalClosed(bool lockCursorAfterClose = true)
        {
            RefreshPlayerHudVisibility();

            if (IsAnyBlockingModalOpen)
            {
                return;
            }

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            if (lockCursorAfterClose)
            {
                ApplyCursorLockedImmediate();
                if (_relockCursorFrames > 0)
                {
                    _pendingRelockFrames = Mathf.Max(_pendingRelockFrames, _relockCursorFrames);
                }
            }
            else
            {
                _pendingRelockFrames = 0;
                ApplyCursorUnlockedImmediate();
            }
        }

        /// <summary>
        /// Điều phối tập trung trạng thái con trỏ chuột: không bao giờ khóa chuột nếu vẫn còn modal đang mở.
        /// </summary>
        public static void RequestCursorState(bool lockCursor)
        {
            if (lockCursor && IsAnyModalOpen)
            {
                ApplyCursorUnlockedImmediate();
                return;
            }

            if (lockCursor)
            {
                if (Instance != null) Instance.OnModalClosed(true);
                else ApplyCursorLockedImmediate();
            }
            else
            {
                ApplyCursorUnlockedImmediate();
            }
        }

        private static void ApplyCursorLockedImmediate()
        {
            if (PlayerMovement.LocalInstance != null)
            {
                PlayerMovement.LocalInstance.SetCursorLock(true);
            }
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private static void ApplyCursorUnlockedImmediate()
        {
            if (PlayerMovement.LocalInstance != null)
            {
                PlayerMovement.LocalInstance.SetCursorLock(false);
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        /// <summary>
        /// Đồng bộ tức thì trạng thái hiển thị của PlayerHUD qua CanvasGroup (Zero-GC, không tắt GameObject).
        /// Ẩn hoàn toàn PlayerHUD khi bất kỳ modal chặn input nào đang mở và hiện lại ngay khi tất cả đã đóng.
        /// </summary>
        public void RefreshPlayerHudVisibility()
        {
            if (_playerHudCanvasGroup == null) return;

            bool shouldHide = IsAnyBlockingModalOpen;
            if (_playerHudVisibilityInitialized && _playerHudHidden == shouldHide)
            {
                return;
            }

            _playerHudVisibilityInitialized = true;
            _playerHudHidden = shouldHide;
            _playerHudCanvasGroup.alpha = shouldHide ? 0f : 1f;
            _playerHudCanvasGroup.interactable = !shouldHide;
            _playerHudCanvasGroup.blocksRaycasts = !shouldHide;
        }

        private void AutoResolveChildren()
        {
            if (_playerHud == null) _playerHud = GetComponentInChildren<PlayerHUD>(true);
            if (_gameplayHud == null) _gameplayHud = GetComponentInChildren<GameplayHUD>(true);
            if (_playerHudCanvasGroup == null && _playerHud != null)
            {
                _playerHudCanvasGroup = _playerHud.GetComponent<CanvasGroup>();
            }
            if (_tabStatusHud == null) _tabStatusHud = GetComponentInChildren<TabStatusHUD>(true);

            if (_shrineChoiceModal == null || _weaponChoiceModal == null)
            {
                var modals = GetComponentsInChildren<ShrineChoiceModalUI>(true);
                for (int i = 0; i < modals.Length; i++)
                {
                    var m = modals[i];
                    if (m == null) continue;
                    bool isWeaponModal = m.gameObject.name.IndexOf("Weapon", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isWeaponModal && _weaponChoiceModal == null)
                    {
                        _weaponChoiceModal = m;
                    }
                    else if (!isWeaponModal && _shrineChoiceModal == null)
                    {
                        _shrineChoiceModal = m;
                    }
                }
            }
        }

        /// <summary>
        /// Đảm bảo scene luôn có đúng 1 EventSystem (kèm InputSystemUIInputModule & SafeEventSystem).
        /// </summary>
        private void EnsureEventSystem()
        {
            if (EventSystem.current != null && EventSystem.current.enabled)
            {
                return;
            }

            var existing = FindAnyObjectByType<EventSystem>(FindObjectsInactive.Exclude);
            if (existing != null && existing.enabled)
            {
                return;
            }

            var esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
            esObj.AddComponent<InputSystemUIInputModule>();
            esObj.AddComponent<SafeEventSystem>();
        }

        /// <summary>
        /// Chuẩn hóa trạng thái Active ban đầu cho các Nested Prefab con để không mất sự kiện / phím tắt.
        /// </summary>
        private void InitializeChildStates()
        {
            if (_playerHud != null && !_playerHud.gameObject.activeSelf)
            {
                _playerHud.gameObject.SetActive(true);
            }

            if (_playerHudCanvasGroup != null)
            {
                _playerHudCanvasGroup.alpha = 1f;
                _playerHudCanvasGroup.interactable = true;
                _playerHudCanvasGroup.blocksRaycasts = true;
            }

            if (_tabStatusHud != null)
            {
                _tabStatusHud.SetPlayerHudCanvasGroup(_playerHudCanvasGroup);
                if (!_tabStatusHud.gameObject.activeSelf)
                {
                    _tabStatusHud.gameObject.SetActive(true);
                }
            }

            // Đánh dấu cả 2 modal được UIHudRoot quản lý để không tự Destroy lẫn nhau khi cùng active
            if (_shrineChoiceModal != null)
            {
                _shrineChoiceModal.SetManagedByHudRoot(true);
            }

            if (_weaponChoiceModal != null)
            {
                _weaponChoiceModal.SetManagedByHudRoot(true);
            }

            _playerHudVisibilityInitialized = false;
            RefreshPlayerHudVisibility();
        }

        /// <summary>
        /// Trả về modal nâng cấp phù hợp theo loại Tế Đàn / Bàn Vũ Khí (tự kích hoạt nếu đang ẩn).
        /// </summary>
        public ShrineChoiceModalUI GetChoiceModal(ShrineType shrineType)
        {
            ShrineChoiceModalUI target = shrineType == ShrineType.WeaponModifierShrine
                ? (_weaponChoiceModal != null ? _weaponChoiceModal : _shrineChoiceModal)
                : (_shrineChoiceModal != null ? _shrineChoiceModal : _weaponChoiceModal);

            if (target == null) return null;

            target.SetManagedByHudRoot(true);
            if (!target.gameObject.activeSelf)
            {
                target.gameObject.SetActive(true);
            }

            return target;
        }

        /// <summary>
        /// Chỉ cho phép mở TabStatusHUD khi không có modal Tế Đàn / Vũ Khí / Pause nào đang mở.
        /// </summary>
        public bool CanOpenTabStatus()
        {
            return !IsAnyChoiceModalOpen && (_gameplayHud == null || !_gameplayHud.IsPaused);
        }

        /// <summary>
        /// Chỉ cho phép mở modal Tế Đàn / Vũ Khí khi TabStatusHUD và Pause Menu đang đóng.
        /// </summary>
        public bool CanOpenChoiceModal()
        {
            return !TabStatusHUD.IsOpen && (_gameplayHud == null || !_gameplayHud.IsPaused);
        }
    }
}
