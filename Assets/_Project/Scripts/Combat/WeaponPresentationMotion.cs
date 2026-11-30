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
            public readonly float DrawTime, Weight, FireKick, FireRecovery;
            public readonly ViewmodelPose Lower, Sprint;

            public Profile(float drawTime, float weight, float fireKick, float fireRecovery, ViewmodelPose lower, ViewmodelPose sprint)
            {
                DrawTime = drawTime;
                Weight = weight;
                FireKick = fireKick;
                FireRecovery = fireRecovery;
                Lower = lower;
                Sprint = sprint;
            }
        }

        private static readonly Profile Pistol = new(.13f, .65f, .012f, .14f,
            Pose(.045f, -.24f, -.08f, 17f, 5f, -13f), Pose(.024f, -.073f, -.035f, 9f, 5f, -11f));
        private static readonly Profile Smg = new(.115f, .86f, .010f, .10f,
            Pose(.052f, -.24f, -.075f, 14f, 8f, -19f), Pose(.026f, -.055f, -.02f, 6f, 8f, -14f));
        private static readonly Profile Shotgun = new(.18f, 1.22f, .023f, .21f,
            Pose(.065f, -.27f, -.10f, 24f, 6f, -12f), Pose(.032f, -.063f, -.01f, 6f, 4f, -12f));
        private static readonly Profile Rifle = new(.155f, .78f, .016f, .16f,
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
                    // Compact inward turn, two short pulses, then a quick catch into aim.
                    return Stroke(t, .00f, .18f, .58f, .91f, Pose(-.067f, .035f, -.025f, -6f, -10f, 26f))
                        + Stroke(t, .23f, .30f, .34f, .44f, Pose(0f, -.008f, -.010f, 2f, -2f, -6f))
                        + Stroke(t, .46f, .53f, .58f, .66f, Pose(.013f, -.006f, -.017f, -2f, 3f, -9f))
                        + Stroke(t, .75f, .80f, .83f, 1f, Pose(.013f, .013f, -.012f, -4f, 3f, -5f));
                case "shotgun":
                    // A heavy dip carries through three weight shifts and a slow recovery.
                    return Stroke(t, .00f, .23f, .72f, 1f, Pose(-.015f, -.025f, .075f, 3f, 8f, -19f))
                        + Stroke(t, .27f, .35f, .39f, .46f, Pose(0f, -.010f, -.012f, 3f, -2f, 7f))
                        + Stroke(t, .44f, .50f, .52f, .60f, Pose(-.009f, -.008f, -.010f, 2f, 0f, 5f))
                        + Stroke(t, .59f, .65f, .69f, .79f, Pose(0f, -.014f, -.015f, 3f, 0f, 4f));
                case "rifle":
                    // Steady rearward draw, restrained axial accent, then return to center.
                    return Stroke(t, .00f, .22f, .54f, .96f, Pose(-.047f, .037f, -.052f, -6f, -5f, 14f))
                        + Stroke(t, .29f, .43f, .50f, .69f, Pose(0f, .009f, -.024f, -2f, -4f, 7f))
                        + Stroke(t, .65f, .71f, .75f, 1f, Pose(.009f, .012f, .018f, -3f, 2f, -4f));
                default:
                    return default; // Hell's Whisper samples its authored ritual layer.
            }
        }

        private static ViewmodelPose Stroke(float t, float start, float peak, float hold, float end, ViewmodelPose pose)
        {
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, peak, t));
            float release = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hold, end, t));
            return pose * (rise * release);
        }

        private static ViewmodelPose Pose(float x, float y, float z, float pitch, float yaw, float roll) =>
            new(new Vector3(x, y, z), new Vector3(pitch, yaw, roll));
    }
}
