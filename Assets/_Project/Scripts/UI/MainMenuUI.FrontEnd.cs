using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using static Hellfire.Combat.FloorHud;

namespace Hellfire.UI
{
    public partial class MainMenuUI
    {
        enum Page { Home, Options, Network, Quit, Loading }
        Page page;
        int focus, volume, sensitivity, textureLevel;
        bool fullscreen, sync;
        Texture2D gate;
        float savedUntil;
        readonly string[] actions = { "Chơi đơn", "Tạo phòng", "Vào bằng IP", "Tìm phòng LAN", "Cài đặt", "Thoát game" };
        readonly string[] options = { "Âm lượng tổng", "Độ nhạy chuột", "Chi tiết bề mặt", "Đồng bộ dọc", "Toàn màn hình" };
        static readonly Color Flame = new Color32(255,133,53,255);
        static readonly Color Coal = new Color32(20,16,15,235);
        const string Stage = "Hellfire_Infected_Excavation_Floor01";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyPreferences()
        {
            if (PlayerPrefs.HasKey("HF.Volume"))
                AudioListener.volume = PlayerPrefs.GetInt("HF.Volume") / 100f;
            if (PlayerPrefs.HasKey("HF.Texture"))
                QualitySettings.globalTextureMipmapLimit = PlayerPrefs.GetInt("HF.Texture");
            if (PlayerPrefs.HasKey("HF.Sync"))
                QualitySettings.vSyncCount = PlayerPrefs.GetInt("HF.Sync");
            if (!Application.isEditor && PlayerPrefs.HasKey("HF.Fullscreen"))
                Screen.fullScreen = PlayerPrefs.GetInt("HF.Fullscreen") == 1;
        }

