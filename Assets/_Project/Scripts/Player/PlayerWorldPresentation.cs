using System;
using Hellfire.Combat;
using Unity.Netcode;
using UnityEngine;

namespace Hellfire.Player
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(110)]
    public sealed class PlayerWorldPresentation : NetworkBehaviour
    {
        [Serializable]
        private sealed class HeldWeapon
        {
            public GameObject Model;
            public Transform Muzzle;
            public Transform Support;
            public WeaponData Data;
        }

        private const byte NoWeapon = 7;
        private const ushort SlotMask = 7;
        private const ushort AimFlag = 1 << 3;
        private const ushort ReloadFlag = 1 << 4;
        private const ushort SprintFlag = 1 << 5;
        private const ushort AirborneFlag = 1 << 6;
        private const float SendInterval = 1f / 12f;
        private const float MuzzleFlashSeconds = .065f;
        private static readonly int X = Animator.StringToHash("MoveX");
        private static readonly int Y = Animator.StringToHash("MoveY");
        private static readonly int Speed = Animator.StringToHash("Speed");
        private static readonly int LongGun = Animator.StringToHash("LongGun");
        private static readonly int Reload = Animator.StringToHash("Reload");
        private static readonly int ReloadSpeed = Animator.StringToHash("ReloadSpeed");
        private static readonly int Fire = Animator.StringToHash("Fire");
        private static readonly int Airborne = Animator.StringToHash("Airborne");
        private static readonly int Downed = Animator.StringToHash("Downed");
        private static readonly int Fall = Animator.StringToHash("Fall");
        private static readonly int Revive = Animator.StringToHash("Revive");
        private static readonly int Dead = Animator.StringToHash("Dead");
        private static readonly int Hit = Animator.StringToHash("Hit");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Animator _rig;
        [SerializeField] private SkinnedMeshRenderer _skin;
        [SerializeField] private Transform _chest;
        [SerializeField] private Transform _socket;
        [SerializeField] private Transform _gun;
        [SerializeField] private Transform _leftUpper;
        [SerializeField] private Transform _leftForearm;
        [SerializeField] private Transform _leftHand;
        [SerializeField] private SpriteRenderer _muzzleFlash;
        [SerializeField] private HeldWeapon[] _weapons;

        // The current weapon and intent already owned by the local player are presentation data.
        // The server sends the shot cue only after accepting the existing hitscan request.
        private readonly NetworkVariable<ushort> _pose = new(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private readonly NetworkVariable<sbyte> _lookPitch = new(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private Health _health;
        private PlayerIdentity _identity;
        private PlayerMovement _movement;
        private WeaponController _weapon;
        private MaterialPropertyBlock _badge;
        private Vector3 _lastPosition;
        private Vector3 _velocity;
        private float _nextSnapshot;
        private float _previousHealth;
        private float _pitch;
        private float _aim;
        private float _kickAt = float.NegativeInfinity;
        private float _flashUntil;
        private float _fireSlotUntil;
        private Color _muzzleTint;
        private byte _fireSlot;
        private bool _hasSample;
        private bool _downed;
        private bool _dead;
        private int _slot = NoWeapon;
        private int _lastColor = -1;

        internal void UseOperatorSkin()
        {
            if (_skin) _skin.enabled = false;
        }

        internal bool HasRig => _rig != null && _rig.runtimeAnimatorController != null;

        internal static byte WeaponSlot(string id) => id switch
        {
            "pistol" => 0,
            "smg" => 1,
            "shotgun" => 2,
            "rifle" => 3,
            _ => NoWeapon
        };

        private void Awake()
        {
            _health = GetComponent<Health>();
            _identity = GetComponent<PlayerIdentity>();
            _movement = GetComponent<PlayerMovement>();
            _weapon = GetComponent<WeaponController>();
            if (_muzzleFlash != null) _muzzleTint = _muzzleFlash.color;
            if (_rig != null) _rig.gameObject.SetActive(false);
        }

        public override void OnNetworkSpawn()
        {
            if (!HasRig) return;
            _rig.gameObject.SetActive(!IsOwner);
            _hasSample = false;
            _nextSnapshot = 0f;
            _lastColor = -1;
        }

        public override void OnNetworkDespawn()
        {
            if (_muzzleFlash != null) _muzzleFlash.enabled = false;
            if (_rig != null) _rig.gameObject.SetActive(false);
            _hasSample = false;
        }

        private void Publish()
        {
            if (Time.unscaledTime < _nextSnapshot) return;
            _nextSnapshot = Time.unscaledTime + SendInterval;
            ushort next = WeaponSlot(_weapon.CurrentWeaponData?.WeaponId);
            if (_weapon.IsAimingDownSights) next |= AimFlag;
            if (_weapon.IsReloading) next |= ReloadFlag;
            if (_movement.IsSprinting) next |= SprintFlag;
            if (!_movement.IsGrounded) next |= AirborneFlag;
            if (_pose.Value != next) _pose.Value = next;
            var camera = _movement.PlayerCamera;
            if (camera == null) return;
            var pitch = (sbyte)Mathf.RoundToInt(-Mathf.Asin(Mathf.Clamp(camera.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg);
            if (_lookPitch.Value != pitch) _lookPitch.Value = pitch;
        }

        private void LateUpdate()
        {
            if (!IsSpawned || !HasRig) return;
            if (IsOwner)
            {
                Publish();
                return;
            }

            float dt = Time.deltaTime;
            Vector3 world = transform.position;
            Vector3 moved = world - _lastPosition;
            moved.y = 0f;
            Vector3 measured = _hasSample && moved.sqrMagnitude < 2.25f && dt > 0f ? moved / dt : Vector3.zero;
            _velocity = Vector3.Lerp(_velocity, Vector3.ClampMagnitude(measured, 12f), 1f - Mathf.Exp(-13f * dt));
            var local = transform.InverseTransformDirection(_velocity) / Mathf.Max(.1f, _movement.WalkSpeed);
            ushort pose = _pose.Value;
            float range = (pose & SprintFlag) != 0 ? 1.6f : 1f;
            var move = Vector2.ClampMagnitude(new Vector2(local.x, local.z), range);
            _rig.SetFloat(X, move.x, .07f, dt);
            _rig.SetFloat(Y, move.y, .07f, dt);
            _rig.SetFloat(Speed, move.magnitude, .09f, dt);
            _rig.SetBool(Airborne, (pose & AirborneFlag) != 0);

            bool downed = _health.IsDowned.Value;
            bool dead = _health.IsDead.Value;
            float health = _health.CurrentHealth.Value;
            if (!_hasSample || downed != _downed) _rig.SetBool(Downed, downed);
            if (!_hasSample || dead != _dead) _rig.SetBool(Dead, dead);
            if (!dead)
            {
                if (downed && (!_hasSample || !_downed)) _rig.SetTrigger(Fall);
                else if (!downed && _downed) _rig.SetTrigger(Revive);
                else if (!downed && _hasSample && health < _previousHealth) _rig.SetTrigger(Hit);
            }

            _lastPosition = world;
            _previousHealth = health;
            _hasSample = true;
            _downed = downed;
            _dead = dead;
            RefreshIdentity();

            int slot = Time.time < _fireSlotUntil ? _fireSlot : pose & SlotMask;
            bool recovering = _rig.GetCurrentAnimatorStateInfo(0).IsName("Revive") ||
                              _rig.GetNextAnimatorStateInfo(0).IsName("Revive");
            bool armed = !downed && !dead && !recovering && slot < _weapons.Length;
            _rig.SetLayerWeight(1, armed ? 1f : 0f);
            SelectWeapon(armed ? slot : NoWeapon);
            if (!armed)
            {
                _rig.ResetTrigger(Fire);
                _rig.SetBool(Reload, false);
                _muzzleFlash.enabled = false;
                return;
            }

            bool reloading = (pose & ReloadFlag) != 0;
            _rig.SetBool(Reload, reloading);
            HeldWeapon weapon = _weapons[slot];
            if (weapon.Model == null) return;
            _pitch = Mathf.Lerp(_pitch, Mathf.Clamp(_lookPitch.Value, -48f, 48f), 1f - Mathf.Exp(-15f * dt));
            _aim = Mathf.MoveTowards(_aim, (pose & AimFlag) != 0 ? 1f : 0f, dt * 10f);
            float reloadPose = reloading ? Mathf.Sin(Mathf.PI * Mathf.Clamp01(_rig.GetCurrentAnimatorStateInfo(1).normalizedTime)) : 0f;
            float kick = Mathf.Clamp01(1f - (Time.time - _kickAt) * 15f);
            if (_skin.isVisible)
            {
                _chest.rotation = Quaternion.AngleAxis(_pitch * .45f - 4f * _aim, transform.right) * _chest.rotation;
                _gun.SetPositionAndRotation(_socket.position,
                    transform.rotation * Quaternion.Euler(_pitch + 7f - _aim * 8f - kick * 6f + reloadPose * 12f,
                                                         reloadPose * -16f, reloadPose * 27f));
                // Ease off the foregrip while the support hand reaches for the magazine.
                float supportWeight = 1f - Mathf.SmoothStep(0f, 1f, reloadPose);
                if (supportWeight > .001f) SupportWeapon(weapon.Support.position, supportWeight);
            }

            if (Time.time < _flashUntil && _skin.isVisible)
            {
                _muzzleFlash.enabled = true;
                _muzzleFlash.transform.position = weapon.Muzzle.position;
                var tint = _muzzleTint;
                tint.a *= Mathf.Clamp01((_flashUntil - Time.time) / MuzzleFlashSeconds);
                _muzzleFlash.color = tint;
                var camera = PlayerMovement.LocalInstance?.PlayerCamera;
                if (camera != null) _muzzleFlash.transform.rotation = camera.transform.rotation;
            }
            else _muzzleFlash.enabled = false;
        }

        private void SelectWeapon(int slot)
        {
            if (slot == _slot) return;
            for (int i = 0; i < _weapons.Length; i++)
                if (_weapons[i].Model != null) _weapons[i].Model.SetActive(i == slot);
            _slot = slot;
            if (slot >= _weapons.Length) return;
            _rig.SetBool(LongGun, slot != 0);
            _rig.SetFloat(ReloadSpeed, 1f / Mathf.Max(.05f, _weapons[slot].Data.ReloadTime));
        }

        private void RefreshIdentity()
        {
            if (_identity == null || _identity.ColorIndex.Value == _lastColor) return;
            _lastColor = _identity.ColorIndex.Value;
            _badge ??= new MaterialPropertyBlock();
            _badge.SetColor(BaseColor, Color.Lerp(new Color(.36f, .38f, .39f), _identity.Color, .68f));
            _skin.SetPropertyBlock(_badge, 1);
        }

        private void SupportWeapon(Vector3 target, float weight)
        {
            Vector3 shoulder = _leftUpper.position;
            Vector3 elbow = _leftForearm.position;
            Vector3 hand = _leftHand.position;
            Quaternion handPose = _leftHand.rotation;
            Vector3 goal = Vector3.Lerp(hand, target, weight) - shoulder;
            float length = goal.magnitude;
            if (length < .025f) return;

            float upper = Vector3.Distance(shoulder, elbow);
            float lower = Vector3.Distance(elbow, hand);
            float distance = Mathf.Clamp(length, Mathf.Abs(upper - lower) + .003f, upper + lower - .003f);
            Vector3 direction = goal / length;
            Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, direction);
            if (bend.sqrMagnitude < .00001f)
                bend = Vector3.ProjectOnPlane(-transform.up, direction);
            if (bend.sqrMagnitude < .00001f)
                bend = Vector3.ProjectOnPlane(-transform.right, direction);
            bend.Normalize();
            float along = (upper * upper - lower * lower + distance * distance) / (2f * distance);
            Vector3 joint = shoulder + direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, upper * upper - along * along));
            _leftUpper.rotation = Quaternion.FromToRotation(elbow - shoulder, joint - shoulder) * _leftUpper.rotation;
            _leftForearm.rotation = Quaternion.FromToRotation(_leftHand.position - _leftForearm.position,
                shoulder + direction * distance - _leftForearm.position) * _leftForearm.rotation;
            _leftHand.rotation = handPose;
        }

        internal void PlayAcceptedShot(byte slot)
        {
            if (IsOwner || !HasRig || slot >= _weapons.Length || !_rig.isActiveAndEnabled ||
                _health.IsDowned.Value || _health.IsDead.Value) return;

            _fireSlot = slot;
            _fireSlotUntil = Time.time + .18f;
            _kickAt = Time.time;
            _flashUntil = Time.time + MuzzleFlashSeconds;
            SelectWeapon(slot);
            _rig.SetBool(Reload, false);
            _rig.SetTrigger(Fire);
        }
    }
}
