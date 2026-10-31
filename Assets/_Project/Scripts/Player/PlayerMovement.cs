// Script: PlayerMovement.cs
// Mục đích: Điều khiển di chuyển góc nhìn thứ nhất (FPS) bằng CharacterController và Unity Input System (Mục 1 & 1.3).
// Môi trường thực thi: Cả hai (Client-side prediction cho IsOwner / Offline, NetworkTransform đồng bộ cho Client khác).

using System.Collections;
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
        public Transform CameraPivot => _cameraPivot;
        public GameObject PlayerBodyMesh => _playerBodyMesh;
        public GameObject WeaponViewmodelRoot => _weaponViewmodel;
        public Vector2 CurrentLookDelta { get; private set; }
        public bool IsMoving => _characterController != null && _characterController.velocity.sqrMagnitude > 0.1f;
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
        private float _verticalVelocity;
        private Vector3 _pushbackVelocity;
        private bool _isCursorLocked = true;
        private PlayerBuffManager _buffManager;
        private Vector3 _originalCamLocalPos;
        private Coroutine _shakeCoroutine;
        private float _stamina;
        private float _staminaRecoveryAt;
        private bool _staminaExhausted;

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

            if (_playerCamera != null)
            {
                _originalCamLocalPos = _playerCamera.transform.localPosition;
            }
        }

        public override void OnNetworkSpawn()
        {
            AutoResolveReferences();
            if (IsOwner)
            {
                LocalInstance = this;
            }
            ApplyModeSettings();
        }



        private void ApplyModeSettings()
        {
            // Cho phép điều khiển nếu: GameModeHelper cho phép hoặc IsOwner
            bool canControlLocally = GameModeHelper.CanLocalControl(this);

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

        public override void OnNetworkDespawn()
        {
            GameSettings.OnFOVChanged -= HandleFOVChanged;
        }


        private void HandleFOVChanged(float newFov)
        {
            if (_playerCamera != null && IsOwner)
            {
                _playerCamera.fieldOfView = newFov;
            }
        }

        private void Update()
        {
            IsSprinting = false;
            if (!GameModeHelper.CanLocalControl(this))
            {
                return;
            }

            if (Hellfire.UI.GameplayHUD.BlocksGameplayInput)
            {
                ApplyGravityOnly();
                return;
            }

            // Click chuột trái vào màn hình Game tự động khóa chuột (trừ khi đang mở bảng chọn thẻ hoặc menu)
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !_isCursorLocked)
            {
                if (Hellfire.UI.ShrineChoiceModalUI.Instance == null || !Hellfire.UI.ShrineChoiceModalUI.Instance.IsOpen)
                {
                    SetCursorLock(true);
                }
            }

            if (!Hellfire.UI.GameplayHUD.HandlesPause) HandleCursorToggle();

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

            if (_isCursorLocked)
            {
                HandleLook();
            }

            HandleMovement();
        }

        private void HandleCursorToggle()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                SetCursorLock(!_isCursorLocked);
            }
        }

        public void SetCursorLock(bool locked)
        {
            _isCursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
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

        /// <summary>
        /// Thêm lực giật lùi (Pushback) khi bắn các loại súng hạng nặng.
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
            bool wantsSprint = Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
            bool isMovingBackward = moveInput.y < -0.1f;
            IsSprinting = UpdateSprintStamina(wantsSprint && !isMovingBackward && moveInput.sqrMagnitude > 0.01f);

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

            // 5. Xử lý nhảy (Space)
            if (grounded && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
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
            _verticalVelocity += _gravity * Time.deltaTime;
            _characterController.Move(Vector3.up * (_verticalVelocity * Time.deltaTime));
        }

        /// <summary>
        /// Dịch chuyển chủ sở hữu nhân vật an toàn do Server yêu cầu (Mục 2.1.1).
        /// Thứ tự bắt buộc: (a) tắt CharacterController -> (b) đặt transform.position/rotation -> (c) NetworkTransform.Teleport -> (d) bật lại CharacterController.
        /// </summary>
        [ClientRpc]
        public void TeleportOwnerClientRpc(Vector3 targetPosition, Quaternion targetRotation, ClientRpcParams clientRpcParams = default)
        {
            if (!IsOwner && !GameModeHelper.IsOffline) return;

            if (_characterController != null)
            {
                _characterController.enabled = false;
            }

            transform.position = targetPosition;
            transform.rotation = targetRotation;

            var netTransform = GetComponent<NetworkTransform>();
            if (netTransform != null && netTransform.IsSpawned)
            {
                netTransform.Teleport(targetPosition, targetRotation, transform.localScale);
            }

            if (_characterController != null)
            {
                _characterController.enabled = true;
            }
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
