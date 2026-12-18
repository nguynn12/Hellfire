using UnityEngine;
using UnityEngine.InputSystem;
using Hellfire.Networking;
using static ExcavationGame.Combat.FloorHud;

namespace Hellfire
{
    // The integrated HUD prefab has no assigned result panels.
    public sealed class ExpeditionResult : MonoBehaviour
    {
        GameManager game;
        PlayerMatchStats[] rows;
        float elapsed;
        bool responded;
        void Awake() => game = GetComponent<GameManager>();
        void OnEnable() => MatchSummaryManager.OnMatchSummaryReceived += Receive;
        void OnDisable() => MatchSummaryManager.OnMatchSummaryReceived -= Receive;
        void Receive(PlayerMatchStats[] stats, float seconds)
        {
            rows = stats;
            elapsed = seconds;
        }
        bool Won => game.CurrentState.Value == GameState.Victory;
        bool Finished => game && game.IsSpawned && (Won || game.CurrentState.Value == GameState.GameOver);
        void LateUpdate()
        {
            if (!Finished)
            {
                responded = false;
                if (game && game.CurrentState.Value == GameState.Generating) rows = null;
                return;
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Keyboard.current?.enterKey.wasPressedThisFrame == true) Advance();
        }
        void Advance()
        {
            if (!game.IsServer || responded) return;
            responded = true;
            game.ReturnToLobby();
        }
        void OnGUI()
        {
            if (game && game.IsSpawned && game.BetweenChapters)
            {
                if (!UI.StoryIntro.IsOpen)
                {
                    GUI.depth = -300;
                    Box(0,0,Screen.width,Screen.height,Color.black);
                    Text(new Rect(0,Screen.height/2-30,Screen.width,60),"Đang chuyển chương…",24,Gold,TextAnchor.MiddleCenter);
                }
                return;
            }
            if (!Finished || responded) return;
            var saved = GUI.matrix;
            GUI.depth = -300;
            float s = Scale, w = Screen.width/s, h = Screen.height/s;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s,s,1));
            Box(0,0,w,h,Glass);
            float x=w/2-280, y=h/2-180;
            Box(x,y,560,360,new Color32(17,18,20,245));
            Box(x,y,560,4,Won ? Gold : Red);
            void Center(float top,string value,int size,Color color) =>
                Text(new Rect(x,y+top,560,44),value,size,color,TextAnchor.MiddleCenter);
            string mode = Expedition.PrivateCampaign ? "SOLO" : "LAN";
            Center(15,game.LanCampaign.Value ? $"HELLFIRE   /   {mode}     •     TẦNG  0{game.SelectedFloor.Value} / 03" : Expedition.Stage==2?"02   /   LAVA EMBER + FROZEN MIST":Expedition.Stage==3?"03   /   CITADEL":$"HELLFIRE   /   {mode}",16,Gold);
            Center(55,!Won?"Thất bại":"Chiến thắng",32,Color.white);
            if (Won && game.LanCampaign.Value && game.SelectedFloor.Value == 3)
            {
                Center(99,"HOÀN THÀNH CHIẾN DỊCH",17,Gold);
                Center(127,"2312704   Tạ Nhật Nguyên",16,Pale);
                Center(151,"2312687   Võ Hùng Mạnh",16,Pale);
                Center(175,"2312719   Trần Ngọc Bảo Phước",16,Pale);
                Center(205,"Giảng viên hướng dẫn   •   ThS. Thái Duy Quý",16,Gold);
            }
            else if (rows != null)
            {
                Center(101,$"Thời gian   {(int)elapsed/60:00}:{(int)elapsed%60:00}",16,Pale);
                for(int i=0;i<Mathf.Min(4,rows.Length);i++)
                {
                    var stat=rows[i];
                    Center(137+i*30,$"{stat.PlayerName}     /     {stat.Kills} hạ gục     /     {stat.DamageDealt:0} sát thương",16,Pale);
                }
            }
            if (Won && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == Expedition.Fortress)
                Center(234,"Cửa mở. Em gõ hai tiếng lên tay tôi. Bốn người cùng trở về.",16,Gold);
            if (game.IsServer)
            {
                var area = new Rect(x+109,y+284,342,44);
                Box(area.x,area.y,area.width,area.height,Gold);
                string next = game.NextChapter ? $"Tiếp tục đến tầng 0{game.SelectedFloor.Value+1}" : Expedition.Stage==0?"Về sảnh":Won && Expedition.Stage==2?"Tiếp tục đến thành trì":"Về menu";
                Center(284,"Enter   /   "+next,18,Color.black);
                if (GUI.Button(area,GUIContent.none,GUIStyle.none)) Advance();
            }
            else Center(284,game.NextChapter ? "Chờ chủ phòng chuyển tầng" : "Chờ chủ phòng trở về sảnh",16,Gold);
            GUI.matrix = saved;
        }
    }
}
