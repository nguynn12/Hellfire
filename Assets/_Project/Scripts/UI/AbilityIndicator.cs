using Hellfire.Player;
using UnityEngine;
using static ExcavationGame.Combat.FloorHud;

namespace Hellfire.UI
{
    public sealed class AbilityIndicator : MonoBehaviour
    {
        private PlayerIdentity owner;
        private int last = -1;
        private string status;

        internal static AbilityIndicator Create(PlayerIdentity id)
        {
            var hud = new GameObject("Operator ability").AddComponent<AbilityIndicator>();
            hud.owner = id;
            return hud;
        }

        private void Update()
        {
            if (!owner || !owner.IsSpawned) { Destroy(gameObject); return; }
            int left = Mathf.CeilToInt(owner.Remaining);
            if (last == left) return;
            last = left;
            var kit = owner.Kit;
            status = left == 0 ? "Ready" : owner.SkillActive ?
                $"{Mathf.Max(1,left-kit.Cooldown+kit.Duration)}s" : $"{left}s";
        }

        private void OnGUI()
        {
            if (!owner || !owner.IsSpawned || GameplayHUD.BlocksGameplayInput || ExpeditionStory.IsOpen ||
                !Networking.GameManager.Instance || !Networking.GameManager.Instance.CanPlayerMove()) return;
            var prev = GUI.matrix;
            float scale = Scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            var accent = owner.Kit.Accent;
            float x = Screen.width / scale / 2 - 111;
            Box(x,22,222,42,Glass);
            Box(x+7,29,28,28,accent);
            Text(new Rect(x+7,29,28,28),"Q",17,Color.black,TextAnchor.MiddleCenter);
            Text(new Rect(x+45,22,98,42),owner.Kit.Skill,16,Color.white);
            Text(new Rect(x+133,22,79,42),status,14,accent,TextAnchor.MiddleRight);
            GUI.matrix = prev;
        }
    }
}
