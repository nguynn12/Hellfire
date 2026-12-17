using System.Collections.Generic;
using Hellfire.Networking;
using Hellfire.Player;
using Hellfire.UI;
using Hellfire.WeaponDevelopment;
using UnityEngine;

namespace Hellfire.Combat
{
    [DisallowMultipleComponent]
    public sealed class WeaponViewmodelPresenter : MonoBehaviour
    {
        private readonly Dictionary<WeaponData, (GameObject Model, Vector3 Muzzle)> _models = new();
        private WeaponController _controller;
        private PlayerMovement _movement;
        private CharacterController _character;
        private Health _health;
        private WeaponAimDownSights _ads;
        private HellsWhisperReloadPresenter _pistolPresenter;
        private FpsArmsPresenter _arms;
        private Renderer _placeholder;
        private GameObject _model;
        private Vector3 _muzzle;
        private WeaponData _firedWeapon;
        private float _fireTime = float.NegativeInfinity;
        private float _lowered = 1f;
        private float _sprintBlend, _travelBlend, _phase;
        private bool _wasVisible;
        private ViewmodelPose _reloadPose;
        internal WeaponPresentationAudio Audio { get; private set; }

        public WeaponData PresentedWeapon { get; private set; }
        public bool CanShow { get; private set; }
        internal float DrawWeight => 1f - _lowered;
        internal float SprintWeight => _sprintBlend;
        internal float TravelWeight => _travelBlend;
        internal float FireResponse { get; private set; }
        internal ViewmodelPose ReloadPose => _reloadPose;
        internal ViewmodelPose CurrentPose { get; private set; }
        internal Transform ArmsAnchor => _model != null ? _model.transform :
            PresentedWeapon?.WeaponId == "pistol" ? _pistolPresenter?.PresentationPivot : null;

        private void Awake()
        {
            _controller = GetComponentInParent<WeaponController>();
            _movement = GetComponentInParent<PlayerMovement>();
            _character = GetComponentInParent<CharacterController>();
            _health = GetComponentInParent<Health>();
            _ads = GetComponent<WeaponAimDownSights>();
            _pistolPresenter = GetComponent<HellsWhisperReloadPresenter>();
            _arms = GetComponent<FpsArmsPresenter>();
            _placeholder = transform.Find("GunMesh")?.GetComponent<Renderer>();
        }

        private void OnEnable()
        {
            if (_controller == null) return;
            _controller.OnWeaponFired += Fired;
            _controller.OnReloadStateChanged += ReloadChanged;
        }

        private void OnDisable()
        {
            if (_controller != null)
            {
                _controller.OnWeaponFired -= Fired;
                _controller.OnReloadStateChanged -= ReloadChanged;
            }
            CanShow = false;
            HideView();
        }

        private void Fired()
        {
            _firedWeapon = _controller.CurrentWeaponData;
            _fireTime = Time.time;
            LocalAudio()?.Fire(_firedWeapon);
            if (_firedWeapon != null && TryGetMuzzle(PlayerWorldPresentation.WeaponSlot(_firedWeapon.WeaponId), out var muzzle))
                CombatEffects.Muzzle(muzzle, transform.forward, _firedWeapon.WeaponId);
        }

        private void ReloadChanged(bool active)
        {
            if (active) LocalAudio()?.Reload(_controller.CurrentWeaponData, _controller.ActiveReloadDuration);
            else Audio?.EndReload();
        }

        private WeaponPresentationAudio LocalAudio()
        {
            if (!GameModeHelper.CanLocalControl(_controller) || _controller.PresentationAudioSource == null) return null;
            return Audio ??= new WeaponPresentationAudio(_controller.PresentationAudioSource);
        }

