using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using Hellfire.Player;
using System.Collections.Generic;

namespace Hellfire.UI
{
    internal sealed class OperatorDesk : MonoBehaviour, IDragHandler
    {
        static readonly Color Ink = new(.041f,.045f,.055f,1f), Paper = new(.98f,.93f,.84f),
            Muted = new(.68f,.7f,.74f), Gold = new(.95f,.7f,.36f);
        readonly List<Camera> studios = new();
        readonly List<Mesh> snapshots = new();
        readonly List<RenderTexture> targets = new();
        Transform model;
        Camera portrait;
        PlayerIdentity.Operator selected;
        float yaw;
        RectTransform panel;

        internal static RectTransform Box(Transform parent,string name,float x,float y,float w,float h,Color color)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Image));
            var r=(RectTransform)go.transform;
            r.SetParent(parent,false);
            r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);
            r.sizeDelta=new Vector2(w,h);
            r.anchoredPosition=new Vector2(x,y);
            go.GetComponent<Image>().color=color;
            return r;
        }
        internal static TMP_Text Text(Transform parent,string value,float x,float y,float w,float h,float size,Color color,bool center=false,bool title=false)
        {
            var t=new GameObject("Label",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            t.transform.SetParent(parent,false);
            t.rectTransform.sizeDelta=new Vector2(w,h);
            t.rectTransform.anchoredPosition=new Vector2(x,y);
            t.font=title?InfernalTheme.Bold:TMP_Settings.defaultFontAsset;
            t.fontSize=size;
            t.color=color;
            t.alignment=center?TextAlignmentOptions.Center:TextAlignmentOptions.MidlineLeft;
            t.raycastTarget=false;
            t.text=value;
            return t;
        }
        void Action(string name,string title,float x,float y,float w,Color bg,Color fg,UnityEngine.Events.UnityAction onClick)
        {
            var b=Box(panel,name,x,y,w,58,bg).gameObject.AddComponent<Button>();
            b.targetGraphic=b.GetComponent<Image>();
            Text(b.transform,title,0,0,w-12,54,22,fg,true,true);
            b.onClick.AddListener(onClick);
        }
        internal static void Open(LobbyUI lobby,PlayerIdentity.Operator pick)
        {
            var canvas=lobby.GetComponentInParent<Canvas>().rootCanvas;
            var mask=Box(canvas.transform,"OperatorDesk",0,0,5000,5000,new Color(0,0,0,.68f));
            var desk=mask.gameObject.AddComponent<OperatorDesk>();
            desk.Show(pick);
        }
        void Show(PlayerIdentity.Operator pick)
        {
            if (panel && selected == pick) return;
            selected=pick;
            if (panel) {panel.gameObject.SetActive(false);Destroy(panel.gameObject);}
            ClearPreview();
            var kit=OperatorKit.For(pick);
            var accent=kit.Accent;
            panel=Box(transform,"Dossier",0,0,1330,864,Ink);
            Fit();
            Box(panel,"Top",0,430,1330,3,Gold);
            Text(panel,"HELLFIRE    /    OPERATOR SELECT",-290,369,610,60,29,Gold,false,true);
            Action("CancelOperator","BACK",520,368,164,new Color(.12f,.13f,.15f),Paper,()=>Destroy(gameObject));
            int[] order={1,0,2};
            for(int i=0;i<3;i++){
                var id=(PlayerIdentity.Operator)order[i];
                var row=OperatorKit.For(id);
                Action("Preview"+order[i],row.Name,403*(i-1),274,391,id==pick?accent:new Color(.12f,.13f,.15f),
                    id==pick?Ink:Paper,()=>Show(id));
            }
            Box(panel,"Divider",-90,-82,1,570,new Color(.24f,.25f,.28f));
            Text(panel,"0"+(System.Array.IndexOf(order,(int)pick)+1)+"    /    "+kit.Role,267,190,610,32,19,accent);
            Text(panel,kit.Name,270,138,620,68,45,Paper,false,true);
            string[] labels={"HEALTH","ARMOR","PACE","DAMAGE"};
            int[] scores={kit.Hp,kit.Armor,Mathf.RoundToInt(kit.Pace*100),pick==PlayerIdentity.Operator.Tactical?3:pick==PlayerIdentity.Operator.Swat?4:5};
            int[] max={150,60,120,5};
            for(int i=0;i<4;i++){
                float y=76-37*i;
                Text(panel,labels[i],27,y,130,30,18,Muted);
                Box(panel,"Track",272,y,350,8,new Color(.17f,.18f,.21f));
                float len=350f*scores[i]/max[i];
                Box(panel,"Value",97+len*.5f,y,len,8,accent);
                Text(panel,scores[i]+(i==2?"%":i==3?"/5":""),530,y,118,34,21,Paper,true);
            }
            Text(panel,"Q    /    "+kit.Skill.ToUpper()+"     •     "+kit.Cooldown+" SEC COOLDOWN",280,-202,640,34,21,accent);
            Text(panel,kit.Description,280,-244,640,54,22,Paper);
            Action("ConfirmOperator","CONFIRM OPERATOR",272,-338,620,Gold,Ink,()=>{
                if (!PlayerIdentity.LocalIdentity) return;
                PlayerIdentity.LocalIdentity.ChooseSoldierServerRpc(selected);
                Destroy(gameObject);
            });
            Text(panel,"DRAG TO ROTATE",-370,-353,420,32,17,Muted,true);
            Preview(kit.Avatar,Resources.Load<GameObject>(kit.Avatar),-370,-61,470,530,true);
            for(int i=0;i<2;i++){
                var data=i==0?kit.Primary:kit.Secondary;
                float x=112+320*i;
                Preview(data.WeaponId,data.ViewmodelPrefab,x,-105,301,94,false);
                Text(panel,(i+1)+"   /   "+data.WeaponName,x,-166,310,29,19,Paper,true);
            }
        }
        void Fit()
        {
            var size=((RectTransform)transform.parent).rect.size;
            panel.localScale=Vector3.one*Mathf.Min(size.x/1440,size.y/935);
        }
        void Preview(string label,GameObject source,float x,float y,int w,int h,bool body)
        {
            var go=new GameObject(label,typeof(RectTransform),typeof(RawImage));
            var image=go.GetComponent<RawImage>();
            go.transform.SetParent(panel,false);
            image.rectTransform.anchoredPosition=new Vector2(x,y);
            image.rectTransform.sizeDelta=new Vector2(w,h);
            var rt=new RenderTexture(w*2,h*2,24);
            targets.Add(rt);
            image.texture=rt;
            var cam=new GameObject("Studio").AddComponent<Camera>();
            studios.Add(cam);
            cam.enabled=false;
            cam.transform.position=new Vector3(30+targets.Count*12,80,-4);
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=body?new Color(.085f,.098f,.12f):new Color(.108f,.115f,.137f);
            cam.cullingMask=1<<30;
            cam.orthographic=true;
            cam.farClipPlane=9;
            cam.targetTexture=rt;
            var item=Instantiate(source);
            item.transform.SetParent(cam.transform,true);
            item.transform.position=cam.transform.position+Vector3.forward*4;
            item.transform.rotation=Quaternion.Euler(0,body?160:90,0);
            foreach(var t in item.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=30;
            foreach(var b in item.GetComponentsInChildren<Behaviour>()) b.enabled=false;
            if (!body) Combat.WeaponController.AlignOperatorModel(item, label);
            var bounds=new Bounds();
            foreach(var r in item.GetComponentsInChildren<Renderer>()){
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (r is SkinnedMeshRenderer skin) {
                    skin.updateWhenOffscreen=true;
                    // The imported Winter mesh starts in a T pose. Only pose the preview copy.
                    if (selected==PlayerIdentity.Operator.RedArmor)
                    {
                        foreach(var side in new[]{"Left","Right"})
                        {
                            var upper=System.Array.Find(skin.bones,t=>t.name==side+"Arm");
                            var elbow=System.Array.Find(skin.bones,t=>t.name==side+"ForeArm");
                            var hand=System.Array.Find(skin.bones,t=>t.name==side+"Hand");
                            if(!upper || !elbow || !hand) continue;
                            var lateral=(side=="Left"?-1f:1f)*item.transform.right;
                            upper.rotation=Quaternion.FromToRotation(elbow.position-upper.position,
                                Vector3.down+.38f*lateral)*upper.rotation;
                            elbow.rotation=Quaternion.FromToRotation(hand.position-elbow.position,
                                Vector3.down+.14f*lateral+.24f*item.transform.forward)*elbow.rotation;
                        }
                    }
                    var baked=new Mesh();
                    skin.BakeMesh(baked);
                    snapshots.Add(baked);
                    var posed=new GameObject("Portrait",typeof(MeshFilter),typeof(MeshRenderer));
                    posed.layer=30;
                    posed.transform.SetParent(skin.transform,false);
                    posed.GetComponent<MeshFilter>().sharedMesh=baked;
                    var mesh=posed.GetComponent<MeshRenderer>();
                    mesh.sharedMaterials=skin.sharedMaterials;
                    skin.enabled=false;
                    bounds=mesh.bounds;
                    continue;
                }
                if (bounds.size==Vector3.zero) bounds=r.bounds; else bounds.Encapsulate(r.bounds);
            }
            item.transform.position+=cam.transform.position+Vector3.forward*4-bounds.center;
            cam.orthographicSize=Mathf.Max(.04f,bounds.extents.y,bounds.extents.x*h/w)*1.11f;
            var light=new GameObject("Key").AddComponent<Light>();
            light.transform.SetParent(cam.transform,false);
            light.transform.position=cam.transform.position+new Vector3(-1,1,2);
            light.type=LightType.Point;
            light.range=6;light.intensity=body?16:8;light.cullingMask=1<<30;
            cam.Render();
            if (body){portrait=cam;model=item.transform;yaw=160;}
        }
        public void OnDrag(PointerEventData e)
        {
            if (!model || !portrait) return;
            yaw-=e.delta.x*.55f;
            model.rotation=Quaternion.Euler(0,yaw,0);
            portrait.Render();
        }
        void LateUpdate(){if(panel) Fit();}
        void ClearPreview()
        {
            // Destroy is deferred. Hide the old models and lights before rendering
            // the replacement at the same studio coordinates in this frame.
            portrait = null;
            model = null;
            foreach (var cam in studios)
            {
                if (!cam) continue;
                cam.gameObject.SetActive(false);
                cam.targetTexture = null;
                Destroy(cam.gameObject);
            }
            studios.Clear();
            foreach(var mesh in snapshots) Destroy(mesh);
            snapshots.Clear();
            foreach(var rt in targets){rt.Release();Destroy(rt);}
            targets.Clear();
        }
        void OnDestroy()=>ClearPreview();
    }
}
