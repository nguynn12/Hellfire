using System;
using Hellfire.Player;
using UnityEngine;

namespace Hellfire.Combat
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WeaponViewmodelPresenter))]
    [DefaultExecutionOrder(1050)]
    public sealed class FpsArmsPresenter : MonoBehaviour
    {
        [Serializable]
        private sealed class Grip
        {
            public Vector3 MainWrist, MainFingerDirection, MainPalmBack;
            public Vector3 SupportWrist, SupportFingerDirection, SupportPalmBack;
            public Vector3 ReleaseOffset, ReleaseRotation;
            public AnimationCurve Release;
            [Range(0f, 95f)] public float MainCurl, SupportCurl;
            [Range(0f, .2f)] public float HipLift;
        }

        [SerializeField] private GameObject _armsPrefab;
        [SerializeField] private Grip[] _grips;
        private WeaponViewmodelPresenter _weapon;
        private WeaponController _controller;
        private WeaponAimDownSights _ads;
        private Transform _camera;
        private GameObject _instance;
        private Arm _right, _left;
        private float _supportRelease;
        private int _slot = -1;

        private void Awake()
        {
            _weapon = GetComponent<WeaponViewmodelPresenter>();
            _controller = GetComponentInParent<WeaponController>();
            _ads = GetComponent<WeaponAimDownSights>();
            _camera = GetComponentInParent<Camera>()?.transform;
        }

        internal float HipLift(string weaponId)
        {
            int slot = PlayerWorldPresentation.WeaponSlot(weaponId);
            return _grips != null && slot < _grips.Length ? _grips[slot].HipLift : 0f;
        }

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            if (_instance != null) Destroy(_instance);
        }

        private void Hide()
        {
            if (_instance != null && _instance.activeSelf) _instance.SetActive(false);
            _supportRelease = 0f;
            _slot = -1;
        }

        private void LateUpdate()
        {
            var space = _weapon.ArmsAnchor;
            int slot = PlayerWorldPresentation.WeaponSlot(_weapon.PresentedWeapon?.WeaponId);
            if (_camera == null || !_weapon.CanShow || space == null || _grips == null || slot >= _grips.Length || _armsPrefab == null)
            {
                Hide();
                return;
            }

            if (_instance == null)
            {
                _instance = Instantiate(_armsPrefab, _camera, false);
                _instance.name = "Explorer FPS Arms";
                foreach (var node in _instance.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = gameObject.layer;
                _right = new Arm(_instance.transform, "R");
                _left = new Arm(_instance.transform, "L");
            }
            if (!_instance.activeSelf) _instance.SetActive(true);

            var grip = _grips[slot];
            if (_slot != slot)
            {
                _slot = slot;
                _supportRelease = 0f;
            }
            float release = _controller.IsReloading && _weapon.PresentedWeapon == _controller.CurrentWeaponData
                ? grip.Release.Evaluate(_controller.ReloadProgress) : 0f;
            _supportRelease = Mathf.Lerp(_supportRelease, release, 1f - Mathf.Exp(-23f * Time.deltaTime));
            float fire = Mathf.Max(0f, _weapon.FireResponse);
            float aim = _ads != null ? _ads.AimProgress : 0f;
            var carry = _weapon.SprintWeight;
            var bend = new Vector3(0f, -.98f, -.22f);
            var rightShoulder = new Vector3(.25f, -.50f, .04f);
            var leftShoulder = new Vector3(-.21f, -.50f, .10f);
            _right.Pose(_camera, rightShoulder, bend + Vector3.right * (.55f - .2f * aim + .22f * carry),
                space.TransformPoint(grip.MainWrist), space.rotation * Quaternion.LookRotation(grip.MainFingerDirection, grip.MainPalmBack),
                grip.MainCurl + fire * 9f, 20f + fire * 5f);

            var turn = Quaternion.Euler(grip.ReleaseRotation * _supportRelease);
            Vector3 releaseOffset = grip.ReleaseOffset * _supportRelease;
            // The ritual mount is scaled. The release stroke remains in camera-world metres.
            Vector3 supportTarget = space.TransformPoint(grip.SupportWrist) + space.rotation * releaseOffset;
            _left.Pose(_camera, leftShoulder, bend - Vector3.right * (.48f - .15f * aim),
                supportTarget, space.rotation * turn * Quaternion.LookRotation(grip.SupportFingerDirection, grip.SupportPalmBack),
                Mathf.Lerp(grip.SupportCurl, slot == 0 ? 8f : 23f, _supportRelease), Mathf.Lerp(22f, 4f, _supportRelease));
        }

        private sealed class Arm
        {
            private readonly Transform _upper, _forearm, _hand, _fingers, _thumb;
            private readonly Quaternion _upperRest, _forearmRest, _handBasis, _fingerRest, _thumbRest;
            private readonly Vector3 _fingerCurlAxis, _thumbCurlAxis;
            private readonly float _upperLength, _forearmLength;

            internal Arm(Transform root, string side)
            {
                _upper = root.Find("upper_arm." + side);
                _forearm = _upper.Find("forearm." + side);
                _hand = _forearm.Find("hand." + side);
                _fingers = _hand.Find("fingers." + side);
                _thumb = _hand.Find("thumb." + side);
                _upperRest = _upper.localRotation;
                _forearmRest = _forearm.localRotation;
                _upperLength = Vector3.Distance(_upper.position, _forearm.position);
                _forearmLength = Vector3.Distance(_forearm.position, _hand.position);

                Vector3 finger = _fingers.position - _hand.position;
                Quaternion restBasis = Quaternion.LookRotation(finger, root.up);
                _handBasis = Quaternion.Inverse(restBasis) * _hand.rotation;
                _fingerRest = _fingers.localRotation;
                _thumbRest = _thumb.localRotation;
                _fingerCurlAxis = _fingers.InverseTransformDirection(restBasis * Vector3.right);
                _thumbCurlAxis = _thumb.InverseTransformDirection(restBasis * Vector3.up) * (side == "R" ? -1f : 1f);
            }

            internal void Pose(Transform camera, Vector3 shoulder, Vector3 pole, Vector3 goal,
                Quaternion aim, float fingerCurl, float thumbCurl)
            {
                _upper.localRotation = _upperRest;
                _forearm.localRotation = _forearmRest;
                Vector3 start = camera.TransformPoint(shoulder);
                Vector3 line = goal - start;
                float measured = line.magnitude;
                if (measured < .0001f) return;
                Vector3 reach = line / measured;
                float distance = Mathf.Clamp(measured, Mathf.Abs(_upperLength - _forearmLength) + .005f,
                    _upperLength + _forearmLength - .035f);
                // Anatomical segment lengths stay fixed. Move the off-screen shoulder if needed.
                start += reach * (measured - distance);
                _upper.position = start;
                Vector3 fold = Vector3.ProjectOnPlane(camera.TransformDirection(pole), reach).normalized;
                float along = (_upperLength * _upperLength - _forearmLength * _forearmLength + distance * distance) / (2f * distance);
                Vector3 elbow = start + reach * along + fold * Mathf.Sqrt(Mathf.Max(0f, _upperLength * _upperLength - along * along));
                _upper.rotation = Quaternion.FromToRotation(_forearm.position - start, elbow - start) * _upper.rotation;
                _forearm.rotation = Quaternion.FromToRotation(_hand.position - _forearm.position, goal - _forearm.position) * _forearm.rotation;
                _hand.rotation = aim * _handBasis;
                _fingers.localRotation = _fingerRest * Quaternion.AngleAxis(fingerCurl, _fingerCurlAxis);
                _thumb.localRotation = _thumbRest * Quaternion.AngleAxis(thumbCurl, _thumbCurlAxis);
            }
        }
    }
}
