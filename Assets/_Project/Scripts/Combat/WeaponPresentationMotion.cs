using UnityEngine;

namespace Hellfire.Combat
{
    internal readonly struct ViewmodelPose
    {
        public readonly Vector3 Position;
        public readonly Vector3 Angles;

        public ViewmodelPose(Vector3 position, Vector3 angles)
        {
            Position = position;
            Angles = angles;
        }

        public static ViewmodelPose Blend(ViewmodelPose from, ViewmodelPose to, float amount) =>
            new(Vector3.Lerp(from.Position, to.Position, amount), Vector3.Lerp(from.Angles, to.Angles, amount));

        public static ViewmodelPose operator +(ViewmodelPose a, ViewmodelPose b) =>
            new(a.Position + b.Position, a.Angles + b.Angles);

        public static ViewmodelPose operator *(ViewmodelPose pose, float weight) =>
            new(pose.Position * weight, pose.Angles * weight);
    }

    // Additive motion for rigid fantasy props. The controller supplies the accepted reload clock.
    internal static class WeaponPresentationMotion
    {
        internal readonly struct Profile
        {
            public readonly float DrawTime, Weight, FireKick, FireRecovery, FirePeak, Settle;
            public readonly ViewmodelPose Lower, Sprint;

            public Profile(float drawTime, float weight, float fireKick, float fireRecovery, float firePeak,
                float settle, ViewmodelPose lower, ViewmodelPose sprint)
            {
                DrawTime = drawTime;
                Weight = weight;
                FireKick = fireKick;
                FireRecovery = fireRecovery;
                FirePeak = firePeak;
                Settle = settle;
                Lower = lower;
                Sprint = sprint;
            }
        }

        private static readonly Profile Pistol = new(.13f, .68f, .012f, .14f, .022f, .12f,
            Pose(.045f, -.24f, -.08f, 17f, 5f, -13f), Pose(.024f, -.073f, -.035f, 9f, 5f, -11f));
        private static readonly Profile Smg = new(.115f, .84f, .009f, .095f, .016f, .06f,
            Pose(.052f, -.24f, -.075f, 14f, 8f, -19f), Pose(.026f, -.055f, -.02f, 6f, 8f, -14f));
        private static readonly Profile Shotgun = new(.19f, 1.15f, .023f, .245f, .035f, .25f,
            Pose(.065f, -.27f, -.10f, 24f, 6f, -12f), Pose(.032f, -.063f, -.01f, 6f, 4f, -12f));
        private static readonly Profile Rifle = new(.17f, .82f, .016f, .185f, .026f, .14f,
            Pose(.046f, -.23f, -.11f, 20f, 4f, -8f), Pose(.022f, -.060f, -.014f, 6f, 4f, -11f));

        public static Profile For(string id) => id switch
        {
            "smg" => Smg,
            "shotgun" => Shotgun,
            "rifle" => Rifle,
            _ => Pistol
        };

        public static ViewmodelPose Reload(string id, float t)
        {
            switch (id)
            {
                case "smg":
                    // Quick inward check, a firm return accent, then release into ready.
                    return Stroke(t, 0f, .19f, .54f, .91f, Pose(-.050f, .008f, -.045f, 2f, -11f, 22f))
                        + Stroke(t, .49f, .60f, .64f, .78f, Pose(.015f, -.012f, -.012f, 4f, 3f, -8f))
                        + Stroke(t, .81f, .91f, .94f, 1f, Pose(.005f, .009f, .012f, -3f, 1f, -3f));
                case "shotgun":
                    // Share the prop's weight across one long lowering and a deliberate re-shoulder.
                    return Stroke(t, 0f, .25f, .62f, .98f, Pose(-.023f, -.068f, -.045f, 11f, 6f, -15f))
                        + Stroke(t, .58f, .73f, .78f, .98f, Pose(.005f, .015f, -.024f, -7f, -2f, 4f))
                        + Stroke(t, .83f, .92f, .95f, 1f, Pose(.003f, .008f, .012f, -3f, 0f, 3f));
                case "rifle":
                    // Keep the long axis under control while bringing the rifle back to the eye.
                    return Stroke(t, 0f, .24f, .61f, .97f, Pose(-.032f, -.012f, -.054f, 3f, -4f, 12f))
                        + Stroke(t, .37f, .52f, .57f, .73f, Pose(0f, .010f, -.016f, -2f, -2f, 3f))
                        + Stroke(t, .77f, .88f, .91f, 1f, Pose(.006f, .009f, .015f, -2f, 1f, -3f));
                default:
                    return default; // Hell's Whisper samples its authored ritual layer.
            }
        }

        internal static ViewmodelPose Draw(Profile profile, float lowered, bool lowering)
        {
            float t = 1f - lowered;
            ViewmodelPose travel = profile.Lower * Mathf.SmoothStep(0f, 1f, lowered);
            if (lowering) return travel;
            return travel + Stroke(t, .55f, .78f, .83f, 1f,
                Pose(.004f, .008f, -.006f, -2.8f, 0f, 1.8f) * profile.Weight);
        }

        internal static float FireEnvelope(Profile profile, float elapsed)
        {
            float drive = Mathf.Lerp(.58f, 1f, Mathf.SmoothStep(0f, 1f, elapsed / profile.FirePeak));
            if (elapsed <= profile.FirePeak) return drive;
            float t = Mathf.InverseLerp(profile.FirePeak, profile.FireRecovery, elapsed);
            return Mathf.Pow(1f - t, 2f) - profile.Settle * StrokeWeight(t, .44f, .72f, .76f, 1f);
        }

        private static float StrokeWeight(float t, float start, float peak, float hold, float end)
        {
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, peak, t));
            float release = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hold, end, t));
            return rise * release;
        }

        private static ViewmodelPose Stroke(float t, float start, float peak, float hold, float end, ViewmodelPose pose) =>
            pose * StrokeWeight(t, start, peak, hold, end);

        private static ViewmodelPose Pose(float x, float y, float z, float pitch, float yaw, float roll) =>
            new(new Vector3(x, y, z), new Vector3(pitch, yaw, roll));
    }
}
