using System;
using Hellfire.Player;
using UnityEngine;

namespace Hellfire.Combat
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1050)]
    public sealed class FpsArmsPresenter : MonoBehaviour
    {
        [Serializable]
        private sealed class Grip
        {
            public Vector3 PresentationOffset;
            [Range(.5f, 1.6f)] public float VisualScale = 1f;
            public Vector3 MainWrist, MainFingerDirection, MainPalmBack;
            public Vector3 SupportWrist, SupportFingerDirection, SupportPalmBack;
            public Vector3 ReleaseOffset, ReleaseRotation;
            public AnimationCurve Release;
            [Range(0f, 95f)] public float MainCurl, SupportCurl;
            [Range(0f, .2f)] public float HipLift;
        }

        [SerializeField] private Grip[] _grips;
        private PlayerMovement _movement;
        private WeaponController _controller;
        private Transform _camera;
        private FloorAvatar _avatar;
        private Arm _right, _left;
        private float _supportRelease;
        private int _slot = -1;
        private FloorReload _reload;
        private Transform _scaledVisual;
        private Vector3 _originalScale;

        private void Awake()
        {
            _movement = GetComponentInParent<PlayerMovement>();
            _controller = GetComponentInParent<WeaponController>();
            _camera = GetComponentInParent<Camera>()?.transform;
        }

        internal float HipLift(string weaponId)
        {
            int slot = PlayerWorldPresentation.WeaponSlot(weaponId);
            return _grips != null && slot < _grips.Length ? _grips[slot].HipLift : 0f;
        }

        private void OnDisable() => Hide();

        public void Bind(FloorAvatar avatar)
        {
            _avatar = avatar;
            if (avatar.IsSwat)
            {
                // These two view meshes have their origin at the centre, unlike the rifle.
                var compact = _grips[1];
                compact.MainWrist = new Vector3(.042f,-.086f,-.067f);
                compact.SupportWrist = new Vector3(-.055f,-.098f,.085f);
                var heavy = _grips[2];
                heavy.MainWrist = new Vector3(.041f,-.071f,-.171f);
                heavy.SupportWrist = new Vector3(-.052f,-.044f,.128f);
            }
            _right = new Arm(avatar, "Right");
            _left = new Arm(avatar, "Left");
        }

        private Vector3 _observerPosition;
        private Quaternion _observerRotation = Quaternion.identity;
        private float _nextPose;
        private bool _remote;
        private Vector3 _lastPosition;
        private float _stride, _travel;

        internal void BindRemote(FloorAvatar avatar)
        {
            Bind(avatar);
            _remote = true;
            _lastPosition = _movement.transform.position;
        }

        private void PoseRemote()
        {
            var root = _movement.transform;
            var space = _controller.WorldVisual;
            int slot = PlayerWorldPresentation.WeaponSlot(_controller.CurrentWeaponData?.WeaponId);
            if (!space || slot < 0 || slot >= _grips.Length) return;
            var grip = _grips[slot];
            if (_scaledVisual != space)
            {
                _scaledVisual = space;
                _originalScale = space.localScale;
                if (slot == 0 || slot == 3)
                    _reload = FloorReload.Bind(space, slot == 3);
                else _reload = null;
                space.SetParent(_avatar.transform, false);
                space.gameObject.SetActive(true);
                // Match each view mesh without scaling the grip coordinates.
                if (space.Find("Model_Mesh") is Transform model)
                    model.localScale = Vector3.one * (slot switch {0=>.11f,1=>.003f,2=>2.8f,_=>3.8f});
                space.localScale = _originalScale * Mathf.Max(1f, grip.VisualScale);
            }
            float distance = Vector3.ProjectOnPlane(root.position - _lastPosition, Vector3.up).magnitude;
            _lastPosition = root.position;
            float dt = Mathf.Max(.0001f, Time.deltaTime);
            _travel = Mathf.Lerp(_travel, Mathf.Clamp01(distance / (dt * 3f)), 1f - Mathf.Exp(-12f * dt));
            _stride += Mathf.Min(distance, 6f * dt) * 2.8f;
            float sway = Mathf.Sin(_stride) * _travel;
            var anchor = slot == 0 ? new Vector3(.06f,1.39f,.59f) : new Vector3(.115f,1.39f,.46f);
            anchor += new Vector3(.018f * sway, -.031f * Mathf.Abs(sway), 0);
            space.SetLocalPositionAndRotation(anchor, Quaternion.Euler(7f + 5f * _travel, -5f + 2f * sway, -3f));
            if (_controller.IsSpawned)
            {
                var pose = _controller.SwatPose.Value;
                float norm = Quaternion.Dot(pose.Rotation, pose.Rotation);
                if (pose.Slot == slot && norm > .99f && norm < 1.01f && pose.Position.sqrMagnitude < 6f
                    && pose.Reload >= 0 && pose.Reload <= 1)
                {
                    float blend = _slot == slot ? 1f - Mathf.Exp(-30f * dt) : 1f;
                    _slot = slot;
                    _observerPosition = Vector3.Lerp(_observerPosition, pose.Position, blend);
                    _observerRotation = Quaternion.Slerp(_observerRotation, pose.Rotation, blend);
                    space.SetLocalPositionAndRotation(_observerPosition, _observerRotation);
                    PoseHands(root, space, slot, grip, pose.Reload, 0, 0, _travel);
                    return;
                }
            }
            _right.Pose(root, new Vector3(.65f,-1f,-.2f), space.TransformPoint(grip.MainWrist),
                space.rotation * Quaternion.LookRotation(grip.MainFingerDirection, grip.MainPalmBack), grip.MainCurl, 26f);
            _left.Pose(root, new Vector3(-.45f,-1f,-.2f), space.TransformPoint(grip.SupportWrist),
                space.rotation * Quaternion.LookRotation(grip.SupportFingerDirection, grip.SupportPalmBack), grip.SupportCurl, 48f);
        }

        private void Hide()
        {
            if (_scaledVisual) _scaledVisual.localScale = _originalScale;
            _reload?.Reset();
            _reload = null;
            _scaledVisual = null;
            _supportRelease = 0f;
            if (_controller) _controller.FloorViewOffset = Vector3.zero;
            _slot = -1;
        }

        private void LateUpdate()
        {
            if (_remote) { PoseRemote(); return; }
            var space = _controller.ActiveVisual;
            int slot = PlayerWorldPresentation.WeaponSlot(_controller.CurrentWeaponData?.WeaponId);
            if (!_camera || !_camera.gameObject.activeInHierarchy || !space || !space.gameObject.activeInHierarchy ||
                _grips == null || slot >= _grips.Length || !_avatar)
            {
                Hide();
                return;
            }

            var grip = _grips[slot];
            if (_scaledVisual != space)
            {
                if (_scaledVisual) _scaledVisual.localScale = _originalScale;
                _reload?.Reset();
                _reload = slot == 0 || slot == 3 ? FloorReload.Bind(space, slot == 3) : null;
                _scaledVisual = space;
                _originalScale = space.localScale;
                space.localScale = _originalScale * (grip.VisualScale > 0 ? grip.VisualScale : 1f);
            }
            // The controller applies this offset in Update. Match the new mesh on the switch frame too.
            var nextOffset = slot == 0 || slot == 3 ? grip.PresentationOffset :
                _avatar.IsSwat ? new Vector3(.145f,-.126f,.276f) : new Vector3(.16f,.035f,.245f);
            if (_controller.CurrentWeaponData.name == "Winter1")
                nextOffset = new Vector3(.158f,-.127f,.231f);
            else if (_controller.CurrentWeaponData.name == "Tactical1")
                nextOffset = new Vector3(.147f,-.123f,.229f);
            else if (_avatar.IsSwat && slot == 2)
                nextOffset = new Vector3(.168f,-.143f,.268f);
            if (_slot != slot && !_controller.IsAimingDownSights)
                space.localPosition += nextOffset - _controller.FloorViewOffset;
            _controller.FloorViewOffset = nextOffset;
            if (_slot != slot)
            {
                _slot = slot;
                _supportRelease = 0f;
            }
            float release = _controller.IsReloading
                ? grip.Release.Evaluate(_controller.ReloadProgress) : 0f;
            _supportRelease = Mathf.Lerp(_supportRelease, release, 1f - Mathf.Exp(-23f * Time.deltaTime));
            float fire = Mathf.Clamp01(_controller.IsReloading ? 0 : Mathf.Abs(Mathf.DeltaAngle(0, space.localEulerAngles.x)) / 10f);
            float aim = _controller.IsAimingDownSights ? 1f : 0f;
            var carry = _movement.IsSprinting ? 1f : 0f;
            float progress = _controller.ReloadProgress;
            if (_controller.IsSpawned && _controller.IsOwner && Time.unscaledTime >= _nextPose)
            {
                _nextPose = Time.unscaledTime + .05f;
                var root = _movement.transform;
                _controller.SwatPose.Value = new WeaponController.ArmPose {
                    Position = root.InverseTransformPoint(space.position),
                    Rotation = Quaternion.Inverse(root.rotation) * space.rotation,
                    Slot = slot, Reload = progress
                };
            }
            PoseHands(_camera, space, slot, grip, progress, fire, aim, carry);
        }

        private void PoseHands(Transform basis, Transform space, int slot, Grip grip,
            float progress, float fire, float aim, float carry)
        {
            var bend = new Vector3(0f, -.98f, -.22f);
            // Follow the tilt envelope so the wrist returns to the original idle pose.
            float tilt = slot == 3 && progress > 0
                ? FloorReload.Lift(progress) : 0f;
            bool winter = _controller.CurrentWeaponData.name == "Winter1";
            var wrist = (winter ? new Vector3(.039f,-.059f,-.054f) : grip.MainWrist) + new Vector3(-.011f,.003f,-.003f) * tilt;
            var fingers = grip.MainFingerDirection + new Vector3(.06f,.22f,0f) * tilt;
            _right.Pose(basis, bend + Vector3.right * (.55f - .2f * aim + .22f * carry),
                space.TransformPoint(wrist), space.rotation * Quaternion.LookRotation(fingers, grip.MainPalmBack),
                grip.MainCurl + fire * 3f + 6f * tilt, 20f + fire * 5f + 12f * tilt, tilt);

            bool swatSupport = _avatar.IsSwat && slot != 0;
            var support = winter ? new Vector3(-.054f,-.027f,.145f) : swatSupport && slot == 3 ? new Vector3(-.062f,-.018f,.041f) : grip.SupportWrist;
            var direction = swatSupport ? new Vector3(1f,.185f,.46f) : grip.SupportFingerDirection;
            var back = swatSupport ? new Vector3(-.075f,-1f,.08f) : grip.SupportPalmBack;
            float closed = swatSupport ? 32f : grip.SupportCurl;
            var turn = Quaternion.Euler(grip.ReleaseRotation * _supportRelease);
            Vector3 releaseOffset = grip.ReleaseOffset * _supportRelease;
            Vector3 supportTarget = space.TransformPoint(support) + space.rotation * releaseOffset;
            Quaternion facing = space.rotation * turn * Quaternion.LookRotation(direction, back);
            float curl = Mathf.Lerp(closed, slot == 0 ? 8f : 23f, _supportRelease);
            float thumb = Mathf.Lerp(48f, 8f, _supportRelease);
            if (_reload != null)
            {
                supportTarget = space.TransformPoint(support);
                facing = space.rotation * Quaternion.LookRotation(direction, back);
                curl = closed;
                thumb = 48f;
                _reload.Sample(progress, ref supportTarget, ref facing, ref curl, ref thumb);
            }
            _left.Pose(basis, bend - Vector3.right * (swatSupport ? .54f : (slot == 3 ? .04f : .28f) - .12f * aim),
                supportTarget, facing, curl, thumb, visualRotation: space.rotation, supportGrip: swatSupport
                    ? 1f - Mathf.SmoothStep(0, 1, Mathf.Min(progress, 1f-progress) / .16f) : 0f);
        }

        // Both camera modes animate the same bones in the imported bind pose.
        private sealed class Arm
        {
            readonly Transform upper, forearm, hand, thumbTip;
            readonly Transform[] digits = new Transform[15];
            readonly Quaternion basis;
            readonly Vector3 curlAxis;
            readonly float a, b, mirror;
            readonly bool swat;
            readonly FloorAvatar avatar;
            readonly Vector3 shoulderRest;

            internal Arm(FloorAvatar avatar, string side)
            {
                this.avatar = avatar;
                upper = avatar.Bone(side+"Arm");
                forearm = avatar.Bone(side+"ForeArm");
                hand = avatar.Bone(side+"Hand");
                swat = avatar.IsSwat;
                if (swat && side == "Left") thumbTip = avatar.Bone("LeftHandThumb4");
                shoulderRest = upper.localPosition;
                a = forearm.localPosition.magnitude;
                b = hand.localPosition.magnitude;
                mirror = side == "Right" ? 1 : -1;
                int i = 0;
                foreach (string digit in new[]{"Index","Middle","Ring","Pinky","Thumb"})
                    for(int n=1;n<=3;n++) digits[i++] = avatar.Bone(side+"Hand"+digit+n);
                var forward = digits[3].localPosition.normalized;
                var lateral = (digits[0].localPosition-digits[9].localPosition).normalized;
                var back = Vector3.Cross(lateral,forward)*mirror;
                basis = Quaternion.Inverse(Quaternion.LookRotation(forward,back));
                curlAxis = Vector3.Cross(forward,-back).normalized;
            }

            internal void Pose(Transform camera, Vector3 pole, Vector3 goal,
                Quaternion aim, float curl, float thumb, float rifleTilt = 0f, float supportGrip = 0f, Quaternion visualRotation = default)
            {
                // The sleeve-only camera has no torso. Keep the elbow below the frame
                // as the camera pitches, without moving the shared hand target.
                if (avatar.SleeveView)
                {
                    var towardElbow = camera.TransformDirection(new Vector3(mirror * .44f,-.88f,-.92f)).normalized;
                    var joint = goal + towardElbow * b;
                    var shoulder = joint + camera.TransformDirection(new Vector3(mirror*.32f,.13f,-1f)).normalized * a;
                    upper.position = shoulder;
                    upper.rotation = Quaternion.FromToRotation(forearm.position-shoulder,joint-shoulder)*upper.rotation;
                    forearm.rotation = Quaternion.FromToRotation(hand.position-forearm.position,goal-forearm.position)*forearm.rotation;
                }
                else
                {
                    upper.localPosition = shoulderRest;
                    if (swat)
                    {
                        // Let the shoulder follow the short imported arm chain without scaling the glove.
                        var rest = upper.parent.TransformPoint(shoulderRest);
                        var delta = goal - rest;
                        upper.position = rest + delta.normalized * Mathf.Clamp(delta.magnitude - (a+b-.026f),0,.22f);
                    }
                    var start = upper.position;
                    var line = goal - start;
                    var reach = line.normalized;
                    float distance = Mathf.Clamp(line.magnitude,Mathf.Abs(a-b)+.003f,a+b-.003f);
                    var fold = Vector3.ProjectOnPlane(camera.TransformDirection(pole),reach).normalized;
                    float along = (a*a-b*b+distance*distance)/(2*distance);
                    var elbow = start + reach*along + fold*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
                    upper.rotation = Quaternion.FromToRotation(forearm.position-start,elbow-start)*upper.rotation;
                    forearm.rotation = Quaternion.FromToRotation(hand.position-forearm.position,goal-forearm.position)*forearm.rotation;
                }
                hand.rotation = aim * basis;
                // Taper the silhouette from index to little finger and relax the outer
                // joints as the support hand opens. All rotations use the imported bind pose.
                for (int finger = 0; finger < 4; finger++)
                {
                    int i = finger * 3;
                    float bend = curl * (finger switch { 0 => .86f, 1 => .97f, 2 => 1.02f, _ => 1.06f });
                    // Open the end joints independently as the rifle rolls into view.
                    float relax = rifleTilt * (finger switch { 0 => 13f, 1 => 10f, 2 => 4f, _ => 2f });
                    float fan = (finger - 1.5f) * Mathf.Lerp(3f, -.9f, curl / 65f);
                    digits[i].localRotation = Quaternion.AngleAxis(fan * mirror, basis * Vector3.up)
                        * Quaternion.AngleAxis(bend * 1.09f - relax * .26f, curlAxis);
                    digits[i+1].localRotation = Quaternion.AngleAxis(bend * 1.13f - relax, curlAxis);
                    digits[i+2].localRotation = Quaternion.AngleAxis(bend * .74f - relax * .85f, curlAxis);
                }
                // The extended thumb chain has a different rest axis from the four fingers.
                var thumbAxis = new Vector3(-.11f * mirror, .025f, .98f);
                var thumbDirection = aim * Quaternion.AngleAxis(mirror*thumb*.15f,Vector3.up) * thumbAxis;
                digits[12].rotation = Quaternion.FromToRotation(digits[13].position-digits[12].position,
                    thumbDirection) * digits[12].rotation;
                digits[13].localRotation = Quaternion.AngleAxis(thumb*.38f,curlAxis);
                digits[14].localRotation = Quaternion.AngleAxis(thumb*.25f,curlAxis);
                if (supportGrip > 0f && thumbTip)
                {
                    // Follow the same shallow arc in both views, relaxing during hand-off.
                    BendToward(digits[12], digits[13], visualRotation * new Vector3(.08f,.78f,1f), supportGrip);
                    BendToward(digits[13], digits[14], visualRotation * new Vector3(.07f,.32f,1f), supportGrip);
                    BendToward(digits[14], thumbTip, visualRotation * new Vector3(.11f,-.12f,1f), supportGrip);
                }
            }

            static void BendToward(Transform joint, Transform end, Vector3 direction, float weight)
            {
                var delta = Quaternion.FromToRotation(end.position - joint.position, direction);
                joint.rotation = Quaternion.Slerp(Quaternion.identity, delta, weight) * joint.rotation;
            }
        }
    }
}
