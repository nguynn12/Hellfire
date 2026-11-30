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
        private readonly Dictionary<WeaponData, GameObject> _models = new();
        private WeaponController _controller;
        private PlayerMovement _movement;
        private CharacterController _character;
        private Health _health;
        private WeaponAimDownSights _ads;
        private HellsWhisperReloadPresenter _pistolPresenter;
        private Renderer _placeholder;
        private GameObject _model;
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

        private void Awake()
        {
            _controller = GetComponentInParent<WeaponController>();
            _movement = GetComponentInParent<PlayerMovement>();
            _character = GetComponentInParent<CharacterController>();
            _health = GetComponentInParent<Health>();
            _ads = GetComponent<WeaponAimDownSights>();
            _pistolPresenter = GetComponent<HellsWhisperReloadPresenter>();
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
            float cadence = Mathf.Sin(_phase * (2f * Mathf.PI));
            float breathing = Mathf.Sin(Time.time * 2.1f);
            float walk = Mathf.Clamp01(_travelBlend - _sprintBlend * .55f);
            var ambient = new ViewmodelPose(
                new Vector3(cadence * walk * .0028f, breathing * .0015f + Mathf.Abs(cadence) * walk * .003f, 0f),
                new Vector3(cadence * walk * .48f, 0f, cadence * walk * .62f));
            if (reloading) ambient = default;
            var pose = ambient * (relaxed * profile.Weight) + profile.Sprint * _sprintBlend
                + profile.Lower * Mathf.SmoothStep(0f, 1f, _lowered);

            float sinceFire = Time.time - _fireTime;
            FireResponse = matched && !reloading && _firedWeapon == target && sinceFire < profile.FireRecovery
                ? Mathf.Exp(-5f * sinceFire / profile.FireRecovery) : 0f;
            pose += new ViewmodelPose(new Vector3(0f, profile.FireKick * .22f, -profile.FireKick),
                new Vector3(-profile.FireKick * 65f, 0f, profile.FireKick * 75f)) * (FireResponse * Mathf.Lerp(1f, .38f, aim));

            var reloadTarget = reloading ? WeaponPresentationMotion.Reload(target.WeaponId, _controller.ReloadProgress) : default;
            _reloadPose = reloading ? reloadTarget : ViewmodelPose.Blend(_reloadPose, default, 1f - Mathf.Exp(-24f * dt));
            CurrentPose = pose + _reloadPose;
            if (_model != null) ApplyPose(_model.transform, Vector3.zero, CurrentPose);
        }

        internal static void ApplyPose(Transform root, Vector3 restPosition, ViewmodelPose pose)
        {
            root.SetLocalPositionAndRotation(restPosition + pose.Position, Quaternion.Euler(pose.Angles));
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
                if (!_models.TryGetValue(current, out _model))
                {
                    _model = Instantiate(current.ViewmodelPrefab, transform, false);
                    _model.name = "EquippedViewmodel_" + current.WeaponId;
                    foreach (var item in _model.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = gameObject.layer;
                    _models.Add(current, _model);
                }
                _model.SetActive(true);
            }
            if (_placeholder != null) _placeholder.enabled = _model == null && !ritual;
        }
    }
}
