// Script: PlayerInteractor.cs
// Mục đích: Bộ quét tâm ngắm FPS Raycast tập trung cho Local Player (Offline & LAN NGO).
//           Chỉ kích hoạt tương tác khi tâm ngắm trỏ thẳng vào BoxCollider cứng (Is Trigger = false)
//           của vật thể cài đặt IInteractable. Đạt chuẩn Zero-GC mỗi frame.
// Môi trường thực thi: Client-only (Local Player / IsOwner).

using Hellfire.Interact;
using Hellfire.Networking;
using Hellfire.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hellfire.Player
{
    [DisallowMultipleComponent]
    public sealed class PlayerInteractor : MonoBehaviour
    {
        [Header("FPS Raycast Interaction")]
        [Tooltip("Khoảng cách tối đa (mét) từ tâm Camera tới BoxCollider cứng để hiện gợi ý [E]")]
        [SerializeField] private float _interactRange = 3.0f;

        [Tooltip("LayerMask quét tương tác (tự động loại trừ Ignore Raycast, PlayerBody và Viewmodel)")]
        [SerializeField] private LayerMask _interactLayerMask = ~((1 << 2) | (1 << 6) | (1 << 7));

        [Tooltip("Phím kích hoạt tương tác")]
        [SerializeField] private KeyCode _interactKey = KeyCode.E;

        private NetworkObject _networkObject;
        private PlayerMovement _playerMovement;
        private Camera _cachedCamera;
        private Key _cachedInputKey = Key.E;

        private IInteractable _currentTarget;
        private string _currentPrompt;
        private bool _promptVisible;

        // Cache GUIStyle & GUIContent cho fallback IMGUI khi PlayerHUD chưa có widget uGUI riêng (Zero-GC)
        private GUIStyle _cachedPromptStyle;
        private GUIContent _cachedPromptContent;

        private void Awake()
        {
            _networkObject = GetComponent<NetworkObject>();
            _playerMovement = GetComponent<PlayerMovement>();
            CacheInputKey();
            EnsureLayerMaskSanitized();
        }

        private void OnValidate()
        {
            _interactRange = Mathf.Max(0.5f, _interactRange);
            CacheInputKey();
        }

        private void OnDisable()
        {
            ClearCurrentTarget();
        }

        private void OnDestroy()
        {
            ClearCurrentTarget();
        }

        private void Update()
        {
            if (!IsLocalPlayer())
            {
                if (_promptVisible) ClearCurrentTarget();
                return;
            }

            // Khi bất kỳ modal chặn input nào đang mở (WeaponChoice, ShrineChoice, TabStatus, Pause): ẩn ngay prompt [E]
            if (UIHudRoot.IsAnyModalOpen)
            {
                if (_currentTarget != null || _promptVisible)
                {
                    ClearCurrentTarget();
                }
                return;
            }

            Camera cam = ResolveActiveCamera();
            if (cam == null)
            {
                if (_currentTarget != null || _promptVisible)
                {
                    ClearCurrentTarget();
                }
                return;
            }

            // Bắn 1 tia duy nhất từ tâm Camera, bỏ qua 100% collider dạng Trigger
            IInteractable newTarget = null;
            Transform camTransform = cam.transform;
            if (Physics.Raycast(camTransform.position, camTransform.forward, out RaycastHit hit, _interactRange, _interactLayerMask, QueryTriggerInteraction.Ignore))
            {
                Collider hitCollider = hit.collider;
                // Chỉ kích hoạt khi tâm ngắm trỏ đúng vào BoxCollider cứng (Is Trigger = false) và không phải thân mình
                if (hitCollider is BoxCollider && !hitCollider.isTrigger && !hitCollider.transform.IsChildOf(transform))
                {
                    IInteractable candidate = hitCollider.GetComponentInParent<IInteractable>();
                    if (candidate != null && candidate.CanInteract(gameObject))
                    {
                        newTarget = candidate;
                    }
                }
            }

            // Chỉ cập nhật UI prompt khi đối tượng đang nhìn vào thay đổi (Zero-GC, không spam SetText)
            if (!ReferenceEquals(_currentTarget, newTarget))
            {
                _currentTarget = newTarget;
                if (_currentTarget != null)
                {
                    ShowPrompt(_currentTarget.GetInteractPrompt());
                }
                else
                {
                    HidePrompt();
                }
            }

            // Xử lý nhấn phím tương tác khi đang nhìn đúng mục tiêu hợp lệ
            if (_currentTarget != null &&
                !ShrineChoiceModalUI.ConsumedInteractThisFrame &&
                IsInteractKeyPressedThisFrame() &&
                _currentTarget.CanInteract(gameObject))
            {
                _currentTarget.Interact(gameObject);
            }
        }

        private void OnGUI()
        {
            if (!_promptVisible || string.IsNullOrEmpty(_currentPrompt)) return;
            if (UIHudRoot.IsAnyModalOpen) return;

            // Nếu PlayerHUD đã có widget uGUI hiển thị prompt thì không vẽ trùng bằng OnGUI
            if (UIHudRoot.Instance != null && UIHudRoot.Instance.PlayerHud != null && UIHudRoot.Instance.PlayerHud.HasInteractPromptUI)
            {
                return;
            }

            if (_cachedPromptStyle == null)
            {
                _cachedPromptStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.yellow }
                };
            }

            if (_cachedPromptContent == null)
            {
                _cachedPromptContent = new GUIContent(_currentPrompt);
            }

            const float width = 360f;
            const float height = 50f;
            float x = (Screen.width - width) * 0.5f;
            float y = Screen.height * 0.65f;
            GUI.Box(new Rect(x, y, width, height), _cachedPromptContent, _cachedPromptStyle);
        }

        private bool IsLocalPlayer()
        {
            if (_networkObject != null && _networkObject.IsSpawned)
            {
                return _networkObject.IsOwner;
            }

            if (GameModeHelper.IsOffline) return true;
            return _playerMovement == null || PlayerMovement.LocalInstance == _playerMovement;
        }

        private Camera ResolveActiveCamera()
        {
            if (_cachedCamera != null && _cachedCamera.isActiveAndEnabled)
            {
                return _cachedCamera;
            }

            if (_playerMovement != null && _playerMovement.PlayerCamera != null && _playerMovement.PlayerCamera.isActiveAndEnabled)
            {
                _cachedCamera = _playerMovement.PlayerCamera;
                return _cachedCamera;
            }

            _cachedCamera = Camera.main;
            return _cachedCamera;
        }

        private void ShowPrompt(string promptText)
        {
            _currentPrompt = promptText;
            _promptVisible = !string.IsNullOrEmpty(promptText);

            if (_cachedPromptContent != null)
            {
                _cachedPromptContent.text = promptText ?? string.Empty;
            }

            if (UIHudRoot.Instance != null && UIHudRoot.Instance.PlayerHud != null)
            {
                UIHudRoot.Instance.PlayerHud.SetInteractPrompt(_promptVisible, _currentPrompt);
            }
        }

        private void HidePrompt()
        {
            _currentPrompt = null;
            _promptVisible = false;

            if (UIHudRoot.Instance != null && UIHudRoot.Instance.PlayerHud != null)
            {
                UIHudRoot.Instance.PlayerHud.SetInteractPrompt(false, null);
            }
        }

        private void ClearCurrentTarget()
        {
            _currentTarget = null;
            HidePrompt();
        }

        private void EnsureLayerMaskSanitized()
        {
            // Luôn loại trừ Ignore Raycast (2), PlayerBody (6) và Viewmodel (7) để tia không tự trúng thân mình
            int ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
            int playerBodyLayer = LayerMask.NameToLayer("PlayerBody");
            int viewmodelLayer = LayerMask.NameToLayer("Viewmodel");

            if (ignoreRaycastLayer >= 0) _interactLayerMask &= ~(1 << ignoreRaycastLayer);
            if (playerBodyLayer >= 0) _interactLayerMask &= ~(1 << playerBodyLayer);
            if (viewmodelLayer >= 0) _interactLayerMask &= ~(1 << viewmodelLayer);
        }

        private bool IsInteractKeyPressedThisFrame()
        {
            if (Keyboard.current != null && _cachedInputKey != Key.None)
            {
                return Keyboard.current[_cachedInputKey].wasPressedThisFrame;
            }

#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(_interactKey);
#else
            return false;
#endif
        }

        private void CacheInputKey()
        {
            // Ánh xạ nhanh KeyCode sang UnityEngine.InputSystem.Key (Zero-GC, không gọi Enum.TryParse mỗi frame)
            switch (_interactKey)
            {
                case KeyCode.E: _cachedInputKey = Key.E; break;
                case KeyCode.F: _cachedInputKey = Key.F; break;
                case KeyCode.G: _cachedInputKey = Key.G; break;
                case KeyCode.R: _cachedInputKey = Key.R; break;
                case KeyCode.T: _cachedInputKey = Key.T; break;
                case KeyCode.Q: _cachedInputKey = Key.Q; break;
                case KeyCode.Space: _cachedInputKey = Key.Space; break;
                case KeyCode.Return: _cachedInputKey = Key.Enter; break;
                default:
                    _cachedInputKey = Key.E;
                    break;
            }
        }
    }
}
