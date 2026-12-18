using UnityEngine;

namespace Hellfire.Combat
{
    /// <summary>
    /// Bộ đệm Raycast và Collider tĩnh dùng chung, ngăn chặn cấp phát bộ nhớ Heap (0 Bytes GC Alloc)
    /// cho toàn bộ vòng lặp bắn súng, kiểm tra va chạm cận chiến và quét vụ nổ.
    /// </summary>
    public static class ZeroGcHitscanBuffer
    {
        public const int MAX_HITS = 16;
        public static readonly RaycastHit[] HitBuffer = new RaycastHit[MAX_HITS];
        public static readonly Collider[] OverlapBuffer = new Collider[MAX_HITS];

        public static bool TryGetClosestHit(int hitCount, out RaycastHit closestHit)
        {
            closestHit = default;
            int count = Mathf.Clamp(hitCount, 0, HitBuffer.Length);
            if (count == 0) return false;

            closestHit = HitBuffer[0];
            for (int i = 1; i < count; i++)
            {
                if (HitBuffer[i].distance < closestHit.distance)
                {
                    closestHit = HitBuffer[i];
                }
            }

            return true;
        }
    }
}

