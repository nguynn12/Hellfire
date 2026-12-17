// Script: PlayerMovement.cs
// Mục đích: Điều khiển di chuyển góc nhìn thứ nhất (FPS) bằng CharacterController và Unity Input System (Mục 1 & 1.3).
// Môi trường thực thi: Cả hai (Client-side prediction cho IsOwner, NetworkTransform đồng bộ cho Client khác).

using System.Collections;
using Hellfire.Combat;
using Hellfire.Networking;
using Hellfire.UI;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Hellfire.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(NetworkObject))]
    // Publish the local pose before consumers of the player camera run their Update.
    [DefaultExecutionOrder(-50)]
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

        [Header("Sprint Stamina")]
        [SerializeField, Min(1f)] private float _maxStamina = 100f;
        [SerializeField, Min(1f)] private float _sprintDrainPerSecond = 15f;
        [SerializeField, Min(1f)] private float _staminaRecoveryPerSecond = 22f;
        [SerializeField, Min(0f)] private float _staminaRecoveryDelay = 0.65f;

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

        [Header("Testing & Network Mode")]
        [Tooltip("Bật: Tuân theo Netcode (chỉ IsOwner mới được điều khiển).\nTắt: Chế độ Offline Test (cho phép di chuyển tự do trong Scene test mà không cần NetworkManager).")]
        [SerializeField] private bool _isOnlineMode = false;

        [Header("Layers")]
        [SerializeField] private string _playerBodyLayerName = "PlayerBody";
        [SerializeField] private string _viewmodelLayerName = "Viewmodel";

        // Properties
        public static PlayerMovement LocalInstance { get; private set; }
        public bool IsGrounded => _characterController != null && _characterController.isGrounded;
        public float WalkSpeed => _walkSpeed;
        public float SprintSpeed => _sprintSpeed;
        public bool IsSprinting { get; private set; }
        public Camera PlayerCamera => _playerCamera;
        public float StaminaFraction => _stamina / Mathf.Max(1f, _maxStamina);
        public bool IsOnlineMode
        {
            get => _isOnlineMode;
            set
            {
                _isOnlineMode = value;
                GameModeHelper.ForceOfflineMode = !_isOnlineMode;
                ApplyModeSettings();
            }
        }

        private float _cameraPitch;
        private float _cameraKickPitch;
        private float _verticalVelocity;
        private bool _isCursorLocked = true;
        private bool _waitingForGameplay;
        private ulong _cursorSceneHandle = ulong.MaxValue;
        private bool _cursorSceneIsMenu;
        private PlayerBuffManager _buffManager;
        private Vector3 _originalCamLocalPos;
        private Coroutine _shakeCoroutine;
        private float _stamina;
        private float _staminaRecoveryAt;
        private float _standingHeight;
        private Vector3 _standingCenter;
        private float _standingCameraHeight;
        private float _slideUntil;
        private float _slideReadyAt;
        private Vector3 _slideDirection;
        private readonly Collider[] _stanceClearance = new Collider[16];
        public readonly NetworkVariable<bool> ExpeditionCrouched = new(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private bool _staminaExhausted;
        private bool _wasNetworkSpawned;

        internal bool CanReadLocalInput => IsSpawned ? IsOwner : !_wasNetworkSpawned && GameModeHelper.IsOffline;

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
            _stamina = _maxStamina;
            AutoResolveReferences();
            if (GameModeHelper.IsOffline || IsOwner)
            {
                LocalInstance = this;
            }
        }

        public override void OnDestroy()
        {
            GameSettings.OnFOVChanged -= HandleFOVChanged;
            if (LocalInstance == this)
            {
                LocalInstance = null;
            }
            base.OnDestroy();
        }

        private void Start()
        {
            // A spawned player was already configured by OnNetworkSpawn.
            if (!IsSpawned)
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

            if (_playerCamera != null)
            {
                _originalCamLocalPos = _playerCamera.transform.localPosition;
            }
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
        /// Chuyển đổi nhanh chế độ Online / Offline (có thể click chuột phải vào component trong Inspector).
        /// </summary>
        [ContextMenu("Toggle Online Mode")]
        public void ToggleOnlineMode()
        {
            IsOnlineMode = !_isOnlineMode;
            Debug.Log($"[PlayerMovement] Chế độ Online: {(_isOnlineMode ? "BẬT (Netcode IsOwner)" : "TẮT (Offline Test)")}");
        }

        public void SetOnlineMode(bool isOnline)
        {
            IsOnlineMode = isOnline;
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
                _playerCamera.fieldOfView = GameSettings.FieldOfView;
                GameSettings.OnFOVChanged -= HandleFOVChanged;
                GameSettings.OnFOVChanged += HandleFOVChanged;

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
                // Khi chơi góc nhìn thứ nhất, ẩn body của chính mình (hoặc hiển thị tùy thiết kế)
                _playerBodyMesh.SetActive(false);
            }

            // Load độ nhạy chuột từ Settings nếu có
            float savedSensitivity = PlayerPrefs.GetFloat("MouseSensitivity", 2.0f);
            SetMouseSensitivity(savedSensitivity);

            SetCursorLock(true);
        }

        private void SetupRemotePlayer()
        {
            GameSettings.OnFOVChanged -= HandleFOVChanged;
            if (LocalInstance == this) LocalInstance = null;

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

        public override void OnNetworkDespawn()
        {
            SetupRemotePlayer();
            base.OnNetworkDespawn();
        }


        private void HandleFOVChanged(float newFov)
        {
            if (_playerCamera != null && CanReadLocalInput)
            {
                _playerCamera.fieldOfView = newFov;
            }
        }

        private void Update()
        {
            IsSprinting = false;
            if (!CanReadLocalInput)
            {
                return;
            }

            if (IsMenuScene())
            {
                _waitingForGameplay = true;
                if (_isCursorLocked || Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                    SetCursorLock(false);
                return;
            }

            var keyboard = Keyboard.current;
            if (GameplayHUD.BlocksGameplayInputThisFrame ||
                (_health != null && (_health.IsDowned.Value || _health.IsDead.Value)) ||
                (GameManager.Instance != null && !GameManager.Instance.CanPlayerMove()))
            {
                ApplyGravityOnly();
                return;
            }

            if (_waitingForGameplay)
            {
                _waitingForGameplay = false;
                SetCursorLock(true);
            }

            // Click chuột trái vào màn hình Game tự động khóa chuột
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !_isCursorLocked)
            {
                SetCursorLock(true);
            }

            if (!GameplayHUD.HandlesPause) HandleCursorToggle(keyboard);

            if (_isCursorLocked)
            {
                HandleLook();
            }

            HandleMovement(keyboard);
        }

        private void HandleCursorToggle(Keyboard keyboard)
        {
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                SetCursorLock(!_isCursorLocked);
            }
        }

        public void SetCursorLock(bool locked)
        {
            if (IsMenuScene())
            {
                _waitingForGameplay = true;
                locked = false;
            }
            _isCursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private bool IsMenuScene()
        {
            var scene = SceneManager.GetActiveScene();
            ulong handle = scene.handle.GetRawData();
            if (_cursorSceneHandle != handle)
            {
                _cursorSceneHandle = handle;
                _cursorSceneIsMenu = scene.name is "MainMenu" or "Lobby";
            }
            return _cursorSceneIsMenu;
        }

        public void SetMouseSensitivity(float newSensitivity)
        {
            _mouseSensitivity = Mathf.Max(0.1f, newSensitivity);
        }

        private void HandleLook()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 lookDelta = mouse.delta.ReadValue() * (0.1f * _mouseSensitivity);

            // Xoay ngang (Yaw): xoay trực tiếp Player root
            if (lookDelta.x != 0f) transform.Rotate(0f, lookDelta.x, 0f);

            // Xoay dọc (Pitch): xoay CameraPivot độc lập và clamp từ -85 đến +85 độ
            if (lookDelta.y == 0f) return;
            float pitch = Mathf.Clamp(_cameraPitch - lookDelta.y, _pitchClampMin, _pitchClampMax);
            if (pitch == _cameraPitch) return;
            _cameraPitch = pitch;
            ApplyCameraPitch();
        }

        internal bool TrySetCameraKick(Transform pivot, float pitchOffset)
        {
            if (pivot == null || pivot != _cameraPivot) return false;
            if (pitchOffset != _cameraKickPitch)
            {
                _cameraKickPitch = pitchOffset;
                ApplyCameraPitch();
            }
            return true;
        }

        private void ApplyCameraPitch()
        {
            if (_cameraPivot != null)
                _cameraPivot.localRotation = Quaternion.Euler(_cameraPitch + _cameraKickPitch, 0f, 0f);
        }

        private void HandleMovement(Keyboard keyboard)
        {
            if (_characterController == null || !_characterController.enabled)
            {
                return;
            }

            // 1. Đọc Input WASD và phím mũi tên
            Vector2 moveInput = Vector2.zero;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) moveInput.y += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) moveInput.y -= 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) moveInput.x -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) moveInput.x += 1f;
            }

            moveInput = moveInput.normalized;

            // 2. Xác định tốc độ (đi bộ, chạy nhanh, đi lùi)
            bool wantsSprint = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
            bool posed = UpdateExpeditionStance(keyboard, wantsSprint && moveInput.y > 0.1f);
            bool isMovingBackward = moveInput.y < -0.1f;
            IsSprinting = UpdateSprintStamina(wantsSprint && !posed && !isMovingBackward && moveInput.sqrMagnitude > 0.01f);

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
                speedMultiplier = _playerStats.MoveSpeedMultiplier.Value;
            }
            if (_buffManager != null)
            {
                speedMultiplier *= _buffManager.SpeedMultiplier;
            }
            currentSpeed *= speedMultiplier;

            // 3. Tính hướng di chuyển theo local transform
            Vector3 moveDirection = (transform.forward * moveInput.y + transform.right * moveInput.x).normalized;

            if (posed) currentSpeed = Mathf.Min(currentSpeed, 2f);
            if (Time.time < _slideUntil)
            {
                moveDirection = _slideDirection;
                currentSpeed = Mathf.Lerp(2f, 9.5f, Mathf.Clamp01((_slideUntil - Time.time) / .85f));
            }

            // 4. Xử lý trọng lực và tiếp đất
            bool grounded = _characterController.isGrounded;
            if (grounded && _verticalVelocity < 0f)
            {
                // Giữ lực dính mặt đất nhẹ
                _verticalVelocity = -2f;
            }

            // 5. Xử lý nhảy: v = sqrt(2 * |g| * h) (Mục 1.3)
            bool jumpPressed = keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
            if (jumpPressed && grounded && !posed)
            {
                _verticalVelocity = Mathf.Sqrt(2f * Mathf.Abs(_gravity) * _jumpHeight);
            }

            // Áp dụng trọng lực
            _verticalVelocity += _gravity * Time.deltaTime;

            // 6. Di chuyển CharacterController
            Vector3 velocity = moveDirection * currentSpeed + Vector3.up * _verticalVelocity;
            _characterController.Move(velocity * Time.deltaTime);
        }

        private bool UpdateExpeditionStance(Keyboard keyboard, bool sprintingForward)
        {
            var map = GameManager.Instance?.SelectedMap.Value;
            if (map != ExpeditionMap.Mine && map != ExpeditionMap.Citadel) return false;
            if (_standingHeight <= 0f)
            {
                _standingHeight = _characterController.height;
                _standingCenter = _characterController.center;
                _standingCameraHeight = _cameraPivot ? _cameraPivot.localPosition.y : 0f;
            }

            bool held = keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.cKey.isPressed);
            bool pressed = held && (keyboard.leftCtrlKey.wasPressedThisFrame || keyboard.cKey.wasPressedThisFrame);
            float now = Time.time;
            if (pressed && sprintingForward && _characterController.isGrounded && !_staminaExhausted &&
                _stamina >= 20f && now >= _slideReadyAt)
            {
                _stamina -= 20f;
                _staminaRecoveryAt = now + _staminaRecoveryDelay;
                _slideUntil = now + .85f;
                _slideReadyAt = _slideUntil + .5f;
                _slideDirection = transform.forward;
            }

            bool sliding = now < _slideUntil;
            bool crouch = held || sliding || (ExpeditionCrouched.Value && !HasStandingClearance());
            float height = crouch ? Mathf.Min(_standingHeight, sliding ? .8f : 1.1f) : _standingHeight;
            _characterController.height = height;
            _characterController.center = _standingCenter + Vector3.up * ((height - _standingHeight) * .5f);
            if (_cameraPivot)
            {
                var camera = _cameraPivot.localPosition;
                camera.y = Mathf.MoveTowards(camera.y, crouch ? (sliding ? .65f : .85f) : _standingCameraHeight,
                    Time.deltaTime * 9f);
                _cameraPivot.localPosition = camera;
            }

            if (IsSpawned && IsOwner && ExpeditionCrouched.Value != crouch)
                ExpeditionCrouched.Value = crouch;
            return crouch;
        }

        private bool HasStandingClearance()
        {
            float radius = Mathf.Max(.05f, _characterController.radius - .04f);
            float top = _standingCenter.y + _standingHeight * .5f - radius;
            float currentTop = _characterController.center.y + _characterController.height * .5f - radius;
            int count = Physics.OverlapCapsuleNonAlloc(
                transform.TransformPoint(new Vector3(_standingCenter.x, currentTop, _standingCenter.z)),
                transform.TransformPoint(new Vector3(_standingCenter.x, top, _standingCenter.z)),
                radius, _stanceClearance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (_stanceClearance[i] && !_stanceClearance[i].transform.IsChildOf(transform)) return false;
            return count < _stanceClearance.Length;
        }

        private bool UpdateSprintStamina(bool wantsSprint)
        {
            if (wantsSprint && !_staminaExhausted && _stamina > 0f)
            {
                _stamina = Mathf.Max(0f, _stamina - _sprintDrainPerSecond * Time.deltaTime);
                _staminaRecoveryAt = Time.time + _staminaRecoveryDelay;
                _staminaExhausted = _stamina <= 0f;
                return true;
            }

            if (Time.time >= _staminaRecoveryAt)
                _stamina = Mathf.Min(_maxStamina, _stamina + _staminaRecoveryPerSecond * Time.deltaTime);

            // Require a new sprint press after exhaustion rather than pulsing in and out of sprint.
            if (!wantsSprint && _stamina >= _maxStamina * 0.2f)
                _staminaExhausted = false;
            return false;
        }

        private void ApplyGravityOnly()
        {
            if (_characterController == null || !_characterController.enabled) return;

            if (_characterController.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            else
            {
                _verticalVelocity += _gravity * Time.deltaTime;
            }

            _characterController.Move(Vector3.up * (_verticalVelocity * Time.deltaTime));
        }

        /// <summary>
        /// Dịch chuyển chủ sở hữu nhân vật an toàn do Server yêu cầu (Mục 2.1.1).
        /// Thứ tự bắt buộc: (a) tắt CharacterController -> (b) đặt transform.position/rotation -> (c) NetworkTransform.Teleport -> (d) bật lại CharacterController.
        /// </summary>
        [ClientRpc]
        public void TeleportOwnerClientRpc(Vector3 targetPosition, Quaternion targetRotation, ClientRpcParams clientRpcParams = default)
        {
            if (!CanReadLocalInput) return;

            bool restoreController = _characterController != null && _characterController.enabled;
            if (restoreController) _characterController.enabled = false;

            transform.position = targetPosition;
            transform.rotation = targetRotation;
            _verticalVelocity = 0f;

            var netTransform = GetComponent<NetworkTransform>();
            if (netTransform != null && netTransform.IsSpawned)
            {
                netTransform.Teleport(targetPosition, targetRotation, transform.localScale);
            }

            if (restoreController) _characterController.enabled = true;
        }

        public void TriggerScreenShake(float duration = 0.5f, float intensity = 0.25f)
        {
            if (GameSettings.ReduceScreenShake) return;
            if (_playerCamera == null) return;

            if (_shakeCoroutine != null)
            {
                StopCoroutine(_shakeCoroutine);
                _playerCamera.transform.localPosition = _originalCamLocalPos;
            }

            _shakeCoroutine = StartCoroutine(ScreenShakeRoutine(duration, intensity));
        }

        private IEnumerator ScreenShakeRoutine(float duration, float intensity)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float currentIntensity = Mathf.Lerp(intensity, 0f, elapsed / duration);
                Vector3 offset = UnityEngine.Random.insideUnitSphere * currentIntensity;
                offset.z = 0f;
                _playerCamera.transform.localPosition = _originalCamLocalPos + offset;
                yield return null;
            }

            _playerCamera.transform.localPosition = _originalCamLocalPos;
            _shakeCoroutine = null;
        }

        public static void TriggerLocalPlayerScreenShake(float duration = 0.5f, float intensity = 0.25f)
        {
            var localPlayer = NetworkManager.Singleton?.LocalClient?.PlayerObject;
            if (localPlayer != null)
            {
                var movement = localPlayer.GetComponent<PlayerMovement>();
                if (movement != null)
                {
                    movement.TriggerScreenShake(duration, intensity);
                }
            }
        }
    }
}
