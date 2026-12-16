// Script: PlayerStamina.cs
// Mục đích: Module quản lý bể thể lực (Stamina) độc lập, dễ lắp ghép cho Sprint, Jump, Slide, Dash, Skill.
//           Chạy cục bộ trên máy Owner / Offline (Zero-GC, không đồng bộ CurrentStamina từng frame qua mạng).
// Môi trường thực thi: Client (Owner) & Offline.

using System;
using Hellfire.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public class PlayerStamina : NetworkBehaviour
    {
        [Header("Stamina Settings")]
        [Tooltip("Lượng thể lực tối đa cơ bản")]
        [SerializeField] private float _baseMaxStamina = 100f;

        [Tooltip("Tốc độ hồi thể lực mỗi giây khi ngừng tiêu hao")]
        [SerializeField] private float _regenPerSecond = 18f;

        [Tooltip("Thời gian chờ (giây) sau lần tiêu hao gần nhất trước khi bắt đầu hồi")]
        [SerializeField] private float _regenDelay = 1.2f;

        [Tooltip("Tỷ lệ thể lực tối thiểu cần hồi lại sau khi kiệt sức (IsExhausted) trước khi dùng tiếp")]
        [Range(0.05f, 0.9f)]
        [SerializeField] private float _exhaustedRecoveryThreshold = 0.2f;

        private Health _health;
        private PlayerStats _playerStats;

        private float _currentStamina;
        private float _regenDelayTimer;
        private bool _isExhausted;
        private bool _consumedThisFrame;
        private bool _wasDownedOrDead;

        // Bộ nhớ đệm tránh bắn event thừa khi giá trị chưa đổi
        private float _lastNotifiedStamina = -1f;
        private float _lastNotifiedMax = -1f;
        private bool _lastNotifiedExhausted;

        public float MaxStamina => Mathf.Max(1f, _baseMaxStamina + (_playerStats != null ? _playerStats.CurrentBonusMaxStamina : 0f));
        public float CurrentStamina => _currentStamina;
        public float NormalizedStamina => MaxStamina > 0f ? Mathf.Clamp01(_currentStamina / MaxStamina) : 0f;
        public bool IsExhausted => _isExhausted;
        public bool CanSprint => !_isExhausted && _currentStamina > 0.01f;
        public bool CanSlide => !_isExhausted && _currentStamina >= 15f;
        public void ResetStamina() { _currentStamina = MaxStamina; _isExhausted = false; }

        public bool DrainSprintStamina(float amount)
        {
            if (amount <= 0f) return true;
            if (_isExhausted || _currentStamina <= 0.01f) return false;
            _currentStamina = Mathf.Max(0f, _currentStamina - amount);
            _consumedThisFrame = true;
            if (_currentStamina <= 0.01f) _isExhausted = true;
            return true;
        }

        public bool TryConsumeSlideCost(float cost = 15f)
        {
            if (_isExhausted || _currentStamina < cost) return false;
            _currentStamina = Mathf.Max(0f, _currentStamina - cost);
            _consumedThisFrame = true;
            if (_currentStamina <= 0.01f) _isExhausted = true;
            return true;
        }

        /// <summary>
        /// Sự kiện thông báo cho HUD khi Stamina thay đổi >= 0.01f hoặc đổi trạng thái kiệt sức (current, max, isExhausted).
        /// </summary>
        public event Action<float, float, bool> OnStaminaChanged;

        private void Awake()
        {
            _health = GetComponent<Health>();
            _playerStats = GetComponent<PlayerStats>();
            _currentStamina = MaxStamina;
        }

        private void OnEnable()
        {
            if (_playerStats != null)
            {
                _playerStats.OnMaxStaminaChanged += HandleMaxStaminaChanged;
            }
            if (_health != null)
            {
                _health.OnRevived += RestoreFull;
            }
        }

        private void OnDisable()
        {
            if (_playerStats != null)
            {
                _playerStats.OnMaxStaminaChanged -= HandleMaxStaminaChanged;
            }
            if (_health != null)
            {
                _health.OnRevived -= RestoreFull;
            }
        }

        private void Start()
        {
            if (GameModeHelper.IsOffline && !IsSpawned)
            {
                InitializeLocalStamina();
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsOwner)
            {
                InitializeLocalStamina();
            }
        }

        private void InitializeLocalStamina()
        {
            _currentStamina = MaxStamina;
            _regenDelayTimer = 0f;
            _isExhausted = false;
            _consumedThisFrame = false;
            _wasDownedOrDead = false;
            NotifyStaminaChanged(force: true);
        }

        private void Update()
        {
            // Chỉ xử lý trên máy Owner hoặc chế độ Offline
            if (!GameModeHelper.CanLocalControl(this)) return;

            if (IsPlayerDownedOrDead())
            {
                _wasDownedOrDead = true;
                _consumedThisFrame = false;
                return;
            }

            // Vừa thoát trạng thái gục/chết (hồi sinh) -> hồi đầy thể lực
            if (_wasDownedOrDead)
            {
                _wasDownedOrDead = false;
                RestoreFull();
                return;
            }

            // Tạm dừng hồi phục trong đúng frame đang có hành động tiêu hao liên tục
            if (_consumedThisFrame)
            {
                _consumedThisFrame = false;
                return;
            }

            if (_regenDelayTimer > 0f)
            {
                _regenDelayTimer = Mathf.Max(0f, _regenDelayTimer - Time.deltaTime);
                return;
            }

            float max = MaxStamina;
            if (_currentStamina < max)
            {
                _currentStamina = Mathf.Min(max, _currentStamina + _regenPerSecond * Time.deltaTime);
                if (_isExhausted && _currentStamina >= max * _exhaustedRecoveryThreshold)
                {
                    _isExhausted = false;
                }
                NotifyStaminaChanged();
            }
            else if (_isExhausted)
            {
                _isExhausted = false;
                NotifyStaminaChanged();
            }
        }

        // ================= BỘ API DÙNG CHUNG CHO SPRINT / JUMP / SLIDE / DASH / SKILL =================

        /// <summary>
        /// Kiểm tra nhanh xem còn đủ lượng thể lực yêu cầu hay không.
        /// </summary>
        public bool HasStamina(float amount, bool ignoreExhaustion = false)
        {
            if (!enabled || IsPlayerDownedOrDead()) return false;
            if (!ignoreExhaustion && _isExhausted) return false;
            return _currentStamina >= Mathf.Max(0f, amount);
        }

        /// <summary>
        /// Tiêu hao thể lực 1 lần cho các hành động tức thời (Jump, Slide, Dash, Active Skill).
        /// </summary>
        public bool TryConsume(float amount, bool ignoreExhaustion = false)
        {
            if (!GameModeHelper.CanLocalControl(this) || !enabled || IsPlayerDownedOrDead()) return false;

            float safeAmount = Mathf.Max(0f, amount);
            if (!ignoreExhaustion && _isExhausted) return false;
            if (_currentStamina < safeAmount) return false;

            _currentStamina = Mathf.Max(0f, _currentStamina - safeAmount);
            _regenDelayTimer = _regenDelay;
            _consumedThisFrame = true;

            if (_currentStamina <= 0.001f)
            {
                _currentStamina = 0f;
                _isExhausted = true;
            }

            NotifyStaminaChanged();
            return true;
        }

        /// <summary>
        /// Tiêu hao thể lực liên tục theo giây cho các hành động giữ phím (Sprint, giữ Skill, bám tường).
        /// Tự động tạm dừng hồi phục trong frame đang tiêu hao; trả về false nếu cạn lực hoặc đang kiệt sức.
        /// </summary>
        public bool TryConsumeContinuous(float costPerSecond, float deltaTime)
        {
            if (!GameModeHelper.CanLocalControl(this) || !enabled || IsPlayerDownedOrDead()) return false;

            if (_isExhausted || _currentStamina <= 0.001f)
            {
                if (_currentStamina <= 0.001f && !_isExhausted)
                {
                    _currentStamina = 0f;
                    _isExhausted = true;
                    NotifyStaminaChanged();
                }
                return false;
            }

            float cost = Mathf.Max(0f, costPerSecond) * Mathf.Max(0f, deltaTime);
            _currentStamina = Mathf.Max(0f, _currentStamina - cost);
            _regenDelayTimer = _regenDelay;
            _consumedThisFrame = true;

            if (_currentStamina <= 0.001f)
            {
                _currentStamina = 0f;
                _isExhausted = true;
            }

            NotifyStaminaChanged();
            return !_isExhausted;
        }

        /// <summary>
        /// Hồi thêm một lượng thể lực (bình hồi lực, buff, hiệu ứng kỹ năng).
        /// </summary>
        public void Restore(float amount)
        {
            if (!GameModeHelper.CanLocalControl(this) || amount <= 0f) return;

            float max = MaxStamina;
            _currentStamina = Mathf.Min(max, _currentStamina + amount);
            if (_isExhausted && _currentStamina >= max * _exhaustedRecoveryThreshold)
            {
                _isExhausted = false;
            }
            NotifyStaminaChanged();
        }

        /// <summary>
        /// Hồi đầy toàn bộ thanh thể lực và xóa trạng thái kiệt sức.
        /// </summary>
        public void RestoreFull()
        {
            if (!GameModeHelper.CanLocalControl(this)) return;

            _currentStamina = MaxStamina;
            _isExhausted = false;
            _regenDelayTimer = 0f;
            NotifyStaminaChanged(force: true);
        }

        private bool IsPlayerDownedOrDead()
        {
            if (_health == null) return false;
            return _health.IsDownedValue || _health.IsDeadValue;
        }

        private void HandleMaxStaminaChanged(float bonusMaxStamina)
        {
            if (!GameModeHelper.CanLocalControl(this)) return;
            _currentStamina = Mathf.Clamp(_currentStamina, 0f, MaxStamina);
            NotifyStaminaChanged(force: true);
        }

        private void NotifyStaminaChanged(bool force = false)
        {
            float max = MaxStamina;
            if (!force &&
                Mathf.Abs(_currentStamina - _lastNotifiedStamina) < 0.01f &&
                Mathf.Abs(max - _lastNotifiedMax) < 0.01f &&
                _isExhausted == _lastNotifiedExhausted)
            {
                return;
            }

            _lastNotifiedStamina = _currentStamina;
            _lastNotifiedMax = max;
            _lastNotifiedExhausted = _isExhausted;
            OnStaminaChanged?.Invoke(_currentStamina, max, _isExhausted);
        }
    }
}
