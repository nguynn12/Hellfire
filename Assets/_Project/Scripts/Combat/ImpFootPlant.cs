using Unity.Profiling;
using UnityEngine;

namespace Hellfire.Presentation
{
    // Optional visual correction for the Imp Move clip. The NavMeshAgent and
    // NetworkTransform still own movement. Each observer plants feet locally.
    internal sealed class ImpFootPlant
    {
        private static readonly int MoveState = Animator.StringToHash("Move");
        private static readonly ProfilerMarker UpdateMarker = new("Hellfire.Imp.FootPlant");
        private readonly SkinnedMeshRenderer _skin;
        private Foot _left;
        private Foot _right;

        internal ImpFootPlant(SkinnedMeshRenderer skin, Transform leftToe, Transform rightToe)
        {
            _skin = skin;
            _left = new Foot(leftToe);
            _right = new Foot(rightToe);
        }

        internal void Update(Animator animator, bool moving)
        {
            if (!moving || !_skin.isVisible || animator.IsInTransition(0))
            {
                _left.Reset();
                _right.Reset();
                return;
            }

            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash != MoveState)
            {
                _left.Reset();
                _right.Reset();
                return;
            }

            using (UpdateMarker.Auto())
            {
                _left.Plant(Mathf.Repeat(state.normalizedTime, 1f));
                _right.Plant(Mathf.Repeat(state.normalizedTime + .5f, 1f));
            }
        }

        private struct Foot
        {
            private readonly Transform _toe;
            private readonly Transform _ankle;
            private readonly Transform _knee;
            private readonly Transform _hip;
            private Vector3 _contact;
            private float _lastPhase;
            private bool _planted;

            internal Foot(Transform toe)
            {
                _toe = toe;
                _ankle = toe.parent;
                _knee = _ankle.parent;
                _hip = _knee.parent;
                _contact = default;
                _lastPhase = 0f;
                _planted = false;
            }

            internal void Reset() => _planted = false;

            internal void Plant(float phase)
            {
                // Match the in-place clip's contact window. Ease off before toe-off.
                if (phase < .04f || phase >= .48f) { Reset(); return; }

                Vector3 toe = _toe.position;
                if (!_planted || phase < _lastPhase) _contact = toe;
                _planted = true;
                _lastPhase = phase;

                // Let the anchor follow slowly around a tight turn. Fade on lift
                // so reaching the leg limit does not snap the toes at release.
                _contact = Vector3.Lerp(_contact, toe, 1f - Mathf.Exp(-6f * Time.deltaTime));
                Vector3 correction = _contact - toe;
                correction.y = 0f;
                if (correction.sqrMagnitude < .00000025f) return;
                float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.04f, .105f, phase)) *
                               Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.32f, .48f, phase));
                SolveAnkle(_ankle.position + Vector3.ClampMagnitude(correction, .10f) * weight);
            }

            private void SolveAnkle(Vector3 target)
            {
                Vector3 hip = _hip.position;
                Vector3 knee = _knee.position;
                Vector3 ankle = _ankle.position;
                Quaternion ankleRotation = _ankle.rotation;
                float thighLength = Vector3.Distance(hip, knee);
                float shinLength = Vector3.Distance(knee, ankle);
                Vector3 delta = target - hip;
                float distance = Mathf.Clamp(delta.magnitude,
                    Mathf.Abs(thighLength - shinLength) + .001f, thighLength + shinLength - .003f);
                Vector3 axis = delta.normalized;
                Vector3 bend = Vector3.ProjectOnPlane(knee - hip, axis).normalized;
                if (bend.sqrMagnitude < .01f) return;

                float projected = (thighLength * thighLength + distance * distance - shinLength * shinLength) / (2f * distance);
                float height = Mathf.Sqrt(Mathf.Max(0f, thighLength * thighLength - projected * projected));
                Vector3 newKnee = hip + axis * projected + bend * height;
                _hip.rotation = Quaternion.FromToRotation(knee - hip, newKnee - hip) * _hip.rotation;
                _knee.rotation = Quaternion.FromToRotation(_ankle.position - _knee.position,
                    hip + axis * distance - _knee.position) * _knee.rotation;
                _ankle.rotation = ankleRotation;
            }
        }
    }
}
