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
            if (!body) body = Font.CreateDynamicFontFromOSFont(
                new[] { "Segoe UI", "Noto Sans", "Arial", "DejaVu Sans" }, 18);
            if (!display) display = Resources.Load<Font>("HellfireUI/Oswald-Bold");
            style ??= new GUIStyle { clipping = TextClipping.Clip };
            style.font = numeric ? display : body;
            style.fontStyle = !numeric && size >= 16 ? FontStyle.Bold : FontStyle.Normal;
            style.fontSize = size;
            style.alignment = align;
            style.normal.textColor = color;
            GUI.Label(rect, value, style);
        }

        public static void Mission(int floor, int sector, string task)
        {
            Box(22,22,318,60,Glass);
            Box(22,22,3,60,Gold);
            Text(new Rect(39,27,270,21), $"TẦNG  {floor:00}     /     KHU  {sector:00}",13,Gold);
            Text(new Rect(39,47,296,28),task,17,Color.white);
        }

        public static void Ammunition(float w, float h, string title, int count, int capacity, bool reloading)
        {
            float x = w-210, y = h-94;
            int mag = Mathf.Max(1,capacity);
            Box(x,y,188,72,Glass);
            int suffix = title.IndexOf(" (", System.StringComparison.Ordinal);
            if (suffix > 0) title = title.Substring(0,suffix);
            Text(new Rect(x+12,y+5,104,26),title,title.Length>12?13:15,Pale);
            Text(new Rect(x+12,y+27,106,33),reloading ? "Đang nạp" : "1 / 2   Đổi",14,Gold);
            Text(new Rect(x+111,y,39,60),count.ToString("00"),34,count<=2 ? Red : Color.white,TextAnchor.MiddleRight,true);
            Text(new Rect(x+151,y+12,35,40),"/ "+mag,14,Pale);
            Meter(x+14,y+59,160,5,(float)count/mag,Gold,mag);
        }

        public static void Meter(float x, float y, float width, float height, float ratio, Color color, int ticks)
        {
            Box(x,y,width,height,new Color32(63,68,74,255));
            Box(x,y,width*Mathf.Clamp01(ratio),height,color);
            for (int i=1; i<ticks; i++) Box(x+width*i/ticks,y,2,height,Glass);
        }
    }
}
