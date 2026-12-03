using Hellfire.Combat;
using UnityEngine;

namespace Hellfire.Presentation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Health))]
    [DefaultExecutionOrder(100)]
    public sealed class CharacterAnimationPresentation : MonoBehaviour
    {
        private static readonly int MoveX = Animator.StringToHash("MoveX");
        private static readonly int MoveY = Animator.StringToHash("MoveY");
        private static readonly int MoveSpeed = Animator.StringToHash("MoveSpeed");
        private static readonly int Downed = Animator.StringToHash("Downed");
        private static readonly int Dead = Animator.StringToHash("Dead");
        private static readonly int Attack = Animator.StringToHash("Attack");
        private static readonly int Hit = Animator.StringToHash("Hit");
        private static readonly int Revive = Animator.StringToHash("Revive");
        private static readonly int Telegraph = Animator.StringToHash("Telegraph");
        private static readonly int Windup = Animator.StringToHash("Windup");
        private static readonly int PhaseChange = Animator.StringToHash("PhaseChange");

        [SerializeField] private Animator _rig;
        [SerializeField, Min(.1f)] private float _referenceSpeed = 4.5f;
        [SerializeField, Min(0f)] private float _locomotionDamping = .11f;
        [SerializeField] private SkinnedMeshRenderer _impFootPlantSkin;

        private Health _health;
        private ImpFootPlant _footPlant;
        private bool _ready;
        private bool _hasSample;
        private bool _downed;
        private bool _dead;
        private float _lastHealth;
        private Vector3 _lastPosition;

        private void Awake()
        {
            _health = GetComponent<Health>();
            if (_rig == null)
            {
                enabled = false;
                return;
            }
            BindRig();
        }

#if HELLFIRE_PHASE1_SMOKE
        internal void BindSmokeRig(Animator rig)
        {
            _rig = rig;
            enabled = BindRig();
        }
#endif

        private bool BindRig()
        {
            if (_rig.transform == transform || !_rig.transform.IsChildOf(transform) ||
                _rig.runtimeAnimatorController == null || _rig.avatar == null || !_rig.avatar.isValid ||
                !HasRequiredParameters())
            {
                Debug.LogError($"[{nameof(CharacterAnimationPresentation)}] {name}: assign a child rig, a valid Avatar and a compatible Animator Controller.", this);
                enabled = false;
                return false;
            }

            _rig.applyRootMotion = false;
            _rig.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            if (_impFootPlantSkin != null)
            {
                Transform left = null, right = null;
                foreach (Transform bone in _impFootPlantSkin.bones)
                {
                    if (bone == null) continue;
                    if (bone.name == "toe.L") left = bone;
                    else if (bone.name == "toe.R") right = bone;
                }
                if (left != null && right != null)
                    _footPlant = new ImpFootPlant(_impFootPlantSkin, left, right);
            }
            _ready = true;
            return true;
        }

        private void OnEnable() => _hasSample = false;

        private void LateUpdate()
        {
            if (!_ready || _rig == null || !_rig.isActiveAndEnabled || (!_health.IsSpawned && !GameModeHelper.IsOffline))
            {
                _footPlant?.Update(_rig, false);
                _hasSample = false;
                return;
            }

            Vector3 position = transform.position;
            bool downed = _health.IsDowned.Value;
            bool dead = _health.IsDead.Value;
            float health = _health.CurrentHealth.Value;
            Vector3 displacement = position - _lastPosition;
            displacement.y = 0f;

            if (!_hasSample || dead != _dead) _rig.SetBool(Dead, dead);
            if ((dead || downed) && (!_hasSample || dead != _dead || downed != _downed))
            {
                _rig.ResetTrigger(Attack);
                _rig.ResetTrigger(Hit);
                _rig.ResetTrigger(Revive);
                _rig.ResetTrigger(Telegraph);
                _rig.ResetTrigger(PhaseChange);
            }
            if (!_hasSample || downed != _downed) _rig.SetBool(Downed, downed);
            if (_hasSample && !dead && !downed)
            {
                if (_downed) _rig.SetTrigger(Revive);
                else if (health < _lastHealth) _rig.SetTrigger(Hit);
            }

            // Use the interpolated visual position on peers. Ignore large spawn/teleport snaps.
            Vector3 local = Vector3.zero;
            float delta = Time.deltaTime;
            if (_hasSample && !dead && !downed && delta > 0f && displacement.sqrMagnitude < 4f)
                local = transform.InverseTransformDirection(displacement) / (delta * _referenceSpeed);
            if (delta > 0f || dead || downed)
            {
                float dampTime = dead || downed ? 0f : _locomotionDamping;
                _rig.SetFloat(MoveX, Mathf.Clamp(local.x, -1f, 1f), dampTime, delta);
                _rig.SetFloat(MoveY, Mathf.Clamp(local.z, -1f, 1f), dampTime, delta);
                _rig.SetFloat(MoveSpeed, Mathf.Clamp(local.magnitude, 0f, 2f), dampTime, delta);
            }

            _footPlant?.Update(_rig, !dead && !downed && _hasSample && delta > 0f &&
                displacement.sqrMagnitude < 4f && _rig.GetFloat(MoveSpeed) > .15f);
            _lastPosition = position;
            _lastHealth = health;
            _downed = downed;
            _dead = dead;
            _hasSample = true;
        }

        internal void PlayAttack()
        {
            if (CanAnimateAction) _rig.SetTrigger(Attack);
        }

        internal void PlayTelegraph(float seconds)
        {
            if (!CanAnimateAction) return;
            _rig.SetFloat(Windup, seconds);
            _rig.SetTrigger(Telegraph);
        }

        internal void PlayPhaseChange()
        {
            if (CanAnimateAction) _rig.SetTrigger(PhaseChange);
        }

        private bool CanAnimateAction => _ready && isActiveAndEnabled && _rig != null && _rig.isActiveAndEnabled &&
            !_health.IsDead.Value && !_health.IsDowned.Value;

        internal bool HasBoundRig => _ready && _rig != null;

        internal bool PresentsDeath => _ready && isActiveAndEnabled && _rig != null && _rig.isActiveAndEnabled;

        private bool HasRequiredParameters()
        {
            var parameters = _rig.parameters;
            return Has(parameters, MoveX, AnimatorControllerParameterType.Float) &&
                Has(parameters, MoveY, AnimatorControllerParameterType.Float) &&
                Has(parameters, MoveSpeed, AnimatorControllerParameterType.Float) &&
                Has(parameters, Downed, AnimatorControllerParameterType.Bool) &&
                Has(parameters, Dead, AnimatorControllerParameterType.Bool) &&
                Has(parameters, Attack, AnimatorControllerParameterType.Trigger) &&
                Has(parameters, Hit, AnimatorControllerParameterType.Trigger) &&
                Has(parameters, Revive, AnimatorControllerParameterType.Trigger) &&
                Has(parameters, Telegraph, AnimatorControllerParameterType.Trigger) &&
                Has(parameters, Windup, AnimatorControllerParameterType.Float) &&
                Has(parameters, PhaseChange, AnimatorControllerParameterType.Trigger);
        }

        private static bool Has(AnimatorControllerParameter[] parameters, int hash, AnimatorControllerParameterType type)
        {
            foreach (var parameter in parameters)
                if (parameter.nameHash == hash && parameter.type == type) return true;
            return false;
        }
    }
}
