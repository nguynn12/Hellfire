using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace Hellfire.Dungeon
{
    /// <summary>
    /// Cổng sắt đồng bộ qua Netcode (NetworkVariable isLocked), hỗ trợ 3D Audio SFX và rung camera nhẹ khi sập.
    /// </summary>
    [DisallowMultipleComponent]
    public class NetworkedRoomGate : NetworkBehaviour
    {
        [Header("Gate Visual & Physics")]
        [SerializeField] private Transform _gatePanel;
        [SerializeField] private BoxCollider _gateCollider;
        [SerializeField] private NavMeshObstacle _navObstacle;

        [Header("Motion Settings")]
        [SerializeField] private float _openHeight = 3.8f;
        [SerializeField] private float _closeDuration = 0.25f;
        [SerializeField] private float _openDuration = 1.3f;
        [SerializeField] private float _cameraShakeRadius = 8f;

        [Header("Audio Slots - Drag SFX Here")]
        [SerializeField] private AudioSource _audioSource;
        [SerializeField] private AudioClip sfxGateSlam;
        [SerializeField] private AudioClip sfxGateOpen;
        [SerializeField] private AudioClip sfxGateLockedBump;

        public NetworkVariable<bool> isLocked = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private bool _isAnimating;
        private bool _targetLocked;
        private float _animElapsed;
        private float _animStartY;
        private float _animEndY;
        private float _animDuration;
        private bool _slamSfxPlayed;

        private void Awake()
        {
            if (_gatePanel == null) _gatePanel = transform.Find("GatePanel");
            if (_gatePanel != null) _gatePanel.gameObject.SetActive(true);
            if (_audioSource == null) _audioSource = GetComponent<AudioSource>();
            ApplyImmediate(false);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            isLocked.OnValueChanged += HandleLockedChanged;
            ApplyImmediate(isLocked.Value);
        }

        public override void OnNetworkDespawn()
        {
            isLocked.OnValueChanged -= HandleLockedChanged;
            base.OnNetworkDespawn();
        }

        public void SetLockedServer(bool locked)
        {
            Debug.Log($"[NetworkedRoomGate] {gameObject.name} SetLockedServer({locked}), IsSpawned={IsSpawned}");
            if (IsSpawned)
            {
                if (!IsServer) return;
                if (isLocked.Value == locked) return;
                isLocked.Value = locked;
            }
            else
            {
                if (_targetLocked == locked) return;
                HandleLockedChanged(_targetLocked, locked);
            }
        }

        private void HandleLockedChanged(bool previousValue, bool newValue)
        {
            StartAnimation(newValue);
            if (!newValue)
            {
                if (IsSpawned) PlayGateAudioClientRpc(false);
                else PlayGateAudioLocal(false);
            }
        }

        private void StartAnimation(bool lockGate)
        {
            _targetLocked = lockGate;
            _isAnimating = true;
            _animElapsed = 0f;
            _slamSfxPlayed = false;
            _animStartY = _gatePanel != null ? _gatePanel.localPosition.y : (lockGate ? _openHeight : 0f);
            _animEndY = lockGate ? 0f : _openHeight;
            _animDuration = lockGate ? Mathf.Max(0.05f, _closeDuration) : Mathf.Max(0.05f, _openDuration);

            if (lockGate)
            {
                if (_gateCollider != null) _gateCollider.enabled = true;
                if (_navObstacle != null)
                {
                    _navObstacle.carving = true;
                    _navObstacle.enabled = true;
                }
            }
        }

        private void Update()
        {
            if (!_isAnimating) return;

            _animElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_animElapsed / _animDuration);
            // Heavy slam acceleration when closing, smooth ease when opening
            float eased = _targetLocked ? (t * t) : (1f - (1f - t) * (1f - t));

            if (_gatePanel != null)
            {
                Vector3 pos = _gatePanel.localPosition;
                pos.y = Mathf.Lerp(_animStartY, _animEndY, eased);
                _gatePanel.localPosition = pos;
            }

            if (t >= 1f)
            {
                _isAnimating = false;
                if (_targetLocked && !_slamSfxPlayed)
                {
                    _slamSfxPlayed = true;
                    if (IsSpawned)
                    {
                        if (IsServer) PlayGateAudioClientRpc(true);
                    }
                    else
                    {
                        PlayGateAudioLocal(true);
                    }
                    TryShakeNearbyCamera();
                }
                else if (!_targetLocked)
                {
                    if (_gateCollider != null) _gateCollider.enabled = false;
                    if (_navObstacle != null) _navObstacle.enabled = false;
                }
            }
        }

        private void ApplyImmediate(bool locked)
        {
            _targetLocked = locked;
            _isAnimating = false;
            if (_gatePanel != null)
            {
                Vector3 pos = _gatePanel.localPosition;
                pos.y = locked ? 0f : _openHeight;
                _gatePanel.localPosition = pos;
            }
            if (_gateCollider != null) _gateCollider.enabled = locked;
            if (_navObstacle != null)
            {
                _navObstacle.carving = true;
                _navObstacle.enabled = locked;
            }
        }

        [ClientRpc]
        private void PlayGateAudioClientRpc(bool isSlam)
        {
            PlayGateAudioLocal(isSlam);
        }

        private void PlayGateAudioLocal(bool isSlam)
        {
            if (_audioSource == null) return;
            AudioClip clip = isSlam ? sfxGateSlam : sfxGateOpen;
            if (clip != null) _audioSource.PlayOneShot(clip);
        }

        private float _lastBumpTime = -10f;
        private const float BumpCooldownSeconds = 0.8f;

        public void PlayLockedBump()
        {
            if (Time.time - _lastBumpTime < BumpCooldownSeconds) return;
            _lastBumpTime = Time.time;

            if (_audioSource != null && sfxGateLockedBump != null)
            {
                _audioSource.PlayOneShot(sfxGateLockedBump);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!_targetLocked) return;
            if (other.CompareTag("Player") || other.GetComponentInParent<Hellfire.Player.PlayerMovement>() != null)
            {
                PlayLockedBump();
            }
        }

        private void TryShakeNearbyCamera()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            float dist = Vector3.Distance(cam.transform.position, transform.position);
            if (dist <= _cameraShakeRadius)
            {
                // Lightweight local impulse hook (no GC)
                cam.transform.localPosition += UnityEngine.Random.insideUnitSphere * 0.04f;
            }
        }
    }
}
