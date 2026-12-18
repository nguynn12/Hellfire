using ExcavationGame.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExcavationGame.Player
{
    [DefaultExecutionOrder(100)]
    public sealed class ExcavationPlayerView : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private GameObject firstPersonModel;
        [SerializeField] private Animator soldier;
        [SerializeField] private Transform worldGun;
        [SerializeField] private Transform firstPersonMuzzle;
        [SerializeField] private Transform worldMuzzle;
        [SerializeField] private Vector3 pistolGripOffset = new Vector3(-.011f, -.003f, .005f);
        private Transform rightHand;
        private Transform firstPersonHand;
        private Transform pistolGripNear;
        private Transform pistolGripFar;
        private Transform rifleSupportNear;
        private Transform rifleSupportFar;
        private Transform rifleSupportGrip;
        private Transform firstPersonLeftWrist;
        private Transform leftUpperArm;
        private Transform leftForearm;
        // Four four-bone fingers and the three-bone thumb in the FPS arm rig.
        private readonly Transform[] leftDigits = new Transform[19];
        private readonly Quaternion[] restingDigits = new Quaternion[19];
        private bool digitsPosed;
        private Vector3 leftWristPosition;
        private Quaternion leftUpperRotation;
        private Quaternion leftForearmRotation;
        private Quaternion leftWristRotation;
        private bool supportPoseApplied;
        private bool pistolShoulderAdjusted;
        private Vector3 leftArmRootPosition;
        private Quaternion leftArmRootRotation;

        private GameObject equippedWorldPrefab;
        private Transform equippedWorldModel;
        private Transform equippedWorldMuzzle;
        private Renderer[] firstPersonRenderers;
        private Renderer[] bodyRenderers;

        private readonly RaycastHit[] cameraHits = new RaycastHit[24];
        private CharacterController character;
        private WeaponController weapon;
        private PlayerMovement movement;
        private Vector3 eyeLocalPosition;
        private float boomLength;
        private float shoulderAim;
        private float cameraFov;
        private float reloadStart;
        private float rifleShotTime = float.NegativeInfinity;
        private Transform magazine;
        private Transform discardedMagazine;
        private Quaternion rifleGripRotation;
        private bool hasRifleGripRotation;
        private Vector3 armsPosition;
        private Quaternion armsRotation;
        private bool riflePoseApplied;
        private WeaponAimDownSights aim;
        public bool IsThirdPerson { get; private set; }

        private void Awake()
        {
            movement = GetComponent<PlayerMovement>();
            character = GetComponent<CharacterController>();
            weapon = GetComponent<WeaponController>();
            if (!TryGetComponent<WeaponVisualEffects>(out _) && !TryGetComponent<ExcavationShotTracer>(out _))
                gameObject.AddComponent<ExcavationShotTracer>();
            eyeLocalPosition = viewCamera.transform.localPosition;
            firstPersonRenderers = firstPersonModel.GetComponentsInChildren<Renderer>(true);
            foreach (var bone in firstPersonModel.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name.StartsWith("Bone_L.", System.StringComparison.Ordinal)
                    && int.TryParse(bone.name.Substring(7), out int number) && number >= 4 && number <= 22)
                    leftDigits[number - 4] = bone;
                switch (bone.name)
                {
                    case "Hand_R": firstPersonHand = bone; break;
                    case "Bone_R.009": pistolGripNear = bone; break;
                    case "Bone_R.010": pistolGripFar = bone; break;
                    case "Bone_L.009": rifleSupportNear = bone; break;
                    case "Bone_L.010": rifleSupportFar = bone; break;
                    case "IK_Hand_Cntrl_L": firstPersonLeftWrist = bone; break;
                    case "UpArm_L": leftUpperArm = bone; break;
                    case "Forearm_L": leftForearm = bone; break;
                }
            }
            bodyRenderers = soldier.GetComponentsInChildren<Renderer>(true);
            rightHand = soldier.GetBoneTransform(HumanBodyBones.RightHand);
            aim = viewCamera.GetComponentInChildren<WeaponAimDownSights>(true);
            cameraFov = Hellfire.Player.GameSettings.FieldOfView;
            SetThirdPerson(false);
        }

        private void OnEnable()
        {
            weapon.OnWeaponFired += Fire;
            weapon.OnReloadStateChanged += Reload;
            weapon.OnWeaponChanged += RefreshHeldWeapon;
            RefreshHeldWeapon(null);
        }

        private void OnDisable()
        {
            RestoreDigitPose();
            RestoreRiflePose();
            RestoreLeftArmPose();
            ResetMagazinePose();
            weapon.OnWeaponFired -= Fire;
            weapon.OnReloadStateChanged -= Reload;
            weapon.OnWeaponChanged -= RefreshHeldWeapon;
            SetThirdPerson(false);
        }

        private void Update()
        {
            RestoreDigitPose();
            RestoreRiflePose();
            RestoreLeftArmPose();
            if (!movement.IsOwner) return;
            if (Keyboard.current?.vKey.wasPressedThisFrame == true) SetThirdPerson(!IsThirdPerson);

            Vector3 velocity = character.velocity;
            soldier.SetFloat("Speed", new Vector2(velocity.x, velocity.z).magnitude);
        }

        public void SetThirdPerson(bool active)
        {
            IsThirdPerson = active;
            if (firstPersonRenderers != null)
                foreach (var renderer in firstPersonRenderers) renderer.forceRenderingOff = active;
            if (bodyRenderers != null)
                foreach (var renderer in bodyRenderers) renderer.forceRenderingOff = !active;
            UpdateWeaponVisibility();
            if (viewCamera != null) viewCamera.transform.localPosition = eyeLocalPosition;
            boomLength = 0;
            shoulderAim = aim != null ? aim.AimProgress : 0;
            if (active) PositionCamera();
        }

        private void RefreshHeldWeapon(string weaponName)
        {
            rifleSupportGrip = weapon.HeldModel != null ? weapon.HeldModel.Find("SupportGrip") : null;
            magazine = weapon.HeldModel != null ? weapon.HeldModel.Find("Magazine") : null;
            rifleShotTime = float.NegativeInfinity;
            hasRifleGripRotation = false;
            var prefab = weapon.CurrentWeaponData?.WorldModelPrefab;
            if (prefab != equippedWorldPrefab)
            {
                if (equippedWorldModel != null)
                {
                    equippedWorldModel.gameObject.SetActive(false);
                    Destroy(equippedWorldModel.gameObject);
                }

                equippedWorldPrefab = prefab;
                equippedWorldModel = prefab != null ? Instantiate(prefab, transform, false).transform : null;
                equippedWorldMuzzle = equippedWorldModel != null ? equippedWorldModel.Find("Muzzle") : null;
            }

            PositionHeldWeapons();
            UpdateWeaponVisibility();
        }

        private void UpdateWeaponVisibility()
        {
            if (weapon.HeldModel != null) weapon.HeldModel.gameObject.SetActive(!IsThirdPerson);
            if (equippedWorldModel != null) equippedWorldModel.gameObject.SetActive(IsThirdPerson);
            if (worldGun != null) worldGun.gameObject.SetActive(IsThirdPerson && equippedWorldModel == null);
            if (TryGetComponent<WeaponVisualEffects>(out var effects))
                effects.SetMuzzlePoint(VisibleMuzzle);
        }

        private void PositionHeldWeapons()
        {
            if (firstPersonHand != null && weapon.HeldModel != null)
            {
                var cameraTransform = viewCamera.transform;
                if (rifleSupportGrip != null && pistolGripNear != null && pistolGripFar != null)
                {
                    Vector3 grip = (pistolGripNear.position + pistolGripFar.position) * 0.5f;
                    Vector3 direction = firstPersonMuzzle.position - grip - cameraTransform.up * 0.07f;
                    Quaternion heldRotation = Quaternion.LookRotation(direction, cameraTransform.up);
                    if (!weapon.IsReloading && rifleSupportNear != null && rifleSupportFar != null)
                    {
                        Vector3 support = (rifleSupportNear.position + rifleSupportFar.position) * 0.5f;
                        Quaternion handAlignment = Quaternion.LookRotation(support - grip, cameraTransform.up);
                        Quaternion gripAlignment = Quaternion.LookRotation(rifleSupportGrip.localPosition, Vector3.up);
                        heldRotation = handAlignment * Quaternion.Inverse(gripAlignment);
                    }
                    if (magazine != null)
                    {
                        // Filter the changing grip solution in camera space so turning stays immediate.
                        Quaternion target = Quaternion.Inverse(cameraTransform.rotation) * heldRotation;
                        rifleGripRotation = hasRifleGripRotation
                            ? Quaternion.Slerp(rifleGripRotation, target, 1f - Mathf.Exp(-24f * Time.deltaTime))
                            : target;
                        hasRifleGripRotation = true;
                        heldRotation = cameraTransform.rotation * rifleGripRotation;
                    }
                    // Preserve the fitted scale while the support hand moves.
                    weapon.HeldModel.localScale = Vector3.one * 1.13f;
                    weapon.HeldModel.SetPositionAndRotation(grip, heldRotation);
                }
                else
                {
                    weapon.HeldModel.SetPositionAndRotation(firstPersonHand.position, cameraTransform.rotation);
                }
            }

            Transform visibleWorldGun = equippedWorldModel != null ? equippedWorldModel : worldGun;
            if (rightHand != null && visibleWorldGun != null)
            {
                Vector3 grip = rightHand.position;
                if (equippedWorldModel != null && weapon.CurrentWeaponData?.WeaponId == "rifle")
                    grip += transform.forward * 0.07f;
                visibleWorldGun.SetPositionAndRotation(grip, transform.rotation);
            }
        }

        private void ApplyPistolPose()
        {
            if (IsThirdPerson || weapon.CurrentWeaponData?.WeaponId != "pistol" || weapon.HeldModel == null
                || pistolGripNear == null || pistolGripFar == null) return;

            var cameraTransform = viewCamera.transform;
            Vector3 fingers = Vector3.Lerp(pistolGripNear.position, pistolGripFar.position, 0.5f);
            Vector3 grip = fingers + cameraTransform.TransformVector(pistolGripOffset);
            weapon.HeldModel.localScale = Vector3.one * 1.1f;
            float tilt = weapon.IsReloading ? Ramp(0f, .2f, ReloadProgress()) * (1f - Ramp(.84f, 1f, ReloadProgress())) : 0f;
            weapon.HeldModel.SetPositionAndRotation(grip, cameraTransform.rotation * Quaternion.Euler(-8f * tilt, -12f * tilt, -34f * tilt));

            if (rifleSupportNear == null || rifleSupportFar == null || firstPersonLeftWrist == null)
                return;

            Vector3 leftFingers = (rifleSupportNear.position + rifleSupportFar.position) * 0.5f;
            Quaternion turn = Quaternion.AngleAxis(-22f, cameraTransform.forward);
            Vector3 supportPoint = new Vector3(-.049f, -.077f, .034f);
            if (weapon.IsReloading && magazine != null) return;

            Vector3 contact = weapon.HeldModel.TransformPoint(supportPoint);
            Vector3 targetWrist = contact - turn * (leftFingers - firstPersonLeftWrist.position);
            Quaternion wristRotation = turn * firstPersonLeftWrist.rotation;
            ApplyLeftSupportPose(targetWrist, wristRotation, -cameraTransform.up * .65f);
        }

        private bool IsPistol => weapon.CurrentWeaponData?.WeaponId == "pistol";

        private void ApplyRifleMotion()
        {
            if (IsThirdPerson || magazine == null) return;
            float age = Time.time - rifleShotTime;
            float kick = !IsPistol && age < .3f ? Mathf.Exp(-age * 18f) * (1f - Mathf.Exp(-age * 115f)) : 0f;
            float lift = 0f;
            if (weapon.IsReloading)
            {
                float t = ReloadProgress();
                float settle = .10f * Ramp(.30f, .55f, t) * (1f - Ramp(.60f, .77f, t));
                lift = Ramp(0f, .23f, t) * (1f - settle) * (1f - Ramp(.81f, 1f, t));
            }
            if (kick + lift <= 0f) return;
            var rig = firstPersonModel.transform;
            armsPosition = rig.localPosition;
            armsRotation = rig.localRotation;
            riflePoseApplied = true;
            var cameraTransform = viewCamera.transform;
            rig.position += cameraTransform.TransformDirection(new Vector3(-.045f * lift,
                (IsPistol ? .105f : .13f) * lift + .008f * kick, .07f * lift - .053f * kick));
            rig.RotateAround(firstPersonHand.position, cameraTransform.right, -5f * kick);
            rig.RotateAround(firstPersonHand.position, cameraTransform.forward, (IsPistol ? 0f : 24f) * lift);
        }

        private void RestoreRiflePose()
        {
            if (!riflePoseApplied) return;
            firstPersonModel.transform.SetLocalPositionAndRotation(armsPosition, armsRotation);
            riflePoseApplied = false;
        }

        private float ReloadProgress() =>
            Mathf.Clamp01((Time.time - reloadStart) / weapon.ReloadDuration);

        private static float Ramp(float start, float end, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, t));

        private void ApplyMagazinePose()
        {
            if (magazine == null) return;
            if (IsThirdPerson || !weapon.IsReloading || firstPersonLeftWrist == null)
            {
                ResetMagazinePose();
                return;
            }

            if (discardedMagazine == null || discardedMagazine.parent != magazine.parent)
                discardedMagazine = Instantiate(magazine, magazine.parent);

            float t = ReloadProgress();
            float extract = Ramp(.13f, .34f, t);
            float fall = Mathf.Clamp01((t - .34f) / .32f);
            Vector3 release = IsPistol ? new Vector3(-.018f, -.12f, -.035f) : new Vector3(-.065f, -.11f, .015f);
            discardedMagazine.gameObject.SetActive(t < .66f);
            discardedMagazine.SetLocalPositionAndRotation(
                release * extract + new Vector3(-.25f * fall, -.48f * fall * fall, .02f * fall),
                Quaternion.Euler(-12f * extract + 75f * fall, 0f, 16f * extract + 60f * fall));

            // The replacement enters from below the frame, then pauses beneath the socket.
            Vector3 pickup = IsPistol ? new Vector3(-.075f, -.155f, .015f) : new Vector3(-.145f, -.235f, .068f);
            Vector3 aligned = IsPistol ? new Vector3(-.012f, -.12f, -.025f) : new Vector3(-.048f, -.105f, .025f);
            float present = Ramp(.46f, .69f, t);
            // Seat fully before releasing the base and reaching for the fore-end.
            float seat = Ramp(.61f, .73f, t);
            float returnToSupport = Ramp(IsPistol ? .87f : .88f, 1f, t);
            // Land the rifle palm before the last finger closes on the handguard.
            float palmTravel = IsPistol ? returnToSupport : Ramp(.88f, .975f, t);
            float arc = Mathf.Sin(Mathf.PI * palmTravel);
            Quaternion wristRoll = Quaternion.AngleAxis((IsPistol ? -13f : -15f) * arc,
                IsPistol ? viewCamera.transform.forward : weapon.HeldModel.forward);
            magazine.gameObject.SetActive(t >= .46f);
            magazine.SetLocalPositionAndRotation(
                Vector3.Lerp(Vector3.Lerp(pickup, aligned, present), Vector3.zero, seat),
                Quaternion.Euler(-18f * (1f - seat), -28f * (1f - seat), 15f * (1f - present)));

            Vector3 grip = IsPistol ? new Vector3(-.019f, -.103f, -.025f) : new Vector3(-.014f, -.085f, .065f);
            float carry = Ramp(.34f, .48f, t) * (1f - returnToSupport);
            Vector3 lowerGrip = IsPistol ? grip + Vector3.down * .009f : new Vector3(-.014f, -.093f, .077f);
            Vector3 contact = magazine.TransformPoint(Vector3.Lerp(grip, lowerGrip, carry));
            if (t < .34f)
                contact = discardedMagazine.TransformPoint(grip);
            else if (t < .46f)
                contact = magazine.parent.TransformPoint(Vector3.Lerp(release + grip, magazine.localPosition + magazine.localRotation * lowerGrip,
                    Ramp(.34f, .46f, t)));

            if (IsPistol)
                contact = Vector3.Lerp(contact, weapon.HeldModel.TransformPoint(new Vector3(-.049f, -.077f, .034f)), returnToSupport);
            else if (rifleSupportGrip != null)
                contact = Vector3.Lerp(contact, rifleSupportGrip.position, palmTravel);
            contact -= viewCamera.transform.up * (.014f * arc);
            float grasp = Ramp(.02f, .13f, t);
            Vector3 fingers = (rifleSupportNear.position + rifleSupportFar.position) * .5f;
            Vector3 fingerOffset = fingers - firstPersonLeftWrist.position;
            // Carry the replacement with the palm below its base and the knuckles
            // pointing from the elbow toward the grip throughout insertion.
            Quaternion straighten = Quaternion.FromToRotation(fingerOffset,
                contact - leftForearm.position);
            Quaternion turn = Quaternion.RotateTowards(Quaternion.identity, straighten, 52f * carry);
            turn = wristRoll * turn;
            Vector3 wrist = Vector3.Lerp(firstPersonLeftWrist.position, contact - turn * fingerOffset, grasp);
            if (IsPistol)
            {
                // Start from the normal two-hand pistol grip. Carry the sleeve, wrist
                // and fingers together so a close target cannot fold the arm back.
                Vector3 restContact = weapon.HeldModel.TransformPoint(new Vector3(-.049f, -.077f, .034f));
                Quaternion restTurn = Quaternion.AngleAxis(-22f, viewCamera.transform.forward);
                ApplyLeftSupportPose(restContact - restTurn * fingerOffset,
                    restTurn * firstPersonLeftWrist.rotation, -viewCamera.transform.up * .65f);
                if (!supportPoseApplied) return;
                Vector3 hand = (rifleSupportNear.position + rifleSupportFar.position) * .5f;
                Transform sleeve = leftUpperArm.parent;
                Vector3 elbowDirection = viewCamera.transform.TransformDirection(new Vector3(-.6f, -.9f, -.8f));
                Quaternion swing = Quaternion.FromToRotation(leftForearm.position - hand, elbowDirection);
                swing = Quaternion.Slerp(Quaternion.identity, swing, grasp * (1f - returnToSupport));
                swing = wristRoll * swing;
                Vector3 destination = Vector3.Lerp(hand, contact, grasp);
                Vector3 carriedWrist = destination + swing * (firstPersonLeftWrist.position - hand);
                Quaternion carriedRotation = swing * firstPersonLeftWrist.rotation;
                sleeve.SetPositionAndRotation(destination + swing * (sleeve.position - hand), swing * sleeve.rotation);
                firstPersonLeftWrist.SetPositionAndRotation(carriedWrist, carriedRotation);
            }
            else
            {
                ApplyLeftSupportPose(wrist, turn * firstPersonLeftWrist.rotation, reloadElbowWeight: grasp * (1f - returnToSupport));
            }
            if (IsPistol || t >= .46f)
                PoseMagazineFingers(t, t < .34f ? discardedMagazine : magazine);
            if (returnToSupport > 0f)
                PoseReturningFingers(returnToSupport);
        }

        private void PoseReturningFingers(float progress)
        {
            // Ease away from the supporting grip during travel, then let each digit settle back into its authored pose.
            for (int i = 0; i < leftDigits.Length; i++)
            {
                Transform joint = leftDigits[i];
                if (joint == null || joint.childCount == 0) continue;
                if (!digitsPosed) restingDigits[i] = joint.localRotation;
                float stagger = (i / 4) * .045f;
                float spread = Ramp(0f, .30f, progress) * (1f - Ramp(.42f + stagger, .82f + stagger, progress));
                if (!IsPistol)
                {
                    float delay = (i / 4) * .035f;
                    spread = Ramp(0f, .24f, progress) * (1f - Ramp(.50f + delay, .85f + delay, progress));
                }
                Vector3 segment = joint.GetChild(0).position - joint.position;
                Vector3 outward = joint.position - firstPersonLeftWrist.position;
                if (segment.sqrMagnitude < 1e-8f || outward.sqrMagnitude < 1e-8f) continue;
                Quaternion extend = Quaternion.FromToRotation(segment, outward);
                joint.rotation = Quaternion.RotateTowards(Quaternion.identity, extend, (IsPistol ? 19f : 26f) * spread) * joint.rotation;
            }
            digitsPosed = true;
        }

        private void PoseMagazineFingers(float t, Transform heldMagazine)
        {
            // Use a common palm side so the fingertips oppose the thumb throughout the lift.
            // The rifle magazine is centered on the receiver; the pistol mesh has an offset grip.
            Vector3 center = IsPistol ? new Vector3(-.015f, -.098f, -.024f) : new Vector3(0f, -.076f, .068f);
            float halfWidth = IsPistol ? .011f : .013f;
            float palmSide = leftDigits[4] != null &&
                heldMagazine.InverseTransformPoint(leftDigits[4].position).x < center.x ? -1f : 1f;
            // Release the old base before reaching down, then release the new one after seating.
            for (int i = 0; i < leftDigits.Length; i++)
            {
                Transform joint = leftDigits[i];
                if (joint == null || joint.childCount == 0) continue;
                restingDigits[i] = joint.localRotation;
                int digit = i / 4;
                float delay = digit * .005f;
                // After seating, lift the thumb pad first while the fingers still support the base.
                float releaseStart = digit == 4 ? .74f : (IsPistol ? .785f : .80f) + delay;
                float releaseEnd = digit == 4 ? .79f : (IsPistol ? .85f : .86f) + delay;
                float curl = Ramp(.055f + delay, .13f + delay, t) * (1f - Ramp(.32f, .37f, t))
                    + Ramp(.435f + delay, .53f + delay, t) * (1f - Ramp(releaseStart, releaseEnd, t));
                if (curl <= 0f) continue;
                Transform baseJoint = leftDigits[digit * 4];
                if (baseJoint == null) continue;
                Vector3 baseLocal = heldMagazine.InverseTransformPoint(baseJoint.position);
                float side = baseLocal.x < center.x ? 1f : -1f;
                bool carryingNew = t >= .46f;
                bool opposingThumb = carryingNew && digit == 4;
                if (carryingNew) side = opposingThumb ? palmSide : -palmSide;
                Vector3 touch = new Vector3(center.x + side * halfWidth,
                    Mathf.Clamp(baseLocal.y, center.y - .025f, center.y + .025f), center.z);
                if (opposingThumb)
                {
                    // Bring the knuckle around the edge, then turn the pad onto the flat face.
                    float knuckle = (i - 16) * .5f;
                    touch.x += side * Mathf.Lerp(.013f, 0f, knuckle);
                    touch.y = center.y + Mathf.Lerp(-.012f, .007f, knuckle);
                    touch.z += Mathf.Lerp(.012f, 0f, knuckle);
                }
                Vector3 target = heldMagazine.TransformPoint(touch);
                Vector3 segment = joint.GetChild(0).position - joint.position;
                Vector3 reach = target - joint.position;
                if (segment.sqrMagnitude < 1e-8f || reach.sqrMagnitude < 1e-8f) continue;
                float maxBend = i % 4 == 0 ? 16f : 29f;
                if (opposingThumb) maxBend = i == 16 ? 40f : 48f;
                Quaternion bend = Quaternion.FromToRotation(segment, reach);
                joint.rotation = Quaternion.RotateTowards(Quaternion.identity, bend, maxBend * curl) * joint.rotation;
            }
            digitsPosed = true;
        }

        private void RestoreDigitPose()
        {
            if (!digitsPosed) return;
            for (int i = 0; i < leftDigits.Length; i++)
                if (leftDigits[i] != null && leftDigits[i].childCount > 0)
                    leftDigits[i].localRotation = restingDigits[i];
            digitsPosed = false;
        }

        private void ResetMagazinePose()
        {
            if (discardedMagazine != null) discardedMagazine.gameObject.SetActive(false);
            if (magazine == null) return;
            magazine.gameObject.SetActive(true);
            magazine.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        private void ApplyRifleSupportPose()
        {
            if (IsThirdPerson || weapon.IsReloading || rifleSupportGrip == null
                || rifleSupportNear == null || rifleSupportFar == null || firstPersonLeftWrist == null) return;

            Vector3 fingers = (rifleSupportNear.position + rifleSupportFar.position) * 0.5f;
            ApplyLeftSupportPose(firstPersonLeftWrist.position + rifleSupportGrip.position - fingers,
                firstPersonLeftWrist.rotation);
        }

        private void ApplyLeftSupportPose(Vector3 wristTarget, Quaternion wristRotation, Vector3 elbowHint = default, float reloadElbowWeight = 0f)
        {
            if (leftUpperArm == null || leftForearm == null) return;

            Vector3 wrist = firstPersonLeftWrist.position;
            Vector3 shoulder = leftUpperArm.position;
            Vector3 shoulderOffset = elbowHint == Vector3.zero ? Vector3.zero : elbowHint.normalized * .115f;
            Vector3 upper = leftForearm.position - shoulder;
            Vector3 forearm = wrist - leftForearm.position;
            Vector3 reach = wristTarget - shoulder - shoulderOffset;
            float upperLength = upper.magnitude;
            float forearmLength = forearm.magnitude;
            if (reach.sqrMagnitude < 0.000001f || upperLength < 0.002f || forearmLength < 0.002f) return;

            Vector3 axis = reach.normalized;
            Vector3 elbowBend = Vector3.ProjectOnPlane(upper + elbowHint * upperLength, axis).normalized;
            if (reloadElbowWeight > 0f)
            {
                Vector3 elbowPole = -viewCamera.transform.up - viewCamera.transform.right;
                Vector3 stableBend = Vector3.ProjectOnPlane(elbowPole, axis).normalized;
                elbowBend = Vector3.Slerp(elbowBend, stableBend, .8f * reloadElbowWeight).normalized;
            }
            if (elbowBend.sqrMagnitude < 0.001f) return;

            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upperLength - forearmLength) + 0.001f,
                upperLength + forearmLength - 0.001f);
            float along = (upperLength * upperLength - forearmLength * forearmLength + distance * distance) / (2f * distance);
            Vector3 bentUpper = axis * along + elbowBend * Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            Vector3 targetWrist = shoulder + shoulderOffset + axis * distance;

            leftWristPosition = firstPersonLeftWrist.localPosition;
            leftWristRotation = firstPersonLeftWrist.localRotation;
            leftUpperRotation = leftUpperArm.localRotation;
            leftForearmRotation = leftForearm.localRotation;
            Quaternion shoulderTurn = Quaternion.FromToRotation(upper, bentUpper);
            if (elbowHint != Vector3.zero)
            {
                // Move the sleeve root with the shoulder, then let the wrist follow the forearm.
                Transform armRoot = leftUpperArm.parent;
                leftArmRootPosition = armRoot.localPosition;
                leftArmRootRotation = armRoot.localRotation;
                armRoot.SetPositionAndRotation(shoulder + shoulderOffset + shoulderTurn * (armRoot.position - shoulder),
                    shoulderTurn * armRoot.rotation);
                pistolShoulderAdjusted = true;
                Quaternion forearmRotation = Quaternion.FromToRotation(forearm, targetWrist - leftForearm.position)
                    * firstPersonLeftWrist.rotation;
                wristRotation = Quaternion.Slerp(wristRotation, forearmRotation, .35f);
            }
            else
            {
                leftUpperArm.rotation = shoulderTurn * leftUpperArm.rotation;
            }
            leftForearm.rotation = Quaternion.FromToRotation(shoulderTurn * forearm, targetWrist - leftForearm.position)
                * leftForearm.rotation;
            firstPersonLeftWrist.SetPositionAndRotation(targetWrist, wristRotation);
            supportPoseApplied = true;
        }

        private void RestoreLeftArmPose()
        {
            if (!supportPoseApplied) return;

            firstPersonLeftWrist.SetLocalPositionAndRotation(leftWristPosition, leftWristRotation);
            if (pistolShoulderAdjusted)
            {
                leftUpperArm.parent.SetLocalPositionAndRotation(leftArmRootPosition, leftArmRootRotation);
                pistolShoulderAdjusted = false;
            }
            leftUpperArm.localRotation = leftUpperRotation;
            leftForearm.localRotation = leftForearmRotation;
            supportPoseApplied = false;
        }

        private void LateUpdate()
        {
            if (!movement.IsOwner) return;
            float aimAmount = aim != null ? aim.AimProgress : 0;
            float targetFov = IsThirdPerson ? Mathf.Lerp(76f, 64f, aimAmount) : Mathf.Lerp(Hellfire.Player.GameSettings.FieldOfView, 61f, aimAmount);
            cameraFov = Mathf.Lerp(cameraFov, targetFov, 1 - Mathf.Exp(-14 * Time.deltaTime));
            viewCamera.fieldOfView = cameraFov;
            ApplyRifleMotion();
            PositionHeldWeapons();
            ApplyPistolPose();
            ApplyMagazinePose();
            ApplyRifleSupportPose();
            if (!IsThirdPerson)
            {
                AlignFirstPersonSights(aimAmount);
                return;
            }
            shoulderAim = Mathf.MoveTowards(shoulderAim, aimAmount, 7 * Time.deltaTime);
            PositionCamera();
        }

        private void AlignFirstPersonSights(float blend)
        {
            var gun = weapon.HeldModel;
            if (blend <= 0f || gun == null || weapon.IsReloading) return;
            var rig = firstPersonModel.transform;
            if (!riflePoseApplied)
            {
                armsPosition = rig.localPosition;
                armsRotation = rig.localRotation;
                riflePoseApplied = true;
            }
            var eye = viewCamera.transform;
            Vector3 sight = IsPistol ? new Vector3(-.015f, .114f, .02f) : new Vector3(0f, .119f, .04f);
            Vector3 pivot = gun.TransformPoint(sight);
            Vector3 eyeTarget = eye.position + eye.forward * (IsPistol ? .39f : .32f);
            Quaternion turn = Quaternion.Slerp(Quaternion.identity, eye.rotation * Quaternion.Inverse(gun.rotation), blend);
            Vector3 destination = Vector3.Lerp(pivot, eyeTarget, blend);
            Vector3 gunPosition = destination + turn * (gun.position - pivot);
            Quaternion gunRotation = turn * gun.rotation;
            rig.SetPositionAndRotation(destination + turn * (rig.position - pivot), turn * rig.rotation);
            gun.SetPositionAndRotation(gunPosition, gunRotation);
        }

        private void PositionCamera()
        {
            var cameraTransform = viewCamera.transform;
            var pivot = cameraTransform.parent;
            Vector3 eye = pivot.TransformPoint(eyeLocalPosition);
            Vector3 offset = pivot.TransformVector(Vector3.Lerp(
                new Vector3(.74f, .22f, -2.7f), new Vector3(.62f, .13f, -1.78f), shoulderAim));
            float length = offset.magnitude;
            Vector3 direction = offset / length;
            int count = Physics.SphereCastNonAlloc(eye, .23f, direction, cameraHits, length, ~0, QueryTriggerInteraction.Ignore);
            float allowed = length;
            for (int i = 0; i < count; i++)
                if (!cameraHits[i].collider.transform.IsChildOf(transform))
                    allowed = Mathf.Min(allowed, Mathf.Max(0, cameraHits[i].distance - .06f));
            boomLength = allowed < boomLength || boomLength == 0
                ? allowed : Mathf.MoveTowards(boomLength, allowed, Time.deltaTime * 9);
            cameraTransform.position = eye + direction * boomLength;
        }

        public void GetShotRay(float range, out Vector3 origin, out Vector3 direction)
        {
            Transform cameraTransform = viewCamera.transform;
            origin = cameraTransform.parent.TransformPoint(eyeLocalPosition);
            Vector3 target = cameraTransform.position + cameraTransform.forward * range;
            float closest = range;
            foreach (var hit in Physics.RaycastAll(cameraTransform.position, cameraTransform.forward, range))
            {
                if (hit.distance >= closest || hit.collider.transform.IsChildOf(transform)) continue;
                closest = hit.distance;
                target = hit.point;
            }

            Vector3 toTarget = target - origin;
            direction = Vector3.Dot(toTarget, cameraTransform.forward) > .01f
                ? toTarget.normalized : cameraTransform.forward;
        }

        public Transform VisibleMuzzle => IsThirdPerson
            ? equippedWorldMuzzle != null ? equippedWorldMuzzle : worldMuzzle
            : weapon.HeldMuzzle != null ? weapon.HeldMuzzle : firstPersonMuzzle;
        private void Fire()
        {
            if (magazine != null) rifleShotTime = Time.time;
            soldier.SetTrigger("Shoot");
        }
        private void Reload(bool active)
        {
            if (!active) return;

            reloadStart = Time.time;
            soldier.SetTrigger("Reload");
        }
    }
}
