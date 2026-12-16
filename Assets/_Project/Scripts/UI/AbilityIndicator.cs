using Hellfire.Player;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
namespace Hellfire.UI
{
    public sealed class AbilityIndicator : MonoBehaviour
    {
        PlayerIdentity owner;
        TMP_Text caption;
        int last=-1;
        internal static AbilityIndicator Create(PlayerIdentity id)
        {
            var canvas=new GameObject("Operator ability",typeof(Canvas),typeof(CanvasScaler),typeof(AbilityIndicator));
            var c=canvas.GetComponent<Canvas>();
            c.renderMode=RenderMode.ScreenSpaceOverlay;
            c.sortingOrder=7;
            var scaler=canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1600,900);
            var bar=OperatorDesk.Box(canvas.transform,"Status",0,-41,320,44,new Color(.025f,.03f,.04f,.88f));
            bar.anchorMin=bar.anchorMax=new Vector2(.5f,1);
            var hud=canvas.GetComponent<AbilityIndicator>();
            hud.owner=id;
            hud.caption=OperatorDesk.Text(bar,"",0,0,314,42,19,id.Kit.Accent,true);
            return hud;
        }
        void Update()
        {
            if(!owner || !owner.IsSpawned){Destroy(gameObject);return;}
            int left=Mathf.CeilToInt(owner.Remaining);
            if(last==left)return;
            last=left;
            var kit=owner.Kit;
            string state=left==0?"READY":owner.SkillActive?(left-kit.Cooldown+kit.Duration)+"s ACTIVE":left+"s";
            caption.text="Q    /    "+kit.Skill.ToUpper()+"    •    "+state;
        }
    }
}
