// Script: PlayerMovement.cs
// Mục đích: Điều khiển di chuyển góc nhìn thứ nhất (FPS) bằng CharacterController và Unity Input System (Mục 1 & 1.3).
// Môi trường thực thi: Cả hai (Client-side prediction cho IsOwner / Offline, NetworkTransform đồng bộ cho Client khác).

using Hellfire.Combat;
using Hellfire.Networking;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Hellfire.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerMovement : NetworkBehaviour
    {
        [Header("References")]
        [SerializeField] private CharacterController _characterController;
        [SerializeField] private Transform _cameraPivot;
        [SerializeField] private Camera _playerCamera;
        [SerializeField] private AudioListener _audioListener;
        [SerializeField] private GameObject _playerBodyMesh;
        [SerializeField] private GameObject _weaponViewmodel;
        [SerializeField] private Health _health;
        [SerializeField] private PlayerStats _playerStats;

        [Header("Movement Parameters")]
        [Tooltip("Tốc độ đi bộ thông thường (m/s)")]
        [SerializeField] private float _walkSpeed = 4.5f;

        [Tooltip("Tốc độ chạy nhanh khi giữ Shift (m/s)")]
        [SerializeField] private float _sprintSpeed = 7.0f;

        [Tooltip("Hệ số tốc độ khi đi lùi (70% walkSpeed)")]
        [SerializeField] private float _backwardMultiplier = 0.7f;

        [Tooltip("Chiều cao nhảy (m)")]
        [SerializeField] private float _jumpHeight = 1.2f;

        [Tooltip("Gia tốc trọng lực (m/s^2) - nhịp nhanh")]
        [SerializeField] private float _gravity = -20.0f;

        [Header("Camera & Look Parameters")]
        [Tooltip("Độ nhạy xoay chuột")]
        [SerializeField] private float _mouseSensitivity = 2.0f;

        [Tooltip("Góc nhìn ngẩng lên tối đa (độ)")]
        [SerializeField] private float _pitchClampMin = -85.0f;

        [Tooltip("Góc nhìn cúi xuống tối đa (độ)")]
        [SerializeField] private float _pitchClampMax = 85.0f;

        [Header("Layers")]
        [SerializeField] private string _playerBodyLayerName = "PlayerBody";
        [SerializeField] private string _viewmodelLayerName = "Viewmodel";

        [Header("Stamina Integration")]
        [Tooltip("Tham chiếu tới module PlayerStamina (có thể tháo rời an toàn)")]
        [SerializeField] private PlayerStamina _playerStamina;
        [SerializeField] private bool _useStaminaForSprint = true;
        [SerializeField] private float _sprintStaminaCostPerSec = 22f;
        [SerializeField] private bool _useStaminaForJump = true;
        [SerializeField] private float _jumpStaminaCost = 12f;

        // Properties
        public static PlayerMovement LocalInstance { get; private set; }
        public bool IsGrounded => _characterController != null && _characterController.isGrounded;
        public float WalkSpeed => _walkSpeed;
        public float SprintSpeed => _sprintSpeed;
        public Camera PlayerCamera => _playerCamera;
        public Transform CameraPivot => _cameraPivot;
        public GameObject PlayerBodyMesh => _playerBodyMesh;
        public GameObject WeaponViewmodelRoot => _weaponViewmodel;
        public Vector2 CurrentLookDelta { get; private set; }
        public bool IsMoving => _characterController != null && _characterController.velocity.sqrMagnitude > 0.1f;
        public bool IsSprinting { get; private set; }

        private float _cameraPitch;
        private float _verticalVelocity;
        private Vector3 _pushbackVelocity;
        private bool _isCursorLocked = true;
        private bool _waitingForGameplay;
        private static bool InMenu()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            return scene == "Lobby" || scene == "MainMenu";
        }
        private int _pendingCursorRelockFrames = 0;
        private bool _isOnlineMode = true;
        private bool _wasNetworkSpawned;
        internal bool CanReadLocalInput => IsSpawned ? IsOwner : !_wasNetworkSpawned && GameModeHelper.IsOffline;
        private PlayerBuffManager _buffManager;

        public bool IsOnlineMode
        {
            get => _isOnlineMode;
            set
            {
                _isOnlineMode = value;
                GameModeHelper.ForceOfflineMode = !_isOnlineMode;
                if (Application.isPlaying)
                {
                    ApplyModeSettings();
                }
            }
        }

        private void Reset()
        {
            AutoResolveReferences();
            if (_characterController != null)
            {
                _characterController.radius = 0.35f;
                _characterController.height = 1.8f;
                _characterController.center = new Vector3(0f, 0.9f, 0f);
                _characterController.slopeLimit = 45f;
                _characterController.stepOffset = 0.3f;
            }
        }

        private void Awake()
        {
            AutoResolveReferences();
            if (GameModeHelper.IsOffline || IsOwner)
            {
                LocalInstance = this;
            }
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (LocalInstance == this)
            {
                LocalInstance = null;
            }
        }

        private void Start()
        {
            // Nếu đang chạy Offline hoặc đối tượng chưa spawn qua mạng: tự động kích hoạt điều khiển cục bộ
            if (GameModeHelper.IsOffline || !IsSpawned)
            {
                ApplyModeSettings();
            }
        }

        private void AutoResolveReferences()
        {
            if (_characterController == null) _characterController = GetComponent<CharacterController>();
            if (_cameraPivot == null) _cameraPivot = transform.Find("CameraPivot");
            if (_playerCamera == null) _playerCamera = GetComponentInChildren<Camera>(true);
            if (_audioListener == null) _audioListener = GetComponentInChildren<AudioListener>(true);
            if (_playerBodyMesh == null) _playerBodyMesh = transform.Find("PlayerBodyMesh")?.gameObject;
            if (_weaponViewmodel == null) _weaponViewmodel = transform.Find("CameraPivot/PlayerCamera/WeaponViewmodel")?.gameObject;
            if (_health == null) _health = GetComponent<Health>();
            if (_playerStats == null) _playerStats = GetComponent<PlayerStats>();
            if (_buffManager == null) _buffManager = GetComponent<PlayerBuffManager>();
            if (_playerStamina == null) _playerStamina = GetComponent<PlayerStamina>();
        }

        public override void OnNetworkSpawn()
        {
            _wasNetworkSpawned = true;
            AutoResolveReferences();
            if (IsOwner)
            {
                LocalInstance = this;
            }
            ApplyModeSettings();
        }

        /// <summary>
        /// Dịch chuyển nhân vật tức thời an toàn mà không xung đột với CharacterController và NetworkTransform.
        /// </summary>
        public void Teleport(Vector3 newPosition)
        {
            bool restoreController = _characterController != null && _characterController.enabled;
            if (restoreController) _characterController.enabled = false;
            transform.position = newPosition;
            if (restoreController) _characterController.enabled = true;
            _verticalVelocity = 0f;
        }

        [ClientRpc]
        public void TeleportClientRpc(Vector3 newPosition)
        {
            Teleport(newPosition);
        }

        [ClientRpc]
        public void TeleportOwnerClientRpc(Vector3 newPosition, Quaternion newRotation, ClientRpcParams rpcParams = default)
        {
            if (!CanReadLocalInput) return;
            Teleport(newPosition);
            transform.rotation = newRotation;
            if (TryGetComponent<NetworkTransform>(out var netTransform) && netTransform.IsSpawned)
                netTransform.Teleport(newPosition, newRotation, transform.localScale);
        }

        public static void TriggerLocalPlayerScreenShake(float duration, float magnitude)
        {
            if (LocalInstance != null)
            {
                LocalInstance.AddCameraRecoil(magnitude * 2f, UnityEngine.Random.Range(-magnitude, magnitude));
            }
        }

        public override void OnNetworkDespawn()
        {
            if (LocalInstance == this) LocalInstance = null;
            SetupRemotePlayer();
            base.OnNetworkDespawn();
        }

        private void ApplyModeSettings()
        {
            // Cho phép điều khiển nếu: GameModeHelper cho phép hoặc IsOwner
            bool canControlLocally = CanReadLocalInput;

            if (canControlLocally)
            {
                LocalInstance = this;
                SetupLocalPlayer();
            }
            else
            {
                SetupRemotePlayer();
            }
            FloorAvatar.Attach(this, canControlLocally);
        }

        private void SetupLocalPlayer()
        {
            // Bật CharacterController cho chính chủ để nhận physics & input
            if (_characterController != null)
            {
                _characterController.enabled = true;
            }

            // Cấu hình Camera cho chính chủ sở hữu (Mục 1.1 & 1.2)
            if (_playerCamera != null)
            {
                _playerCamera.gameObject.SetActive(true);
                _playerCamera.fieldOfView = 90.0f;

                // Culling Mask: Ẩn layer PlayerBody của chính mình, hiện layer Viewmodel
                int bodyLayer = LayerMask.NameToLayer(_playerBodyLayerName);
                int viewmodelLayer = LayerMask.NameToLayer(_viewmodelLayerName);

                if (bodyLayer >= 0)
                {
                    _playerCamera.cullingMask &= ~(1 << bodyLayer);
                }

                if (viewmodelLayer >= 0)
                {
                    _playerCamera.cullingMask |= (1 << viewmodelLayer);
                }
            }

            if (_audioListener != null)
            {
                // Tắt các AudioListener khác trong scene để tránh cảnh báo 2 AudioListeners
                AudioListener[] allListeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
                foreach (var listener in allListeners)
                {
                    if (listener != _audioListener)
                    {
                        listener.enabled = false;
                    }
                }

                _audioListener.enabled = true;
            }

            if (_weaponViewmodel != null)
            {
                _weaponViewmodel.SetActive(true);
            }

            if (_playerBodyMesh != null)
            {
                // Khi chơi góc nhìn thứ nhất, ẩn body của chính mình
                _playerBodyMesh.SetActive(false);
            }

            // Load độ nhạy chuột từ Settings nếu có
            float savedSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2.0f);
            SetMouseSensitivity(savedSensitivity);

            SetCursorLock(true);
        }

        private void SetupRemotePlayer()
        {
            // Trên máy client khác: tắt CharacterController để NetworkTransform nội suy vị trí mượt mà
            if (_characterController != null)
            {
                _characterController.enabled = false;
            }

            // Vô hiệu hóa Camera và AudioListener của nhân vật thuộc Client khác
            if (_playerCamera != null)
            {
                _playerCamera.gameObject.SetActive(false);
            }

            if (_audioListener != null)
            {
                _audioListener.enabled = false;
            }

            if (_weaponViewmodel != null)
            {
                _weaponViewmodel.SetActive(false);
            }

            // Người khác PHẢI thấy mô hình toàn thân (Mục 1.1)
            if (_playerBodyMesh != null)
            {
                _playerBodyMesh.SetActive(true);
            }
        }

        private void Update()
        {
            if (!CanReadLocalInput)
            {
                return;
            }

            // The local network player also exists in the lobby. Keep UI clicks out of FPS input.
            if (InMenu())
            {
                if (!_waitingForGameplay || _isCursorLocked || _pendingCursorRelockFrames > 0)
                    SetCursorLock(false);
                return;
            }
            if (_waitingForGameplay)
            {
                _waitingForGameplay = false;
                SetCursorLock(!Hellfire.UI.UIHudRoot.IsAnyModalOpen);
            }

            // Khóa lại chuột sau 1-2 frame khi đóng modal bằng ESC trong Unity Editor (vì Editor tự mở khóa chuột ở đúng frame bấm ESC)
            if (_pendingCursorRelockFrames > 0)
            {
                if (Hellfire.UI.UIHudRoot.IsAnyModalOpen)
                {
                    _pendingCursorRelockFrames = 0;
                }
                else
                {
                    _pendingCursorRelockFrames--;
                    if (Application.isFocused)
                    {
                        SetCursorLock(true);
                    }
                }
            }

            // Khi không có modal nào mở:
            // - Nếu game đang yêu cầu khóa chuột (_isCursorLocked == true) nhưng Editor tách chuột, tự khóa lại khi di chuyển/click.
            // - Nếu người chơi chủ động nhả chuột bằng ESC (_isCursorLocked == false), giữ nguyên con trỏ cho đến khi click chuột trái vào Game View.
            if (!Hellfire.UI.UIHudRoot.IsAnyModalOpen && Application.isFocused && Mouse.current != null)
            {
                if (_isCursorLocked && Cursor.lockState != CursorLockMode.Locked)
                {
                    if (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.delta.ReadValue().sqrMagnitude > 0.01f)
                    {
                        SetCursorLock(true);
                    }
                }
                else if (!_isCursorLocked && Mouse.current.leftButton.wasPressedThisFrame)
                {
                    SetCursorLock(true);
                }
            }

            if (Hellfire.UI.GameplayHUD.BlocksGameplayInputThisFrame)
            {
                ApplyGravityOnly();
                return;
            }
            HandleCursorToggle();

            // Vô hiệu hóa di chuyển khi đang Gục (Downed) hoặc Chết (Dead) theo Mục 3.3 (kiểm tra an toàn cả Online lẫn Offline)
            if (_health != null)
            {
                bool isDownedOrDead = _health.IsSpawned
                    ? (_health.IsDowned.Value || _health.IsDead.Value)
                    : (_health.IsDownedValue || _health.IsDeadValue);

                if (isDownedOrDead)
                {
                    ApplyGravityOnly();
                    return;
                }
            }

            // Kiểm tra trạng thái GameManager trước khi cho phép di chuyển
            if (GameManager.Instance != null && !GameManager.Instance.CanPlayerMove())
            {
                ApplyGravityOnly();
                return;
            }

            if (!Hellfire.UI.UIHudRoot.IsAnyModalOpen && (_isCursorLocked || Cursor.lockState == CursorLockMode.Locked))
            {
                HandleLook();
            }

            HandleMovement();
        }

        private void HandleCursorToggle()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame
                && Hellfire.UI.UIHudRoot.Instance == null
                && !Hellfire.UI.UIHudRoot.IsAnyModalOpen
                && FindAnyObjectByType<Hellfire.UI.PlayerHUD>() == null)
            {
                SetCursorLock(!_isCursorLocked);
            }
        }

        public void SetCursorLock(bool locked)
        {
            _waitingForGameplay = InMenu();
            if (_waitingForGameplay) locked = false;
            _isCursorLocked = locked;
            if (!locked) _pendingCursorRelockFrames = 0;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        /// <summary>
        /// Lên lịch khóa lại chuột trong 1-2 frame kế tiếp (khắc phục việc Unity Editor tự mở khóa chuột ở đúng frame bấm ESC).
        /// </summary>
        public void RequestDeferredCursorRelock(int frames = 2)
        {
            _pendingCursorRelockFrames = Mathf.Max(_pendingCursorRelockFrames, frames);
        }

        public void SetMouseSensitivity(float newSensitivity)
        {
            _mouseSensitivity = Mathf.Max(0.1f, newSensitivity);
        }

        public void AddCameraRecoil(float pitchKick, float yawKick)
        {
            _cameraPitch -= pitchKick;
            _cameraPitch = Mathf.Clamp(_cameraPitch, _pitchClampMin, _pitchClampMax);
            if (_cameraPivot != null)
            {
                _cameraPivot.localRotation = Quaternion.Euler(_cameraPitch, 0f, 0f);
            }
            transform.Rotate(Vector3.up * yawKick);
        }

        public bool TrySetCameraKick(Transform pivot, float pitchOffset)
        {
            if (pivot == null || pivot != _cameraPivot) return false;
            float clamped = Mathf.Clamp(_cameraPitch + pitchOffset, _pitchClampMin, _pitchClampMax);
            _cameraPivot.localRotation = Quaternion.Euler(clamped, 0f, 0f);
            return true;
        }

        /// <summary>
        /// Thêm lực giật lùi (Pushback) khi bắn các loại súng hạng nặng hoặc knockback từ quái/môi trường.
        /// </summary>
        public void AddPushback(Vector3 force)
        {
            _pushbackVelocity += force;
            if (_pushbackVelocity.sqrMagnitude > 400f)
            {
                _pushbackVelocity = _pushbackVelocity.normalized * 20f;
            }
        }

        private void HandleLook()
        {
            Vector2 lookDelta = Vector2.zero;

            if (Mouse.current != null)
            {
                lookDelta = Mouse.current.delta.ReadValue() * (0.1f * _mouseSensitivity);
            }

            CurrentLookDelta = lookDelta;

            // Xoay ngang (Yaw): xoay trực tiếp Player root
            transform.Rotate(Vector3.up * lookDelta.x);

            // Xoay dọc (Pitch): xoay CameraPivot độc lập và clamp từ -85 đến +85 độ
            if (_cameraPivot != null)
            {
                _cameraPitch -= lookDelta.y;
                _cameraPitch = Mathf.Clamp(_cameraPitch, _pitchClampMin, _pitchClampMax);
                _cameraPivot.localRotation = Quaternion.Euler(_cameraPitch, 0f, 0f);
            }
        }

        private void HandleMovement()
        {
            if (_characterController == null || !_characterController.enabled)
            {
                IsSprinting = false;
                return;
            }

            // 1. Đọc Input WASD và phím mũi tên
            Vector2 moveInput = Vector2.zero;
            if (Keyboard.current != null)
            {
                if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) moveInput.y += 1f;
                if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) moveInput.y -= 1f;
                if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) moveInput.x -= 1f;
                if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) moveInput.x += 1f;
            }

            moveInput = moveInput.normalized;

            // 2. Xác định tốc độ (đi bộ, chạy nhanh, đi lùi)
            // Chỉ tiêu hao Stamina Sprint khi khóa chuột (không mở UI), đang di chuyển tiến/ngang và không đi lùi
            bool isMovementBlocked = !_isCursorLocked || Hellfire.UI.UIHudRoot.IsAnyModalOpen;
            bool isSprintKeyHeld = !isMovementBlocked && Keyboard.current != null &&
                                   (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
            bool isMovingBackward = moveInput.y < -0.1f;
            bool wantsSprint = isSprintKeyHeld && moveInput.sqrMagnitude > 0.01f && !isMovingBackward;

            bool canSprint = wantsSprint;
            if (wantsSprint && _useStaminaForSprint && _playerStamina != null && _playerStamina.enabled)
            {
                canSprint = _playerStamina.TryConsumeContinuous(_sprintStaminaCostPerSec, Time.deltaTime);
            }

            IsSprinting = canSprint;

            float currentSpeed;
            if (isMovingBackward)
            {
                // Đi lùi: 70% walkSpeed (Mục 1.3)
                currentSpeed = _walkSpeed * _backwardMultiplier;
            }
            else if (IsSprinting)
            {
                currentSpeed = _sprintSpeed;
            }
            else
            {
                currentSpeed = _walkSpeed;
            }

            // Áp dụng hệ số tốc độ chạy từ PlayerStats (Mục I.2 & II.2) và Buff Bùa Lợi (SwiftBoots)
            float speedMultiplier = 1.0f;
            if (_playerStats != null)
            {
                speedMultiplier = _playerStats.IsSpawned ? _playerStats.MoveSpeedMultiplier.Value : _playerStats.GetBaseSpeedMultiplier();
            }
            if (_buffManager != null)
            {
                speedMultiplier *= _buffManager.SpeedMultiplier;
            }
            currentSpeed *= speedMultiplier;

            // 3. Tính hướng di chuyển theo local transform
            Vector3 moveDirection = (transform.forward * moveInput.y + transform.right * moveInput.x).normalized;

            // 4. Xử lý trọng lực và tiếp đất
            bool grounded = _characterController.isGrounded;
            if (grounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f; // Giữ chặt nhân vật xuống dốc/mặt phẳng
            }

            // 5. Xử lý nhảy (Space) - kiểm tra khóa chuột & trừ Stamina nếu bật
            if (grounded && !isMovementBlocked && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                bool canJump = true;
                if (_useStaminaForJump && _playerStamina != null && _playerStamina.enabled)
                {
                    canJump = _playerStamina.TryConsume(_jumpStaminaCost);
                }

                if (canJump)
                {
                    _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
                }
            }

            _verticalVelocity += _gravity * Time.deltaTime;

            // 6. Thực thi di chuyển CharacterController
            Vector3 finalMovement = moveDirection * currentSpeed + Vector3.up * _verticalVelocity;
            if (_pushbackVelocity.sqrMagnitude > 0.001f)
            {
                finalMovement += _pushbackVelocity;
                _pushbackVelocity = Vector3.Lerp(_pushbackVelocity, Vector3.zero, Time.deltaTime * 10f);
            }
            _characterController.Move(finalMovement * Time.deltaTime);
        }

        private void ApplyGravityOnly()
        {
            if (_characterController == null || !_characterController.enabled) return;

            if (_characterController.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            _verticalVelocity += _gravity * Time.deltaTime;
            _characterController.Move(Vector3.up * (_verticalVelocity * Time.deltaTime));
        }
    }
}
