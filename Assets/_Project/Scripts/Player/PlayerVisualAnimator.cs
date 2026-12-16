using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Player
{
    /// <summary>
    /// Quản lý hiển thị model góc nhìn thứ 3 (ẩn với LocalPlayerBody trên camera của chủ sở hữu)
    /// và đồng bộ tham số Animator (Speed, IsGrounded) qua Netcode / Offline.
    /// </summary>
    public class PlayerVisualAnimator : NetworkBehaviour
    {
        private const string LocalPlayerBodyLayerName = "LocalPlayerBody";

        [Header("References")]
        [SerializeField] private Transform _characterModelRoot;
        [SerializeField] private Animator _animator;
        [SerializeField] private CharacterController _characterController;
        [SerializeField] private Camera _playerCamera;

        [Header("Animator Smoothing")]
        [SerializeField] private float _dampTime = 0.08f;

        private readonly NetworkVariable<float> _netSpeed = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private readonly NetworkVariable<bool> _netIsGrounded = new NetworkVariable<bool>(
            true,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");

        private bool _hasSpeedParam;
        private bool _hasGroundedParam;
        private float _smoothedSpeed;

        private bool IsLocalOrOffline =>
            NetworkManager.Singleton == null ||
            !NetworkManager.Singleton.IsListening ||
            IsOwner;

        private void Awake()
        {
            if (_characterModelRoot == null)
                _characterModelRoot = transform.Find("CharacterModel_ThirdPerson");
            if (_animator == null && _characterModelRoot != null)
                _animator = _characterModelRoot.GetComponentInChildren<Animator>(true);
            if (_characterController == null)
                _characterController = GetComponent<CharacterController>();
            if (_playerCamera == null)
                _playerCamera = GetComponentInChildren<Camera>(true);

            CacheAnimatorParameters();
        }

        private void Start()
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                ApplyVisibilityLayer(isLocal: true);
            }
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            ApplyVisibilityLayer(isLocal: IsOwner);
        }

        private void CacheAnimatorParameters()
        {
            if (_animator == null || _animator.runtimeAnimatorController == null) return;

            foreach (AnimatorControllerParameter param in _animator.parameters)
            {
                if (param.nameHash == SpeedHash) _hasSpeedParam = true;
                else if (param.nameHash == IsGroundedHash) _hasGroundedParam = true;
            }
        }

        private void ApplyVisibilityLayer(bool isLocal)
        {
            int localBodyLayer = LayerMask.NameToLayer(LocalPlayerBodyLayerName);
            int targetLayer = (isLocal && localBodyLayer >= 0) ? localBodyLayer : 0;

            if (_characterModelRoot != null)
            {
                SetLayerRecursively(_characterModelRoot.gameObject, targetLayer);
            }

            if (isLocal && _playerCamera != null && localBodyLayer >= 0)
            {
                _playerCamera.cullingMask &= ~(1 << localBodyLayer);
            }
        }

        private static void SetLayerRecursively(GameObject obj, int layer)
        {
            obj.layer = layer;
            foreach (Transform child in obj.transform)
            {
                SetLayerRecursively(child.gameObject, layer);
            }
        }

        private void Update()
        {
            if (_animator == null) return;

            float targetSpeed;
            bool grounded;

            if (IsLocalOrOffline)
            {
                Vector3 vel = _characterController != null ? _characterController.velocity : Vector3.zero;
                vel.y = 0f;
                targetSpeed = vel.magnitude;
                grounded = _characterController == null || _characterController.isGrounded;

                if (IsSpawned && IsOwner)
                {
                    _netSpeed.Value = targetSpeed;
                    _netIsGrounded.Value = grounded;
                }
            }
            else
            {
                targetSpeed = _netSpeed.Value;
                grounded = _netIsGrounded.Value;
            }

            _smoothedSpeed = Mathf.Lerp(_smoothedSpeed, targetSpeed, Time.deltaTime / Mathf.Max(0.01f, _dampTime));

            if (_hasSpeedParam)
                _animator.SetFloat(SpeedHash, _smoothedSpeed);
            if (_hasGroundedParam)
                _animator.SetBool(IsGroundedHash, grounded);
        }
    }
}