        private void LateUpdate()
        {
            if (_controller == null || !GameModeHelper.CanLocalControl(_controller)) return;

            CanShow = (_health == null || (!_health.IsDowned.Value && !_health.IsDead.Value)) &&
                (GameManager.Instance == null || GameManager.Instance.CanPlayerMove());

            if (!CanShow)
            {
                if (_wasVisible) HideView();
                return;
            }

            _wasVisible = true;
            var target = _controller.CurrentWeaponData;
            if (PresentedWeapon == null) Show(target);
            float dt = Time.deltaTime;
            var profile = WeaponPresentationMotion.For(PresentedWeapon?.WeaponId);
            if (PresentedWeapon != target)
            {
                _lowered = Mathf.MoveTowards(_lowered, 1f, dt / .075f);
                if (_lowered >= 1f)
                {
                    Show(target);
                    if (!_controller.IsReloading) LocalAudio()?.Equip(target);
                    profile = WeaponPresentationMotion.For(target?.WeaponId);
                }
            }
            else
                _lowered = Mathf.MoveTowards(_lowered, 0f, dt / profile.DrawTime);

            bool matched = PresentedWeapon == target && target != null;
            bool reloading = matched && _controller.IsReloading;
            float aim = _ads == null ? (_controller.IsAimingDownSights ? 1f : 0f) : _ads.AimProgress;
            float relaxed = 1f - Mathf.Clamp01(aim);
            Vector3 velocity = _character != null ? _character.velocity : Vector3.zero;
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            bool canPose = !reloading && !GameplayHUD.BlocksGameplayInput && matched;
            float response = 1f - Mathf.Exp(-12f * dt);
            _travelBlend = Mathf.Lerp(_travelBlend, canPose ? Mathf.Clamp01(speed / 4.5f) : 0f, response);
            _sprintBlend = Mathf.Lerp(_sprintBlend, canPose && _movement != null && _movement.IsSprinting && speed > .4f ? relaxed : 0f, response);
            _phase = Mathf.Repeat(_phase + dt * Mathf.Lerp(1.6f, 3.2f, _travelBlend), 1024f);
            float stride = _phase * (2f * Mathf.PI);
            float lateral = Mathf.Sin(stride);
            float step = .5f - .5f * Mathf.Cos(stride * 2f);
            float breathing = Mathf.Sin(Time.time * 2.1f);
            float walk = Mathf.Clamp01(_travelBlend - _sprintBlend * .55f);
            var ambient = new ViewmodelPose(
                new Vector3(lateral * walk * .0022f, breathing * .0013f + step * walk * .0025f, -step * walk * .0018f),
                new Vector3((step - .5f) * walk * .46f, lateral * walk * .18f, lateral * walk * .47f));
            if (reloading) ambient = default;
            var pose = ambient * (relaxed * profile.Weight) + profile.Sprint * _sprintBlend
                + WeaponPresentationMotion.Draw(profile, _lowered, !matched);

            float sinceFire = Time.time - _fireTime;
            FireResponse = matched && !reloading && _firedWeapon == target && sinceFire < profile.FireRecovery
                ? WeaponPresentationMotion.FireEnvelope(profile, sinceFire) : 0f;
            pose += new ViewmodelPose(new Vector3(0f, profile.FireKick * .22f, -profile.FireKick),
                new Vector3(-profile.FireKick * 65f, 0f, profile.FireKick * 75f)) * (FireResponse * Mathf.Lerp(1f, .38f, aim) / (1f + _controller.RecoilBonus.Value));

            var reloadTarget = reloading ? WeaponPresentationMotion.Reload(target.WeaponId, _controller.ReloadProgress) : default;
            _reloadPose = reloading ? reloadTarget : ViewmodelPose.Blend(_reloadPose, default, 1f - Mathf.Exp(-24f * dt));
            float hipLift = _arms != null ? _arms.HipLift(PresentedWeapon?.WeaponId) : 0f;
            // Keep the glove and receiver visible at hip height. The calibrated ADS pose is unchanged.
            CurrentPose = pose + _reloadPose + new ViewmodelPose(Vector3.up * (hipLift * relaxed * relaxed), Vector3.zero);
            if (_model != null) ApplyPose(_model.transform, Vector3.zero, CurrentPose);
        }

        internal static void ApplyPose(Transform root, Vector3 restPosition, ViewmodelPose pose)
        {
            root.SetLocalPositionAndRotation(restPosition + pose.Position, Quaternion.Euler(pose.Angles));
        }

        internal bool TryGetMuzzle(byte slot, out Vector3 point)
        {
            point = default;
            if (!CanShow || PresentedWeapon == null || slot != PlayerWorldPresentation.WeaponSlot(PresentedWeapon.WeaponId))
                return false;
            if (_model == null) return _pistolPresenter != null && _pistolPresenter.TryGetMuzzle(out point);
            point = _model.transform.TransformPoint(_muzzle);
            return true;
        }

        internal static Vector3 FrontSocket(Transform root, Renderer model)
        {
            if (model == null) return Vector3.forward * .12f;
            Bounds bounds = model.localBounds;
            var toRoot = root.worldToLocalMatrix * model.localToWorldMatrix;
            Vector3 minimum = Vector3.one * float.PositiveInfinity;
            Vector3 maximum = Vector3.one * float.NegativeInfinity;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z));
                Vector3 local = toRoot.MultiplyPoint3x4(corner);
                minimum = Vector3.Min(minimum, local);
                maximum = Vector3.Max(maximum, local);
            }
            return new Vector3((minimum.x + maximum.x) * .5f, Mathf.Lerp(minimum.y, maximum.y, .76f), maximum.z + .014f);
        }

        private void HideView()
        {
            Audio?.Stop();
            if (_model != null) _model.SetActive(false);
            if (_placeholder != null) _placeholder.enabled = false;
            _model = null;
            PresentedWeapon = null;
            CurrentPose = default;
            _reloadPose = default;
            _lowered = 1f;
            _travelBlend = _sprintBlend = FireResponse = 0f;
            _firedWeapon = null;
            _fireTime = float.NegativeInfinity;
            _wasVisible = false;
        }

        private void Show(WeaponData current)
        {
            if (_model != null) _model.SetActive(false);
            _model = null;
            _reloadPose = default;
            PresentedWeapon = current;
            bool ritual = current != null && current.WeaponId == "pistol" &&
                          _pistolPresenter != null && _pistolPresenter.enabled;
            if (current != null && !ritual && current.ViewmodelPrefab != null)
            {
                if (!_models.TryGetValue(current, out var cached))
                {
                    var instance = Instantiate(current.ViewmodelPrefab, transform, false);
                    instance.name = "EquippedViewmodel_" + current.WeaponId;
                    foreach (var item in instance.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = gameObject.layer;
                    cached = (instance, FrontSocket(instance.transform, instance.GetComponentInChildren<MeshRenderer>()));
                    _models.Add(current, cached);
                }
                (_model, _muzzle) = cached;
                _model.SetActive(true);
            }
            if (_placeholder != null) _placeholder.enabled = _model == null && !ritual;
        }
    }
}