        void InitializeFrontEnd()
        {
            gate = Resources.Load<Texture2D>("HellfireUI/Gate");
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void OpenSettings()
        {
            SetPanelActive(null);
            page = Page.Options;
            focus = 0;
            volume = Mathf.RoundToInt(AudioListener.volume*100);
            sensitivity = Mathf.Clamp(Mathf.RoundToInt(PlayerPrefs.GetFloat("MouseSensitivity",2)*10),1,100);
            textureLevel = Mathf.Clamp(QualitySettings.globalTextureMipmapLimit,0,2);
            sync = QualitySettings.vSyncCount > 0;
            fullscreen = PlayerPrefs.GetInt("HF.Fullscreen",Screen.fullScreen ? 1 : 0) == 1;
        }

        void SaveOptions()
        {
            PlayerPrefs.SetInt("HF.Volume",volume);
            PlayerPrefs.SetFloat("MouseSensitivity",sensitivity/10f);
            PlayerPrefs.SetInt("HF.Texture",textureLevel);
            PlayerPrefs.SetInt("HF.Sync",sync ? 1 : 0);
            PlayerPrefs.SetInt("HF.Fullscreen",fullscreen ? 1 : 0);
            PlayerPrefs.Save();
            ApplyPreferences();
            ShowMainPanel();
            savedUntil = Time.unscaledTime+2;
        }

        void Adjust(int index,int step)
        {
            switch(index)
            {
                case 0: volume = Mathf.Clamp(volume+step*5,0,100); break;
                case 1: sensitivity = Mathf.Clamp(sensitivity+step,1,100); break;
                case 2: textureLevel = (textureLevel-step+3)%3; break;
                case 3: sync = !sync; break;
                case 4: fullscreen = !fullscreen; break;
            }
        }

        System.Collections.IEnumerator PlaySolo()
        {
            page = Page.Loading;
            // Floor 01 starts its own local host after the persistent LAN manager is gone.
            var manager = NetworkManager.Singleton;
            if (manager != null)
            {
                if (manager.IsListening) manager.Shutdown();
                yield return null;
                if (manager != null) Destroy(manager.gameObject);
            }
            yield return null;
            yield return SceneManager.LoadSceneAsync(Stage);
        }

        void Choose(int index)
        {
            if (page == Page.Options)
            {
                if (index < 5) Adjust(index,1);
                else if (index == 5) SaveOptions();
                else if (index == 6)
                {
                    volume = 100; sensitivity = 20; textureLevel = 0; sync = false; fullscreen = true;
                }
                else ShowMainPanel();
                return;
            }
            if (page == Page.Quit)
            {
                if (index == 0) ShowMainPanel();
                else OnClickQuit();
                return;
            }
            if (page != Page.Home) return;
            switch(index)
            {
                case 0: StartCoroutine(PlaySolo()); break;
                case 1: ShowHostPanel(); break;
                case 2: ShowJoinIpPanel(); break;
                case 3: ShowLanScanPanel(); break;
                case 4: ShowSettingsPanel(); break;
                case 5: page = Page.Quit; focus = 0; break;
            }
        }

        bool Modal => _disconnectModal != null && _disconnectModal.activeInHierarchy;
        void Update()
        {
            var k = Keyboard.current;
            if (k == null || page == Page.Loading || Modal) return;
            if (k.escapeKey.wasPressedThisFrame)
            {
                if (page == Page.Home) Choose(5);
                else ShowMainPanel();
                return;
            }
            if (page == Page.Network) return;
            int count = page == Page.Home ? actions.Length : page == Page.Options ? 8 : 2;
            if (k.downArrowKey.wasPressedThisFrame) focus = (focus+1)%count;
            if (k.upArrowKey.wasPressedThisFrame) focus = (focus+count-1)%count;
            if (page == Page.Options && focus < 5)
            {
                if (k.leftArrowKey.wasPressedThisFrame) Adjust(focus,-1);
                if (k.rightArrowKey.wasPressedThisFrame) Adjust(focus,1);
            }
            if (k.enterKey.wasPressedThisFrame) Choose(focus);
        }

        static bool Click(Rect area) => GUI.Button(area,GUIContent.none,GUIStyle.none);
        static bool Hover(Rect area) => area.Contains(Event.current.mousePosition);
        void ActionButton(Rect area, string title, int index)
        {
            bool lit = index == focus || Hover(area);
            Box(area.x,area.y,area.width,area.height,lit ? Flame : Coal);
            if (!lit) Box(area.x,area.y,2,area.height,new Color(.55f,.42f,.3f));
            Text(new Rect(area.x+15,area.y,area.width-22,area.height),title,18,lit ? Color.black : Color.white);
            if (lit) Text(new Rect(area.xMax-32,area.y,22,area.height),">",19,Color.black);
            if (Click(area)) Choose(index);
        }

        void DrawOptions(float x,float y)
        {
            Box(x-24,y-14,509,502,new Color(.045f,.04f,.04f,.94f));
            Text(new Rect(x,y,440,23),"H E L L F I R E     /     TÙY CHỈNH",14,Flame);
            Text(new Rect(x,y+26,440,54),"Cài đặt",34,Color.white);
            string[] values = { volume+"%", (sensitivity/10f).ToString("0.0"),
                textureLevel==0 ? "Cao" : textureLevel==1 ? "Vừa" : "Thấp",
                sync ? "Bật" : "Tắt", fullscreen ? "Bật" : "Tắt" };
            for (int i=0;i<5;i++)
            {
                float top = y+92+i*54;
                var row = new Rect(x,top,460,49);
                bool lit = focus==i || Hover(row);
                Box(x,top,460,49,lit ? new Color32(64,39,25,255) : Coal);
                if (lit) Box(x,top,3,49,Flame);
                Text(new Rect(x+15,top,230,49),options[i],17,Color.white);
                Text(new Rect(x+295,top,125,49),values[i],17,Gold,TextAnchor.MiddleCenter);
                if (i<2) Box(x+292,top+40,130* (i==0?volume:sensitivity)/100f,2,Flame);
                for (int step=-1;step<=1;step+=2)
                {
                    var r = new Rect(x+(step<0 ? 254 : 417),top,43,49);
                    Text(r,step<0?"<":">",20,Hover(r)?Flame:Color.white,TextAnchor.MiddleCenter);
                    if (Click(r)) { focus=i; Adjust(i,step); }
                }
            }
            ActionButton(new Rect(x,y+381,146,45),"Lưu",5);
            ActionButton(new Rect(x+156,y+381,148,45),"Mặc định",6);
            ActionButton(new Rect(x+314,y+381,146,45),"Quay lại",7);
            Text(new Rect(x,y+436,470,34),"←  →   Điều chỉnh       Enter   Chọn       Esc   Hủy",14,Pale);
        }

        void OnGUI()
        {
            if (page == Page.Network || Modal) return;
            var old = GUI.matrix;
            float scale = Hellfire.Combat.FloorHud.Scale;
            float w = Screen.width/scale, h = Screen.height/scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            Box(0,0,w,h,Color.black);
            if (gate) GUI.DrawTexture(new Rect(0,0,w,h),gate,ScaleMode.ScaleAndCrop);
            float x=w*.073f, y=h/2-244;
            for(int i=0;i<44;i++)
            {
                float t=Time.unscaledTime*(.06f+.012f*(i%5));
                float phase=Mathf.Repeat(i*.317f+t,1);
                Box(w*(.38f+Mathf.Repeat(i*.137f,.61f)) + 13*Mathf.Sin(t*5+i),
                    h*(1-phase),1+i%2,2+i%3,new Color(1,.43f,.12f,.75f*Mathf.Sin(phase*Mathf.PI)));
            }
            if (page == Page.Options) DrawOptions(x,y+9);
            else
            {
                Text(new Rect(x,y+2,400,114),"HELLFIRE",88,new Color32(255,229,194,255),TextAnchor.MiddleLeft,true);
                Box(x+3,y+128,39,2,Flame);
                Text(new Rect(x+54,y+114,355,28),"I N F E C T E D    E X C A V A T I O N",14,Gold);
                if (page == Page.Home)
                {
                    for(int i=0;i<actions.Length;i++)
                        ActionButton(new Rect(x,y+169+i*46,278,40),actions[i],i);
                    Text(new Rect(x,y+452,420,32),Time.unscaledTime<savedUntil ? "Đã lưu cài đặt" :
                        "↑  ↓   Di chuyển       Enter   Chọn       Esc   Thoát",14,Pale);
                }
                else if(page == Page.Quit)
                {
                    Text(new Rect(x,y+178,390,43),"Thoát khỏi Hellfire?",24,Color.white);
                    ActionButton(new Rect(x,y+250,153,44),"Quay lại",0);
                    ActionButton(new Rect(x+165,y+250,153,44),"Thoát",1);
                }
                else Text(new Rect(x,y+190,380,48),"Đang vào tầng 01…",22,Gold);
            }
            GUI.matrix = old;
        }
    }
}
