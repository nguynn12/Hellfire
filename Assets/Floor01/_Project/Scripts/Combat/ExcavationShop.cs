using static ExcavationGame.Combat.FloorHud;
using System;
using System.Collections.Generic;
using ExcavationGame.AI;
using ExcavationGame.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExcavationGame.Combat
{
    [DefaultExecutionOrder(-100)]
    public sealed class ExcavationShop : MonoBehaviour
    {
        private ExcavationRunController run;
        private PlayerMovement movement;
        private WeaponController weapon;
        private Health health;
        private int credits, kits, station, selected;
        private string notice;
        private float noticeUntil;
        private CursorLockMode previousLock;
        private bool previousCursor;
        private readonly Dictionary<Health, Action<ulong>> rewards = new();
        private readonly int[] levels = new int[6];
        internal static readonly string[] names = { "Túi cứu thương", "Giáp bảo hộ", "Sát thương", "Tốc độ nạp", "Nhịp bắn", "Sinh lực" };
        internal static readonly string[] details = { "Nhấn H để hồi 45 HP", "Thêm 40 giáp, tối đa 80", "+20% cho cả hai súng", "+20% tốc độ nạp đạn", "+15% tốc độ bắn", "+25 HP tối đa và hồi đầy" };
        internal static readonly int[] prices = { 35, 55, 95, 70, 80, 85 };
        internal static readonly Vector3[] Depots = { new(0, 0, 39), new(0, 0, 107), new(0, 0, 251) };
        private static readonly Color Amber = new(1f, .72f, .28f);
        private static readonly Color Mint = new(.36f, .92f, .76f);
        private static readonly Color Ink = new(.045f, .064f, .074f);
        public bool IsOpen { get; private set; }
        
        private bool closeRequested;
        private readonly List<GameObject> signs = new();

        public void Initialize(ExcavationRunController controller)
        {
            run = controller;
            health = run.PlayerHealth;
            movement = run.PlayerRoot.GetComponent<PlayerMovement>();
            weapon = run.PlayerRoot.GetComponent<WeaponController>();
            foreach (var enemy in run.HallEnemies) Watch(enemy);
            foreach (var enemy in run.PumpEnemies) Watch(enemy);
            Watch(run.Boss);
            Watch(run.Warden);
            foreach (var enemy in run.Gallery) Watch(enemy);
            foreach (var enemy in run.Crypt) Watch(enemy);
            foreach (var enemy in run.Guards) Watch(enemy);
            for (int i = 0; i < (run.LiftGate == null ? 2 : Depots.Length); i++)
                BuildDepot(Depots[i], i + 1);
        }

        internal static int Reward(EnemyStateMachine enemy) =>
            enemy is BossStateMachine ? 150 : enemy is BruteAI ? 70 : enemy is RangedZombieAI ? 40 : 30;

        internal static int MineStation(Vector3 position, int gates)
        {
            for (int i = 0; i < Depots.Length; i++)
            {
                int gate = i == 2 ? 16 : 1 << i;
                if ((gates & gate) != 0 && (position - Depots[i]).sqrMagnitude < 16f) return i + 1;
            }
            return 0;
        }

        private void Watch(EnemyStateMachine enemy)
        {
            if (enemy == null || !enemy.TryGetComponent<Health>(out var target) || rewards.ContainsKey(target)) return;
            int value = Reward(enemy);
            void Award(ulong attacker)
            {
                if (!rewards.Remove(target)) return;
                target.OnDied -= Award;
                if (attacker != weapon.OwnerClientId) return;
                credits += value;
                Notify($"+{value} CR   /   {enemy.name.Replace("_Showcase", "").Replace("_", " ")}");
            }
            rewards.Add(target, Award);
            target.OnDied += Award;
        }

        private void OnDisable()
        {
            if (IsOpen) Close();
        }

        private void OnDestroy()
        {
            foreach (var entry in rewards)
                if (entry.Key != null) entry.Key.OnDied -= entry.Value;
            foreach (var material in materials.Values) Destroy(material);
        }

        private void Notify(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + 2.4f;
        }

        private void Update()
        {
            if (run == null || health == null || health.IsDead.Value || health.IsDowned.Value)
            {
                if (IsOpen) Close();
                return;
            }
            float z = run.PlayerRoot.position.z;
            for (int i = 0; i < signs.Count; i++)
                signs[i].SetActive(Mathf.Abs(z - signs[i].transform.position.z) < 22f);
            station = MineStation(run.PlayerRoot.position,
                (run.HallCleared ? 1 : 0) | (run.PumpCleared ? 2 : 0) | (run.CryptCleared ? 16 : 0));
            var keys = Keyboard.current;
            if (keys == null) return;
            if (IsOpen)
            {
                if (station == 0 || keys.eKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame)
                {
                    closeRequested = true;
                    return;
                }
                if (keys.downArrowKey.wasPressedThisFrame) selected = (selected + 1) % names.Length;
                if (keys.upArrowKey.wasPressedThisFrame) selected = (selected + names.Length - 1) % names.Length;
                if (keys.enterKey.wasPressedThisFrame) Buy(selected);
                return;
            }

            if (keys.hKey.wasPressedThisFrame && kits > 0 && health.CurrentHealth.Value < health.MaxHealth)
            {
                kits--;
                health.CurrentHealth.Value = Mathf.Min(health.MaxHealth, health.CurrentHealth.Value + 45);
                Notify("Đã dùng túi cứu thương");
            }
            if (station != 0 && keys.eKey.wasPressedThisFrame && !weapon.IsReloading)
                Open();
        }

        private void LateUpdate()
        {
            // Let the closing key pass before restoring the movement cursor toggle.
            if (closeRequested) Close();
        }

        private void Open()
        {
            previousLock = Cursor.lockState;
            previousCursor = Cursor.visible;
            IsOpen = true;
            movement.SetCursorLock(false);
            movement.enabled = false;
            weapon.enabled = false;
            noticeUntil = 0;
        }

        private void Close()
        {
            closeRequested = false;
            IsOpen = false;
            if (movement != null)
            {
                movement.enabled = true;
                movement.SetCursorLock(previousLock == CursorLockMode.Locked);
            }
            if (weapon != null) weapon.enabled = true;
            Cursor.lockState = previousLock;
            Cursor.visible = previousCursor;
        }

        internal static int Price(int i, int[] levels) => prices[i] + 35 * levels[i];
        private int Price(int i) => Price(i, levels);
        internal static bool Full(int i, int kits, float armor, int[] levels) =>
            i == 0 ? kits >= 3 : i == 1 ? armor >= 80 : levels[i] >= 3;
        private bool Full(int i) => Full(i, kits, health.RunArmor, levels);

        private void Buy(int i)
        {
            if (!IsOpen || station == 0 || Full(i)) return;
            int price = Price(i);
            if (credits < price)
            {
                Notify($"Cần thêm {price - credits} CR");
                return;
            }
            switch (i)
            {
                case 0: kits++; break;
                case 1: health.RunArmor = Mathf.Min(80, health.RunArmor + 40); break;
                case 2: weapon.RunDamageMultiplier += .2f; break;
                case 3: weapon.RunReloadSpeed += .2f; break;
                case 4: weapon.RunFireSpeed += .15f; break;
                case 5: health.IncreaseMaxHealthAndHeal(25); break;
            }
            if (i >= 2) levels[i]++;
            credits -= price;
            Notify($"Đã mua   /   {names[i]}     -{price} CR");
        }

        private readonly Dictionary<Color, Material> materials = new();

        // Matching scenery for the other maps. Purchases there use the network wallet.
        internal static Transform PlaceCounter(Vector3 position, int floor, bool solid = false)
        {
            var counter = new GameObject($"Trạm tiếp tế {floor}").AddComponent<ExcavationShop>();
            counter.transform.position = position;
            counter.enabled = false;
            counter.BuildDepot(position, floor, solid);
            return counter.transform;
        }

        private void BuildDepot(Vector3 position, int index, bool solid = true)
        {
            var root = new GameObject($"Supply Depot {index}");
            root.transform.SetParent(transform, false);
            root.transform.position = position;
            Color metal = new(.19f, .24f, .25f);
            Color bronze = new(.65f, .35f, .11f);
            void Block(string id, Vector3 pos, Vector3 size, Color color)
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                obj.name = id;
                obj.transform.SetParent(root.transform, false);
                obj.transform.localPosition = pos;
                obj.transform.localScale = size;
                obj.GetComponent<Collider>().enabled = false;
                if (!materials.TryGetValue(color, out var mat))
                {
                    bool lit = color != Amber && color != Mint;
                    mat = new Material(Shader.Find(lit ? "Universal Render Pipeline/Lit" : "Universal Render Pipeline/Unlit"));
                    mat.color = color;
                    materials.Add(color, mat);
                }
                obj.GetComponent<Renderer>().sharedMaterial = mat;
            }
            void Sign(string text, float y, float z, float size, Color color)
            {
                var sign = new GameObject("Sign").AddComponent<TextMesh>();
                sign.transform.SetParent(root.transform, false);
                sign.transform.localPosition = new Vector3(0, y, z);
                signs.Add(sign.gameObject);
                sign.fontSize = 64;
                sign.characterSize = size;
                sign.anchor = TextAnchor.MiddleCenter;
                sign.alignment = TextAlignment.Center;
                sign.color = color;
                sign.text = text;
            }
            var bounds = root.AddComponent<BoxCollider>();
            bounds.enabled = solid;
            bounds.center = new Vector3(0, 1.1f, -.18f);
            bounds.size = new Vector3(3.6f, 2.2f, 1.05f);
            Block("Wall", new(0, 1.24f, .18f), new(3.6f, 2.48f, .26f), metal);
            Block("Header", new(0, 2.19f, -.01f), new(3.5f, .48f, .14f), Ink);
            Sign($"TIẾP TẾ   /   0{index}", 2.19f, -.1f, .045f, Amber);
            Block("Canopy", new(0, 2.5f, -.14f), new(3.75f, .09f, .85f), bronze);
            Block("Lamp", new(0, 2.44f, -.51f), new(3.48f, .038f, .055f), Amber);
            Block("Workbench", new(0, .49f, -.15f), new(3.52f, .98f, .93f), Ink);
            Block("Top", new(0, 1, -.19f), new(3.68f, .09f, 1.08f), bronze);
            Block("Console", new(0, 1.5f, -.23f), new(1.32f, .81f, .25f), Ink);
            Block("Display", new(0, 1.51f, -.37f), new(1.18f, .65f, .05f), metal);
            Sign("MUA ĐỒ", 1.54f, -.407f, .039f, Mint);
            Block("Status", new(0, 1.32f, -.41f), new(.77f, .022f, .02f), Mint);
            foreach (int side in new[] { -1, 1 })
            {
                Block("Post", new(side * 1.72f, 1.25f, -.17f), new(.13f, 2.48f, .6f), bronze);
                Block("Strip", new(side * 1.72f, 1.51f, -.49f), new(.035f, .79f, .04f), Amber);
                Block("Case", new(side * 1.14f, 1.26f, -.27f), new(.64f, .42f, .52f), metal);
                Block("Latch", new(side * 1.14f, 1.28f, -.55f), new(.58f, .05f, .03f), Mint);
                for (int row = 0; row < 3; row++)
                {
                    float y = .22f + row * .28f;
                    Block("Drawer", new(side * .84f, y, -.63f), new(1.58f, .23f, .05f), metal);
                    Block("Handle", new(side * .84f, y, -.68f), new(.34f, .04f, .06f), bronze);
                }
            }
            var light = new GameObject("Warm work light").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            light.transform.localPosition = new Vector3(0, 2.25f, -1.35f);
            light.color = Amber;
            light.range = 6;
            light.intensity = 6;
        }

        private static void Panel(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static readonly Color[] iconColors =
        {
            new Color32(255,119,107,255), new Color32(113,205,255,255),
            new Color32(255,167,75,255), new Color32(94,224,206,255),
            new Color32(255,213,97,255), new Color32(245,139,183,255)
        };

        // Draw in a 36-unit tile so strokes scale with the rest of the shop.
        private static void DrawItemIcon(int item, float top, bool active)
        {
            if (Event.current.type != EventType.Repaint) return;
            var matrix = GUI.matrix;
            GUI.matrix = matrix * Matrix4x4.Translate(new Vector3(36,top+5,0));
            Color tint = iconColors[item];
            Color tile = Color.Lerp(Ink,tint,active ? .23f : .1f);
            void Round(float x,float y,float w,float h,float radius,Color color)
            {
                GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture,ScaleMode.StretchToFill,
                    true,0,color,0,radius);
            }
            void Line(float x,float y,float u,float v,float width=2.6f)
            {
                var saved = GUI.matrix;
                var delta = new Vector2(u-x,v-y);
                GUI.matrix = saved * Matrix4x4.TRS(new Vector3(x,y,0),
                    Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg),Vector3.one);
                Round(-width/2,-width/2,delta.magnitude+width,width,width/2,tint);
                GUI.matrix = saved;
            }
            Round(0,0,36,36,7,active ? tint : Color.Lerp(Ink,tint,.35f));
            Round(1,1,34,34,6,tile);
            switch (item)
            {
                case 0: // First aid case
                    Round(12,6,12,9,3,tint);
                    Round(15,8,6,5,1,tile);
                    Round(6,11,24,17,3,tint);
                    Box(16,14,4,11,tile);
                    Box(12.5f,17.5f,11,4,tile);
                    break;
                case 1: // Shield
                    Line(18,6,8,10); Line(8,10,9,21); Line(9,21,12,26);
                    Line(12,26,18,30); Line(18,30,24,26); Line(24,26,27,21);
                    Line(27,21,28,10); Line(28,10,18,6);
                    Line(18,11,18,24,3); Line(22,13,22,20,3);
                    break;
                case 2: // Target
                    Round(7,7,22,22,11,tint); Round(10,10,16,16,8,tile);
                    Round(15,15,6,6,3,tint);
                    Line(18,5,18,12); Line(18,24,18,31);
                    Line(5,18,12,18); Line(24,18,31,18);
                    break;
                case 3: // Circular arrows
                    for (int side=-1; side<=1; side+=2)
                    {
                        Vector2 Point(float angle) => new Vector2(18,18) +
                            side*10*new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                        for (int step=0; step<12; step++)
                        {
                            var a=Point(-2.65f+step*.2f);
                            var b=Point(-2.45f+step*.2f);
                            Line(a.x,a.y,b.x,b.y,3);
                        }
                        Line(18+side*10,18-side*2,18+side*5,18-side*5);
                        Line(18+side*10,18-side*2,18+side*11,18-side*8);
                    }
                    break;
                case 4: // Speed chevrons
                    for (int x=7; x<=23; x+=8)
                    {
                        Line(x,10,x+6,18,3.3f); Line(x+6,18,x,26,3.3f);
                    }
                    break;
                case 5: // Heart with pulse
                    Line(12,14,18,21,12); Line(24,14,18,21,12);
                    Box(5,17,26,3,tile);
                    Line(4,18.5f,12,18.5f,1.5f); Line(12,18.5f,15,15,1.5f);
                    Line(15,15,19,22,1.5f); Line(19,22,22,18.5f,1.5f);
                    Line(22,18.5f,32,18.5f,1.5f);
                    break;
            }
            GUI.matrix = matrix;
        }

        private void OnGUI()
        {
            if (run == null || health == null || health.IsDead.Value) return;
            GUI.depth = -50;
            float scale = FloorHud.Scale;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            if (!IsOpen && run.PlayerRoot) Hellfire.UI.CampaignMinimap.Show(run.PlayerRoot);
            int purchase = DrawSupply(w,h,health.CurrentHealth.Value,health.MaxHealth,health.RunArmor,
                credits,kits,station,levels,ref selected,IsOpen,notice,noticeUntil);
            if (purchase >= 0) Buy(purchase);
            GUI.matrix = old;
        }

        private static Texture2D redCrystal, greenCrystal;

        internal static int DrawSupply(float w, float h, float hp, float maximum, float armor,
            int credits, int kits, int station, int[] levels, ref int selected, bool IsOpen,
            string notice, float noticeUntil, float? baseArmor = null, int red = -1, int green = -1,
            bool showStationPrompt = true)
        {
            int purchase = -1;
            var old = GUI.matrix;
            bool showNotice = Time.unscaledTime < noticeUntil;
            if (!IsOpen)
            {
                Frame(w-158,17,138,38);
                if (red >= 0 && green >= 0)
                {
                    Heading(new Rect(w-158,17,138,20),$"{credits}  CR",15,Hellfire.UI.InfernalTheme.Gold);
                    if (!redCrystal) redCrystal = Resources.Load<Texture2D>("GUI_Parts/RedCrystal");
                    if (!greenCrystal) greenCrystal = Resources.Load<Texture2D>("GUI_Parts/GreenCrystal");
                    if (redCrystal) GUI.DrawTexture(new Rect(w-145,37,13,14),redCrystal,ScaleMode.ScaleToFit);
                    if (greenCrystal) GUI.DrawTexture(new Rect(w-80,37,13,14),greenCrystal,ScaleMode.ScaleToFit);
                    Text(new Rect(w-130,36,43,15),$"{red}",11,Hellfire.UI.InfernalTheme.Bone);
                    Text(new Rect(w-65,36,43,15),$"{green}",11,Hellfire.UI.InfernalTheme.Bone);
                }
                else Heading(new Rect(w-158,17,138,38),$"{credits}  CR",16,Hellfire.UI.InfernalTheme.Gold);
                float y=h-94;
                Frame(18,y,211,77);
                Heading(new Rect(26,y+6,195,25),$"HP   {hp:0} / {maximum:0}",16,Hellfire.UI.InfernalTheme.Bone);
                Meter(38,y+33,171,8,hp/Mathf.Max(1,maximum),Hellfire.UI.InfernalTheme.Blood,1);
                string armorLabel = baseArmor.HasValue ? $"{baseArmor.Value:0}+{armor:0}" : $"{armor:0}";
                Text(new Rect(30,y+43,187,24),$"Giáp  {armorLabel}       [H]  × {kits}",13,Hellfire.UI.InfernalTheme.Bone,TextAnchor.MiddleCenter);
                if (showNotice)
                {
                    Box(w-332,197,310,32,Glass);
                    Text(new Rect(w-322,197,286,32),notice,15,Gold,TextAnchor.MiddleRight);
                }
                if (station != 0 && !IsOpen && showStationPrompt)
                {
                    Box(w/2-121,h-90,242,44,Glass);
                    Box(w/2-111,h-82,30,28,Gold);
                    Text(new Rect(w/2-111,h-82,30,28),"E",17,Ink,TextAnchor.MiddleCenter);
                    Text(new Rect(w/2-66,h-90,185,44),"Mở trạm tiếp tế",18,Color.white);
                }
            }
            else
            {
                Panel(new Rect(0, 0, w, h), new Color(0,0,0,.64f));
                GUI.matrix *= Matrix4x4.Translate(new Vector3(w/2-356,h/2-247,0));
                Box(0,0,712,494,Ink);
                Box(0,0,5,80,Gold);
                Text(new Rect(26,9,410,24),$"HELLFIRE     /     TRẠM  0{station}",13,Gold);
                Text(new Rect(25,30,440,44),"Tiếp tế & nâng cấp",28,Color.white);
                Text(new Rect(485,16,196,54),$"{credits} CR",25,Gold,TextAnchor.MiddleRight);
                string armorSummary = baseArmor.HasValue ? $"Giáp {baseArmor.Value:0} + bảo hộ {armor:0}/80" : $"Giáp  {armor:0} / 80";
                Text(new Rect(27,72,650,27),$"Máu  {hp:0} / {maximum:0}     {armorSummary}     Túi cứu thương  {kits} / 3",15,Ice);
                for (int i=0; i<6; i++)
                {
                    var row = new Rect(25,111+i*50,662,46);
                    bool active = row.Contains(Event.current.mousePosition) || selected==i;
                    Panel(row,active ? new Color32(62,49,36,255) : new Color32(30,38,44,255));
                    if (active) Box(25,row.y,3,46,Gold);
                    DrawItemIcon(i, row.y, active);
                    Text(new Rect(87,row.y,156,46),names[i],17,Color.white);
                    Text(new Rect(246,row.y,240,46),details[i],15,Pale);
                    if (i>=2) Meter(487,row.y+21,60,5,levels[i]/3f,Ice,3);
                    Text(new Rect(556,row.y,113,46),Full(i, kits, armor, levels) ? "Đã đầy" : $"{Price(i, levels)} CR",16,
                        Full(i, kits, armor, levels) ? Ice : credits<Price(i, levels) ? Pale : Gold,TextAnchor.MiddleRight);
                    if (GUI.Button(row, GUIContent.none, GUIStyle.none))
                    {
                        selected = i;
                        purchase = i;
                    }
                }
                Text(new Rect(26, 414, 655, 32), showNotice ? notice : "Chọn vật phẩm hoặc nâng cấp", 16, Amber);
                Text(new Rect(26, 454, 655, 24), "↑ ↓   Chọn            Enter   Mua            E hoặc Esc   Rời trạm", 14, Color.white);

            }
            GUI.matrix = old;
            return purchase;
        }
    }
}

