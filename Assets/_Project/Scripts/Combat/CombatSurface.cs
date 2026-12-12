using Hellfire.Dungeon;
using UnityEngine;

namespace Hellfire.Combat
{
    // Added to Ice geometry roots using the generator's actual art assignment.
    internal sealed class CombatSurface : MonoBehaviour
    {
        internal enum Kind : byte { Stone, Metal, Ice, Flesh }

        internal static Kind Resolve(Collider collider)
        {
            if (collider.GetComponentInParent<RoomGate>() != null) return Kind.Metal;
            return collider.GetComponentInParent<CombatSurface>() != null ? Kind.Ice : Kind.Stone;
        }
    }
}
