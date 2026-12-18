// Script: HellfireUIBuilderWindow.cs
// Mục đích: Unity Editor Window & Tool tạo cấu trúc Prefabs UI cho dự án Hellfire:
//          1. HUD_CombatRoot.prefab (In-Game Combat HUD)
//          2. Prefab Combat HUD
// Namespace: Hellfire.EditorTools

#if UNITY_EDITOR
using System.IO;
using Hellfire.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Hellfire.EditorTools
{
    public class HellfireUIBuilderWindow : EditorWindow
    {
        private const string CombatHudDir = "Assets/Prefabs/UI/CombatHUD";
        private const string CommonDir = "Assets/Prefabs/UI/Common";

        private const string CombatHudPrefabPath = CombatHudDir + "/HUD_CombatRoot.prefab";
        private const string OldPlayerHudProjectPrefabPath = "Assets/_Project/Prefabs/UI/PlayerHUD.prefab";
        private const string OldPlayerHudResourcePrefabPath = "Assets/Resources/UI/PlayerHUD.prefab";

        private static TMP_FontAsset _cachedFont;

        [MenuItem("Tools/Hellfire/Generate Complete UI Prefabs", false, 1)]
        public static void GenerateAllUIPrefabsMenu()
        {
            Debug.Log("<color=#00E5FF>================ BẮT ĐẦU TẠO BỘ PREFABS UI HELLFIRE ================</color>");
            EnsureDirectories();
            LoadDefaultFont();

            // Chỉ tạo Combat HUD, bảng Tab được quản lý bởi TabStatusHUD.
            BuildCombatHudPrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("<color=#00FF88>================ HOÀN THÀNH TẠO BỘ PREFABS UI HELLFIRE THÀNH CÔNG! ================</color>");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "Hellfire UI Builder", 
                    "Đã tạo thành công Combat HUD prefab.",
                    "OK"
                );
            }
        }

        [MenuItem("Tools/Hellfire/UI Builder Window", false, 2)]
        public static void OpenWindow()
        {
            var win = GetWindow<HellfireUIBuilderWindow>("Hellfire UI Builder");
            win.minSize = new Vector2(480, 360);
            win.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(12);
            GUILayout.Label("HELLFIRE // BỘ TẠO PREFABS UI TỰ ĐỘNG", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Công cụ này tạo prefab Combat HUD (Vitals, Reticle, Weapon Hub, Low HP Vignette).\n" +
                "Bảng Tab trạng thái được quản lý bởi TabStatusHUD.",
                MessageType.Info
            );

            EditorGUILayout.Space(15);
            GUI.backgroundColor = new Color(0.15f, 0.85f, 0.45f);
            if (GUILayout.Button("⚡ TẠO TOÀN BỘ PREFABS (ALL-IN-ONE)", GUILayout.Height(44)))
            {
                GenerateAllUIPrefabsMenu();
            }
            GUI.backgroundColor = Color.white;

            EditorGUILayout.Space(10);
            if (GUILayout.Button("Chỉ tạo Combat HUD (HUD_CombatRoot.prefab)", GUILayout.Height(30)))
            {
                EnsureDirectories();
                LoadDefaultFont();
                BuildCombatHudPrefab();
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

        }

        private static void EnsureDirectories()
        {
            if (!Directory.Exists(CombatHudDir)) Directory.CreateDirectory(CombatHudDir);
            if (!Directory.Exists(CommonDir)) Directory.CreateDirectory(CommonDir);
            if (!Directory.Exists("Assets/_Project/Prefabs/UI")) Directory.CreateDirectory("Assets/_Project/Prefabs/UI");
            if (!Directory.Exists("Assets/Resources/UI")) Directory.CreateDirectory("Assets/Resources/UI");
        }

        private static void LoadDefaultFont()
        {
            if (_cachedFont != null) return;
            _cachedFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (_cachedFont == null)
            {
                _cachedFont = TMP_Settings.defaultFontAsset;
            }
        }

        #region 1. TẠO PREFAB COMBAT HUD (HUD_CombatRoot.prefab)

        private static void BuildCombatHudPrefab()
        {
            var root = new GameObject("HUD_CombatRoot");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            root.AddComponent<GraphicRaycaster>();
            var hudController = root.AddComponent<PlayerHUD>();

            // --- FULLSCREEN ALERTS ---
            var alertRoot = CreateUIObject("FullscreenAlert", root);
            StretchFull(alertRoot);
            var vignetteImg = alertRoot.AddComponent<Image>();
            vignetteImg.color = new Color(0.75f, 0f, 0f, 0f); // Mặc định ẩn alpha = 0
            vignetteImg.raycastTarget = false;

            // --- SAFE AREA CONTAINER ---
            var safeArea = CreateUIObject("SafeAreaContainer", root);
            StretchFull(safeArea);

            // ==========================================
            // A. TOP-LEFT TEAM ROSTER HUB (Đồng đội 1-4 người dạng icon tròn)
            // ==========================================
            var teamRoster = CreateUIObject("TopLeft_TeamRosterHub", safeArea);
            var trRt = teamRoster.GetComponent<RectTransform>();
            trRt.anchorMin = new Vector2(0f, 1f);
            trRt.anchorMax = new Vector2(0f, 1f);
            trRt.pivot = new Vector2(0f, 1f);
            trRt.anchoredPosition = new Vector2(40f, -40f);
            trRt.sizeDelta = new Vector2(85f, 280f);

            var trLayout = teamRoster.AddComponent<VerticalLayoutGroup>();
            trLayout.spacing = 16f;
            trLayout.childAlignment = TextAnchor.UpperCenter;
            trLayout.childControlWidth = false;
            trLayout.childControlHeight = false;

            var teammateRoots = new GameObject[3];
            var teammateAvatars = new Image[3];
            var teammateRings = new Image[3];
            var teammateHpTexts = new TextMeshProUGUI[3];
            var teammateNames = new TextMeshProUGUI[3];
            var teammateDownedOverlays = new GameObject[3];
            var teammateDownedTimers = new TextMeshProUGUI[3];

            for (int i = 0; i < 3; i++)
            {
                var slot = CreateUIObject($"Teammate_{i + 2}", teamRoster);
                var slotRt = slot.GetComponent<RectTransform>();
                slotRt.sizeDelta = new Vector2(70f, 70f);
                teammateRoots[i] = slot;
                slot.SetActive(false); // Mặc định ẩn hoàn toàn các ô đồng đội khi chưa kết nối

                // Circular Health Ring (Radial 360 Fill)
                var ringObj = CreateUIObject("HealthRing_Radial", slot);
                var ringRt = ringObj.GetComponent<RectTransform>();
                ringRt.sizeDelta = new Vector2(66f, 66f);
                var ringImg = ringObj.AddComponent<Image>();
                ringImg.color = new Color(0.12f, 0.9f, 0.45f);
                ringImg.type = Image.Type.Filled;
                ringImg.fillMethod = Image.FillMethod.Radial360;
                ringImg.fillOrigin = (int)Image.Origin360.Top;
                ringImg.fillAmount = 1f;
                teammateRings[i] = ringImg;

                // Dark Circular Frame
                var avatarFrame = CreateUIObject("Avatar_Frame", slot);
                var afRt = avatarFrame.GetComponent<RectTransform>();
                afRt.sizeDelta = new Vector2(52f, 52f);
                var afImg = avatarFrame.AddComponent<Image>();
                afImg.color = new Color(15f / 255f, 20f / 255f, 30f / 255f, 240f / 255f);

                // Avatar Icon Silhouette
                var avIcon = CreateUIObject("Avatar_Icon", avatarFrame);
                var aviRt = avIcon.GetComponent<RectTransform>();
                aviRt.sizeDelta = new Vector2(36f, 36f);
                var aviImg = avIcon.AddComponent<Image>();
                aviImg.color = new Color(0.8f, 0.85f, 0.95f);
                teammateAvatars[i] = aviImg;

                // Numeric Health Text
                var hpText = CreateTMPText("Text_HP", slot, "100", 12f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
                var hptRt = hpText.GetComponent<RectTransform>();
                hptRt.anchorMin = new Vector2(0.5f, 0f);
                hptRt.anchorMax = new Vector2(0.5f, 0f);
                hptRt.pivot = new Vector2(0.5f, 0.5f);
                hptRt.anchoredPosition = new Vector2(0f, -8f);
                hptRt.sizeDelta = new Vector2(60f, 18f);
                teammateHpTexts[i] = hpText;

                // Name tag
                var nameTag = CreateTMPText("Text_Name", slot, $"P{i + 2}", 11f, TextAlignmentOptions.Center, new Color(0.7f, 0.8f, 0.95f));
                var ntRt = nameTag.GetComponent<RectTransform>();
                ntRt.anchorMin = new Vector2(0.5f, 1f);
                ntRt.anchorMax = new Vector2(0.5f, 1f);
                ntRt.pivot = new Vector2(0.5f, 0.5f);
                ntRt.anchoredPosition = new Vector2(0f, 8f);
                ntRt.sizeDelta = new Vector2(50f, 16f);
                teammateNames[i] = nameTag;

                // Downed Alert Overlay
                var downed = CreateUIObject("Downed_Overlay", slot);
                var dRt = downed.GetComponent<RectTransform>();
                dRt.sizeDelta = new Vector2(66f, 66f);
                var dImg = downed.AddComponent<Image>();
                dImg.color = new Color(0.9f, 0.15f, 0.15f, 0.85f);
                teammateDownedOverlays[i] = downed;

                var timerText = CreateTMPText("TimerText", downed, "42s", 14f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
                StretchFull(timerText.gameObject);
                teammateDownedTimers[i] = timerText;

                downed.SetActive(false); // Ẩn mặc định khi chưa downed
            }

            // ==========================================
            // B. BOTTOM-LEFT VITALS HUB (Panel độc lập vát cạnh)
            // ==========================================
            var vitalsHub = CreateUIObject("BottomLeft_VitalsHub", safeArea);
            var vitalsRt = vitalsHub.GetComponent<RectTransform>();
            vitalsRt.anchorMin = new Vector2(0f, 0f);
            vitalsRt.anchorMax = new Vector2(0f, 0f);
            vitalsRt.pivot = new Vector2(0f, 0f);
            vitalsRt.anchoredPosition = new Vector2(40f, 40f);
            vitalsRt.sizeDelta = new Vector2(430f, 96f);

            // 1. Khung nền (Vitals_Background): Image nền tối viền vát cạnh RGBA(12, 16, 24, 235), Width = 360, Height = 96
            var vitalsBg = CreateUIObject("Vitals_Background", vitalsHub);
            var vBgRt = vitalsBg.GetComponent<RectTransform>();
            vBgRt.anchorMin = new Vector2(0f, 0f);
            vBgRt.anchorMax = new Vector2(0f, 1f);
            vBgRt.pivot = new Vector2(0f, 0.5f);
            vBgRt.anchoredPosition = Vector2.zero;
            vBgRt.sizeDelta = new Vector2(360f, 0f);

            var vBgImg = vitalsBg.AddComponent<Image>();
            vBgImg.color = new Color(12f / 255f, 16f / 255f, 24f / 255f, 235f / 255f);

            var vTopAccent = CreateUIObject("TopAccent_Line", vitalsBg);
            var vtaRt = vTopAccent.GetComponent<RectTransform>();
            vtaRt.anchorMin = new Vector2(0f, 1f);
            vtaRt.anchorMax = new Vector2(1f, 1f);
            vtaRt.pivot = new Vector2(0.5f, 1f);
            vtaRt.anchoredPosition = Vector2.zero;
            vtaRt.sizeDelta = new Vector2(0f, 2.5f);
            var vtaImg = vTopAccent.AddComponent<Image>();
            vtaImg.color = new Color(0f, 0.85f, 1f, 0.75f); // Cyan accent trim

            var vitalsLayout = vitalsBg.AddComponent<VerticalLayoutGroup>();
            vitalsLayout.padding = new RectOffset(18, 18, 14, 14);
            vitalsLayout.spacing = 8f;
            vitalsLayout.childControlWidth = true;
            vitalsLayout.childControlHeight = false;

            // Thanh Máu (HP): Slider ngang kích thước 324 x 24. Nền xám đen RGBA(30, 32, 40, 255), Fill đỏ #E62D2D. Text TMP ở giữa: 100 / 100
            var healthBar = CreateUIObject("HealthBar", vitalsBg);
            var hRt = healthBar.GetComponent<RectTransform>();
            hRt.sizeDelta = new Vector2(324f, 24f);

            var (ghostSlider, actualSlider) = CreateDualLayerHealthSlider("HealthBarGroup", healthBar);
            var healthText = CreateTMPText("HealthText", healthBar, "100 / 100", 14f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
            StretchFull(healthText.gameObject);

            // Thanh Giáp (AP): Slider ngang nằm ngay dưới thanh máu, kích thước 324 x 14. Nền tối, Fill xanh Cyan sáng #1EBEFF. Text TMP: 50 / 50
            var armorBar = CreateUIObject("ArmorBar", vitalsBg);
            var abRt = armorBar.GetComponent<RectTransform>();
            abRt.sizeDelta = new Vector2(324f, 14f);

            var armorSlider = CreateSimpleSlider("ArmorSlider", armorBar, new Color(20f / 255f, 24f / 255f, 32f / 255f, 255f / 255f), new Color(30f / 255f, 190f / 255f, 255f / 255f, 255f / 255f));
            armorSlider.maxValue = 60f;
            armorSlider.value = 50f;

            var armorValText = CreateTMPText("ArmorValueText", armorBar, "50 / 50", 11f, TextAlignmentOptions.Center, new Color(0.85f, 0.95f, 1f), FontStyles.Bold);
            StretchFull(armorValText.gameObject);

            // Nút Cơ Động (Dash): Biểu tượng dạng icon vát cạnh/tròn tinh tế, kích thước 46 x 46, Radial 360 Fill khi hồi chiêu
            var dashButton = CreateUIObject("DashCooldownBadge", vitalsHub);
            var dbRt = dashButton.GetComponent<RectTransform>();
            dbRt.anchorMin = new Vector2(0f, 0.5f);
            dbRt.anchorMax = new Vector2(0f, 0.5f);
            dbRt.pivot = new Vector2(0f, 0.5f);
            dbRt.anchoredPosition = new Vector2(372f, 0f);
            dbRt.sizeDelta = new Vector2(46f, 46f);

            var dbBgImg = dashButton.AddComponent<Image>();
            dbBgImg.color = new Color(20f / 255f, 25f / 255f, 36f / 255f, 240f / 255f);

            var dashRadialObj = CreateUIObject("Dash_Radial", dashButton);
            var drRt = dashRadialObj.GetComponent<RectTransform>();
            drRt.sizeDelta = new Vector2(42f, 42f);
            var dashRadialImg = dashRadialObj.AddComponent<Image>();
            dashRadialImg.color = new Color(0.15f, 1f, 0.5f, 0.9f);
            dashRadialImg.type = Image.Type.Filled;
            dashRadialImg.fillMethod = Image.FillMethod.Radial360;
            dashRadialImg.fillOrigin = (int)Image.Origin360.Top;
            dashRadialImg.fillAmount = 1f;

            var dashText = CreateTMPText("DashText", dashButton, "READY", 9.5f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);
            StretchFull(dashText.gameObject);

            // ==========================================
            // C. BOTTOM-RIGHT WEAPON HUB (Hierarchy chuẩn sạch sẽ)
            // ==========================================
            var weaponHub = CreateUIObject("BottomRight_WeaponHub", safeArea);
            var weaponRt = weaponHub.GetComponent<RectTransform>();
            weaponRt.anchorMin = new Vector2(1f, 0f);
            weaponRt.anchorMax = new Vector2(1f, 0f);
            weaponRt.pivot = new Vector2(1f, 0f);
            weaponRt.anchoredPosition = new Vector2(-40f, 40f);
            weaponRt.sizeDelta = new Vector2(380f, 140f);

            var weaponBg = CreateUIObject("Background_Panel", weaponHub);
            StretchFull(weaponBg);
            var wBgImg = weaponBg.AddComponent<Image>();
            wBgImg.color = new Color(15f / 255f, 18f / 255f, 24f / 255f, 220f / 255f);

            var wTopAccent = CreateUIObject("TopAccent_Line", weaponBg);
            var wtaRt = wTopAccent.GetComponent<RectTransform>();
            wtaRt.anchorMin = new Vector2(0f, 1f);
            wtaRt.anchorMax = new Vector2(1f, 1f);
            wtaRt.pivot = new Vector2(0.5f, 1f);
            wtaRt.anchoredPosition = Vector2.zero;
            wtaRt.sizeDelta = new Vector2(0f, 2.5f);
            var wtaImg = wTopAccent.AddComponent<Image>();
            wtaImg.color = new Color(1f, 0.65f, 0.1f, 0.75f); // Amber accent trim

            var weaponLayout = weaponHub.AddComponent<VerticalLayoutGroup>();
            weaponLayout.padding = new RectOffset(16, 16, 12, 12);
            weaponLayout.spacing = 6f;
            weaponLayout.childAlignment = TextAnchor.LowerRight;
            weaponLayout.childControlWidth = true;
            weaponLayout.childControlHeight = false;

            // 1. SlotBadges (HorizontalLayoutGroup: [1] CHÍNH | [2] PHỤ)
            var slotBadges = CreateUIObject("SlotBadges", weaponHub);
            slotBadges.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 22f);
            var ssLayout = slotBadges.AddComponent<HorizontalLayoutGroup>();
            ssLayout.childAlignment = TextAnchor.MiddleRight;
            ssLayout.spacing = 8f;
            ssLayout.childControlWidth = false;
            ssLayout.childControlHeight = false;

            var slot1 = CreateUIObject("Slot1_Badge", slotBadges);
            slot1.GetComponent<RectTransform>().sizeDelta = new Vector2(85f, 22f);
            var s1Img = slot1.AddComponent<Image>();
            s1Img.color = new Color(1f, 0.67f, 0.08f, 0.35f);
            CreateTMPText("Text", slot1, "[1] CHÍNH", 12f, TextAlignmentOptions.Center, Color.white, FontStyles.Bold);

            var slot2 = CreateUIObject("Slot2_Badge", slotBadges);
            slot2.GetComponent<RectTransform>().sizeDelta = new Vector2(85f, 22f);
            var s2Img = slot2.AddComponent<Image>();
            s2Img.color = new Color(0.2f, 0.2f, 0.25f, 0.35f);
            CreateTMPText("Text", slot2, "[2] PHỤ", 12f, TextAlignmentOptions.Center, new Color(0.7f, 0.7f, 0.7f));

            // 2. WeaponNameGroup
            var nameGroup = CreateUIObject("WeaponNameGroup", weaponHub);
            nameGroup.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 26f);
            var ngLayout = nameGroup.AddComponent<HorizontalLayoutGroup>();
            ngLayout.childAlignment = TextAnchor.MiddleRight;
            ngLayout.spacing = 8f;
            ngLayout.childControlWidth = false;
            ngLayout.childControlHeight = false;

            var weaponNameText = CreateTMPText("WeaponNameText", nameGroup, "SÚNG LỤC (PISTOL)", 20f, TextAlignmentOptions.Right, Color.white, FontStyles.Bold);
            weaponNameText.rectTransform.sizeDelta = new Vector2(200f, 26f);
            weaponNameText.textWrappingMode = TextWrappingModes.NoWrap;

            var fireModeBadge = CreateTMPText("FireModeBadge", nameGroup, "[SEMI]", 14f, TextAlignmentOptions.Right, new Color(30f / 255f, 190f / 255f, 255f / 255f));
            fireModeBadge.rectTransform.sizeDelta = new Vector2(80f, 26f);
            fireModeBadge.textWrappingMode = TextWrappingModes.NoWrap;

            // 3. AmmoDisplayGroup (HorizontalLayoutGroup, ChildAlignment: MiddleRight)
            var ammoGroup = CreateUIObject("AmmoDisplayGroup", weaponHub);
            ammoGroup.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 50f);
            var agLayout = ammoGroup.AddComponent<HorizontalLayoutGroup>();
            agLayout.childAlignment = TextAnchor.MiddleRight;
            agLayout.spacing = 6f;
            agLayout.childControlWidth = false;
            agLayout.childControlHeight = false;

            var weaponSilhouette = CreateUIObject("Icon_WeaponSilhouette", ammoGroup);
            weaponSilhouette.GetComponent<RectTransform>().sizeDelta = new Vector2(50f, 30f);
            var wsImg = weaponSilhouette.AddComponent<Image>();
            wsImg.color = new Color(0.85f, 0.9f, 1f, 0.75f);

            var magAmmoText = CreateTMPText("CurrentAmmoText", ammoGroup, "12", 44f, TextAlignmentOptions.Right, new Color(1f, 0.65f, 0.1f), FontStyles.Bold);
            magAmmoText.rectTransform.sizeDelta = new Vector2(70f, 48f);
            magAmmoText.textWrappingMode = TextWrappingModes.NoWrap;

            var slashSeparator = CreateTMPText("SlashSeparator", ammoGroup, " / ", 26f, TextAlignmentOptions.Center, new Color(0.6f, 0.65f, 0.75f));
            slashSeparator.rectTransform.sizeDelta = new Vector2(25f, 32f);
            slashSeparator.gameObject.SetActive(false); // Ẩn mặc định để ReserveAmmoText tự hiển thị '/ {mag} ({reserve})'

            var reserveAmmoText = CreateTMPText("ReserveAmmoText", ammoGroup, "/ 12 (120)", 22f, TextAlignmentOptions.Left, new Color(0.8f, 0.85f, 0.9f));
            reserveAmmoText.rectTransform.sizeDelta = new Vector2(140f, 32f);
            reserveAmmoText.textWrappingMode = TextWrappingModes.NoWrap;

            // 4. ReloadProgressBar (Slider 4px dưới chân cụm số đạn)
            var reloadBar = CreateSimpleSlider("ReloadProgressBar", weaponHub, new Color(0.1f, 0.1f, 0.15f), new Color(1f, 0.8f, 0.2f));
            reloadBar.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 4f);
            reloadBar.gameObject.SetActive(false); // Ẩn khi không nạp đạn

            // ==========================================
            // C. CENTER COMBAT RETICLE
            // ==========================================
            var reticleHub = CreateUIObject("Center_CombatReticle", safeArea);
            var retRt = reticleHub.GetComponent<RectTransform>();
            retRt.anchorMin = new Vector2(0.5f, 0.5f);
            retRt.anchorMax = new Vector2(0.5f, 0.5f);
            retRt.pivot = new Vector2(0.5f, 0.5f);
            retRt.sizeDelta = new Vector2(100f, 100f);

            // Crosshair
            var crosshair = CreateUIObject("Crosshair", reticleHub);
            StretchFull(crosshair);
            CreateCrosshairLines(crosshair);

            // Hitmarker
            var hitmarker = CreateUIObject("Hitmarker", reticleHub);
            StretchFull(hitmarker);
            var hmGroup = hitmarker.AddComponent<CanvasGroup>();
            hmGroup.alpha = 0f;
            var hmImg = hitmarker.AddComponent<Image>();
            hmImg.color = Color.white;
            CreateHitmarkerLines(hitmarker);

            // Reload Alert
            var reloadAlert = CreateTMPText("ReloadAlert", reticleHub, "[!] RELOAD [R]", 18f, TextAlignmentOptions.Center, new Color(1f, 0.25f, 0.25f), FontStyles.Bold);
            reloadAlert.rectTransform.anchoredPosition = new Vector2(0f, -45f);
            reloadAlert.rectTransform.sizeDelta = new Vector2(200f, 30f);
            reloadAlert.gameObject.SetActive(false);

            // Gán SerializedProperties cho PlayerHUD
            var so = new SerializedObject(hudController);
            so.FindProperty("_teamRosterRoot").objectReferenceValue = trRt;
            so.FindProperty("_vitalsHubRoot").objectReferenceValue = vitalsRt;
            so.FindProperty("_weaponHubRoot").objectReferenceValue = weaponRt;
            so.FindProperty("_weaponSilhouetteIcon").objectReferenceValue = wsImg;
            so.FindProperty("_healthGhostSlider").objectReferenceValue = ghostSlider;
            so.FindProperty("_healthActualSlider").objectReferenceValue = actualSlider;
            so.FindProperty("_healthText").objectReferenceValue = healthText;
            so.FindProperty("_armorSlider").objectReferenceValue = armorSlider;
            so.FindProperty("_armorValueText").objectReferenceValue = armorValText;
            so.FindProperty("_dashCooldownRadial").objectReferenceValue = dashRadialImg;
            so.FindProperty("_dashCooldownText").objectReferenceValue = dashText;

            so.FindProperty("_slot1Badge").objectReferenceValue = s1Img;
            so.FindProperty("_slot2Badge").objectReferenceValue = s2Img;
            so.FindProperty("_weaponNameText").objectReferenceValue = weaponNameText;
            so.FindProperty("_fireModeBadge").objectReferenceValue = fireModeBadge;
            so.FindProperty("_magAmmoText").objectReferenceValue = magAmmoText;
            so.FindProperty("_slashSeparatorText").objectReferenceValue = slashSeparator;
            so.FindProperty("_reserveAmmoText").objectReferenceValue = reserveAmmoText;
            so.FindProperty("_reloadProgressBar").objectReferenceValue = reloadBar;

            so.FindProperty("_crosshairRoot").objectReferenceValue = retRt;
            so.FindProperty("_hitmarkerImage").objectReferenceValue = hmImg;
            so.FindProperty("_hitmarkerCanvasGroup").objectReferenceValue = hmGroup;
            so.FindProperty("_reloadAlertText").objectReferenceValue = reloadAlert;
            so.FindProperty("_lowHealthVignette").objectReferenceValue = vignetteImg;

            var propTeammates = so.FindProperty("_teammateWidgets");
            propTeammates.arraySize = 3;
            for (int i = 0; i < 3; i++)
            {
                var elem = propTeammates.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("root").objectReferenceValue = teammateRoots[i];
                elem.FindPropertyRelative("avatarImage").objectReferenceValue = teammateAvatars[i];
                elem.FindPropertyRelative("healthRingRadial").objectReferenceValue = teammateRings[i];
                elem.FindPropertyRelative("healthText").objectReferenceValue = teammateHpTexts[i];
                elem.FindPropertyRelative("nameText").objectReferenceValue = teammateNames[i];
                elem.FindPropertyRelative("downedOverlay").objectReferenceValue = teammateDownedOverlays[i];
                elem.FindPropertyRelative("downedTimerText").objectReferenceValue = teammateDownedTimers[i];
            }
            so.ApplyModifiedProperties();

            // Gán thêm GameplayHUD để đảm bảo tương thích 100% với các hệ thống cũ
            var gameplayHud = root.AddComponent<GameplayHUD>();
            var soG = new SerializedObject(gameplayHud);
            soG.FindProperty("_healthSlider").objectReferenceValue = actualSlider;
            soG.FindProperty("_healthText").objectReferenceValue = healthText;
            soG.FindProperty("_armorSlider").objectReferenceValue = armorSlider;
            soG.FindProperty("_armorText").objectReferenceValue = armorValText;
            soG.FindProperty("_weaponNameText").objectReferenceValue = weaponNameText;
            soG.FindProperty("_ammoText").objectReferenceValue = null;
            soG.FindProperty("_currentAmmoText").objectReferenceValue = magAmmoText;
            soG.FindProperty("_reserveAmmoText").objectReferenceValue = reserveAmmoText;
            soG.FindProperty("_fireModeText").objectReferenceValue = fireModeBadge;
            soG.FindProperty("_slot1Badge").objectReferenceValue = s1Img;
            soG.FindProperty("_slot2Badge").objectReferenceValue = s2Img;
            soG.FindProperty("_reloadProgressSlider").objectReferenceValue = reloadBar;
            soG.FindProperty("_reloadPromptText").objectReferenceValue = reloadAlert;
            soG.FindProperty("_crosshairObject").objectReferenceValue = crosshair;
            soG.FindProperty("_hitmarkerImage").objectReferenceValue = hmImg;
            soG.ApplyModifiedProperties();

            // Lưu Prefab mới
            PrefabUtility.SaveAsPrefabAsset(root, CombatHudPrefabPath);
            Debug.Log($"<color=#00FF88>[HellfireUIBuilder] ĐÃ TẠO PREFAB: {CombatHudPrefabPath}</color>");

            // Thay thế các Prefab cũ
            PrefabUtility.SaveAsPrefabAsset(root, OldPlayerHudProjectPrefabPath);
            PrefabUtility.SaveAsPrefabAsset(root, OldPlayerHudResourcePrefabPath);
            Debug.Log($"<color=#00FF88>[HellfireUIBuilder] ĐÃ THAY THẾ PREFAB CŨ TẠI: {OldPlayerHudProjectPrefabPath} & {OldPlayerHudResourcePrefabPath}</color>");

            DestroyImmediate(root);
        }

        #endregion


        #region 2. HELPER METHODS CHO UI DỰNG TỰ ĐỘNG

        private static GameObject CreateUIObject(string name, GameObject parent)
        {
            var go = new GameObject(name);
            go.AddComponent<RectTransform>();
            if (parent != null)
            {
                go.transform.SetParent(parent.transform, false);
            }
            return go;
        }

        private static void StretchFull(GameObject go)
        {
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
        }

        private static TextMeshProUGUI CreateTMPText(string name, GameObject parent, string text, float fontSize, TextAlignmentOptions alignment, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = CreateUIObject(name, parent);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (_cachedFont != null) tmp.font = _cachedFont;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private static Slider CreateSimpleSlider(string name, GameObject parent, Color bgColor, Color fillColor)
        {
            var root = CreateUIObject(name, parent);
            var rt = root.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(200f, 16f);

            var bg = CreateUIObject("Background", root);
            StretchFull(bg);
            var bgImg = bg.AddComponent<Image>();
            bgImg.color = bgColor;

            var fillArea = CreateUIObject("Fill Area", root);
            StretchFull(fillArea);

            var fill = CreateUIObject("Fill", fillArea);
            var fillRt = fill.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.sizeDelta = Vector2.zero;
            var fillImg = fill.AddComponent<Image>();
            fillImg.color = fillColor;

            var slider = root.AddComponent<Slider>();
            slider.fillRect = fillRt;
            slider.targetGraphic = bgImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 1f;
            slider.interactable = false;

            return slider;
        }

        private static (Slider ghost, Slider actual) CreateDualLayerHealthSlider(string name, GameObject parent)
        {
            var root = CreateUIObject(name, parent);
            StretchFull(root);

            var bg = CreateUIObject("Background", root);
            StretchFull(bg);
            var bgImg = bg.AddComponent<Image>();
            bgImg.color = new Color(0.12f, 0.12f, 0.15f, 0.9f);

            // Ghost Slider (Màu trắng ngà tụt chậm)
            var ghostRoot = CreateUIObject("GhostSlider", root);
            StretchFull(ghostRoot);
            var gFillArea = CreateUIObject("Fill Area", ghostRoot);
            StretchFull(gFillArea);
            var gFill = CreateUIObject("Fill", gFillArea);
            var gfRt = gFill.GetComponent<RectTransform>();
            gfRt.anchorMin = Vector2.zero;
            gfRt.anchorMax = Vector2.one;
            gfRt.sizeDelta = Vector2.zero;
            var gfImg = gFill.AddComponent<Image>();
            gfImg.color = new Color(240f / 255f, 240f / 255f, 240f / 255f, 180f / 255f);

            var ghostSlider = ghostRoot.AddComponent<Slider>();
            ghostSlider.fillRect = gfRt;
            ghostSlider.direction = Slider.Direction.LeftToRight;
            ghostSlider.minValue = 0f;
            ghostSlider.maxValue = 100f;
            ghostSlider.value = 100f;
            ghostSlider.interactable = false;

            // Actual Slider (Màu đỏ tươi co tức thì)
            var actualRoot = CreateUIObject("ActualSlider", root);
            StretchFull(actualRoot);
            var aFillArea = CreateUIObject("Fill Area", actualRoot);
            StretchFull(aFillArea);
            var aFill = CreateUIObject("Fill", aFillArea);
            var afRt = aFill.GetComponent<RectTransform>();
            afRt.anchorMin = Vector2.zero;
            afRt.anchorMax = Vector2.one;
            afRt.sizeDelta = Vector2.zero;
            var afImg = aFill.AddComponent<Image>();
            afImg.color = new Color(230f / 255f, 45f / 255f, 45f / 255f, 255f / 255f);

            var actualSlider = actualRoot.AddComponent<Slider>();
            actualSlider.fillRect = afRt;
            actualSlider.direction = Slider.Direction.LeftToRight;
            actualSlider.minValue = 0f;
            actualSlider.maxValue = 100f;
            actualSlider.value = 100f;
            actualSlider.interactable = false;

            return (ghostSlider, actualSlider);
        }

        private static void CreateCrosshairLines(GameObject parent)
        {
            // 4 cạnh tâm ngắm co giãn
            CreateLine("Top", parent, new Vector2(0f, 12f), new Vector2(2f, 8f));
            CreateLine("Bottom", parent, new Vector2(0f, -12f), new Vector2(2f, 8f));
            CreateLine("Left", parent, new Vector2(-12f, 0f), new Vector2(8f, 2f));
            CreateLine("Right", parent, new Vector2(12f, 0f), new Vector2(8f, 2f));
            CreateLine("CenterDot", parent, Vector2.zero, new Vector2(3f, 3f));
        }

        private static void CreateHitmarkerLines(GameObject parent)
        {
            // 4 vạch chéo 45 độ
            CreateRotatedLine("TopLeft", parent, new Vector2(-10f, 10f), 45f);
            CreateRotatedLine("TopRight", parent, new Vector2(10f, 10f), -45f);
            CreateRotatedLine("BottomLeft", parent, new Vector2(-10f, -10f), -45f);
            CreateRotatedLine("BottomRight", parent, new Vector2(10f, -10f), 45f);
        }

        private static void CreateLine(string name, GameObject parent, Vector2 pos, Vector2 size)
        {
            var line = CreateUIObject(name, parent);
            var rt = line.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = line.AddComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.85f);
            img.raycastTarget = false;
        }

        private static void CreateRotatedLine(string name, GameObject parent, Vector2 pos, float rotZ)
        {
            var line = CreateUIObject(name, parent);
            var rt = line.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(2f, 10f);
            rt.localRotation = Quaternion.Euler(0f, 0f, rotZ);
            var img = line.AddComponent<Image>();
            img.color = Color.white;
            img.raycastTarget = false;
        }

        #endregion
    }
}
#endif

