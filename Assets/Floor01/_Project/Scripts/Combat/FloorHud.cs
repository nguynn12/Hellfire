using Theme = Hellfire.UI.InfernalTheme;
using UnityEngine;

namespace ExcavationGame.Combat
{
    internal static class FloorHud
    {
        public static readonly Color Glass = new Color32(12,16,20,218);
        public static readonly Color Gold = new Color32(255,173,80,255);
        public static readonly Color Ice = new Color32(139,222,224,255);
        public static readonly Color Pale = new Color32(198,207,212,255);
        public static readonly Color Red = new Color32(242,81,58,255);
        static Font body, display;
        static GUIStyle style;

        public static float Scale => Mathf.Min(Screen.width / 960f, Screen.height / 570f);
        public static void Box(float x, float y, float w, float h, Color color)
        {
            if (w <= 0 || h <= 0) return;
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(x,y,w,h), Texture2D.whiteTexture);
            GUI.color = old;
        }

        public static void Text(Rect rect, string value, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, bool numeric = false)
        {
            if (!body)
            {
#if UNITY_EDITOR_OSX || (UNITY_STANDALONE_OSX && !UNITY_EDITOR)
                var fallback = Resources.Load<TMPro.TMP_FontAsset>("Fonts & Materials/LiberationSans SDF - Fallback");
                body = fallback ? fallback.sourceFontFile : null;
                if (!body) body = Font.CreateDynamicFontFromOSFont("Arial", 18);
#else
                body = Font.CreateDynamicFontFromOSFont(
                    new[] { "Segoe UI", "Noto Sans", "Arial", "DejaVu Sans" }, 18);
#endif
            }
            if (!display) display = Resources.Load<Font>("HellfireUI/Oswald-Bold");
            style ??= new GUIStyle { clipping = TextClipping.Clip };
            style.font = numeric ? display : body;
            style.fontStyle = !numeric && size >= 16 ? FontStyle.Bold : FontStyle.Normal;
            style.fontSize = size;
            style.alignment = align;
            style.normal.textColor = color;
            GUI.Label(rect, value, style);
        }

        static Font cinzel;
        public static void Frame(float x,float y,float w,float h)
        {
            var art=Theme.Art("Panel");
            if(art) GUI.DrawTexture(new Rect(x,y,w,h),art.texture);
            else Box(x,y,w,h,Glass);
        }
        public static void Heading(Rect rect,string value,int size,Color color)
        {
            if(!cinzel) cinzel=Resources.Load<Font>("Infernal/Fonts/Cinzel-Bold");
            style ??= new GUIStyle { clipping=TextClipping.Clip };
            style.font=cinzel;
            style.fontSize=size;
            style.fontStyle=FontStyle.Normal;
            style.normal.textColor=color;
            style.alignment=TextAnchor.MiddleCenter;
            GUI.Label(rect,value,style);
        }
        public static void Mission(int floor,int sector,string task)
        {
            Frame(18,17,292,63);
            Heading(new Rect(24,25,280,18),$"FLOOR  {floor:00}    /    {sector:00}",12,Theme.Gold);
            Text(new Rect(24,43,280,25),task,15,Theme.Bone,TextAnchor.MiddleCenter);
        }
        public static void Ammunition(float w,float h,string title,int count,int capacity,bool reloading,int reserve = -1)
        {
            float x=w-218,y=h-94;
            Frame(x,y,200,77);
            int suffix=title.IndexOf(" (",System.StringComparison.Ordinal);
            if(suffix>0)title=title.Substring(0,suffix);
            Text(new Rect(x+10,y+7,180,21),title,14,Theme.Gold,TextAnchor.MiddleCenter);
            Heading(new Rect(x,y+22,200,34),$"{count:00} / {capacity:00}",23,count<=2?Theme.DangerText:Theme.Bone);
            string status = reloading ? "Đang nạp" : "1 / 2   Đổi súng";
            if (reserve >= 0) status += $"  ·  {reserve} dự trữ";
            Text(new Rect(x,y+53,200,17),status,11,Theme.Ember,TextAnchor.MiddleCenter);
        }

        public static void Meter(float x, float y, float width, float height, float ratio, Color color, int ticks)
        {
            Box(x,y,width,height,new Color32(63,68,74,255));
            Box(x,y,width*Mathf.Clamp01(ratio),height,color);
            for (int i=1; i<ticks; i++) Box(x+width*i/ticks,y,2,height,Glass);
        }
    }
}
