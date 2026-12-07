using System;
using System.IO;
using System.Linq;
using Hellfire.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Hellfire.EditorTools
{
    /// <summary>Idempotent editor utility for rebuilding the PlayerHUD vitals and weapon panels.</summary>
    public static class PlayerHUDPrefabRefactor
    {
        private const string PrefabPath = "Assets/_Project/Prefabs/UI/PlayerHUD.prefab";
        private const string HudArtPath = "Assets/_Project/Art/Models/HUD/";
        private const string TmpFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        [MenuItem("Hellfire/UI/Apply PlayerHUD Layout")]
        public static void Apply()
        {
            Sprite healFrameSprite = LoadSprite("HealBar.png");
            Sprite healthFillSprite = LoadSprite("Heath.png");
            Sprite shieldSprite = LoadSprite("Shield.png");
            Sprite weaponFrameSprite = LoadSprite("WeaponsBar.png");
            Sprite slotActiveSprite = LoadSprite("Num.png");
            Sprite slotInactiveSprite = LoadSprite("Num 1.png");
            Sprite[] teammateSprites = LoadNamedSprites("Teammate.png", "Teammate_0", "Teammate_1", "Teammate_2", "Teammate_3", "Teammate_4");
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpFontPath);
            LogSpriteAsset("Slot Active Sprite", slotActiveSprite);
            LogSpriteAsset("Slot Inactive Sprite", slotInactiveSprite);

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                RectTransform rootRect = root.GetComponent<RectTransform>();
                if (rootRect != null) rootRect.localScale = Vector3.one;

                CanvasScaler scaler = root.GetComponent<CanvasScaler>();
                if (scaler != null)
                {
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f, 1080f);
                    scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                    scaler.matchWidthOrHeight = 0.5f;
                }
                Canvas canvas = root.GetComponent<Canvas>();
                if (canvas != null) canvas.renderMode = RenderMode.ScreenSpaceOverlay;

                Transform safeArea = FindNamed(root.transform, "SafeAreaContainer");
                RectTransform vitalsHub = RequireRect(root.transform, "BottomLeft_VitalsHub");
                RectTransform weaponHub = RequireRect(root.transform, "BottomRight_WeaponHub");
                RectTransform safeRect = safeArea != null ? safeArea.GetComponent<RectTransform>() : null;
                if (safeRect != null)
                {
                    safeRect.anchorMin = Vector2.zero;
                    safeRect.anchorMax = Vector2.one;
                    safeRect.offsetMin = Vector2.zero;
                    safeRect.offsetMax = Vector2.zero;
                    safeRect.localScale = Vector3.one;
                }
                if (safeArea != null)
                {
                    vitalsHub.SetParent(safeArea, false);
                    weaponHub.SetParent(safeArea, false);
                }
                float healthAspect = healFrameSprite.rect.width / healFrameSprite.rect.height;
                float weaponAspect = weaponFrameSprite.rect.width / weaponFrameSprite.rect.height;
                float healthFrameHeight = 620f / healthAspect;
                float weaponFrameHeight = 560f / weaponAspect;
                ConfigureHub(vitalsHub, new Vector2(620f, healthFrameHeight + 30f), new Vector2(40f, 36f), Vector2.zero, Vector2.zero);
                ConfigureHub(weaponHub, new Vector2(560f, weaponFrameHeight * 1.4f), new Vector2(-40f, 36f), new Vector2(1f, 0f), new Vector2(1f, 0f));
                VerticalLayoutGroup weaponHubLayout = weaponHub.GetComponent<VerticalLayoutGroup>();
                if (weaponHubLayout != null) UnityEngine.Object.DestroyImmediate(weaponHubLayout, true);

                ConfigureCorner(safeArea, "TopLeft_TeamRosterHub", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -36f));
                ConfigureCorner(safeArea, "Center_CombatReticle", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero);

                Transform oldHealthFrame = FindNamed(root.transform, "HealthBar") ?? FindNamed(root.transform, "HealthFrame");
                Transform healthFillTransform = FindNamed(root.transform, "Heath") ?? FindNamed(root.transform, "Heath_Fill");
                Transform oldHealthText = FindNamed(root.transform, "HealthText");
                Image healthFrame = RequireImage(oldHealthFrame, "HealthFrame");
                healthFrame.sprite = healFrameSprite;
                ConfigureAnchored((RectTransform)healthFrame.transform, vitalsHub, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(620f, healthFrameHeight));
                AspectRatioFitter healthFitter = healthFrame.GetComponent<AspectRatioFitter>();
                if (healthFitter == null) healthFitter = healthFrame.gameObject.AddComponent<AspectRatioFitter>();
                healthFitter.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
                healthFitter.aspectRatio = healthAspect;
                healthFrame.preserveAspect = false;
                healthFrame.raycastTarget = false;

                Image fillImage = RequireImage(healthFillTransform, "Heath_Fill");
                fillImage.sprite = healthFillSprite;
                RectTransform healthBarSlot = GetOrCreateRect(healthFrame.transform, "HealthBar_Slot");
                ConfigureAnchored(healthBarSlot, healthFrame.transform, new Vector2(0.21f, 0.17f), new Vector2(0.71f, 0.45f), new Vector2(0.5f, 0.5f));
                ConfigureAnchored(fillImage.rectTransform, healthBarSlot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
                fillImage.type = Image.Type.Filled;
                fillImage.fillMethod = Image.FillMethod.Horizontal;
                fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
                fillImage.fillAmount = 1f;
                fillImage.preserveAspect = false;
                fillImage.raycastTarget = false;

                Image healthBg = FindNamed(root.transform, "HealthBg")?.GetComponent<Image>() ?? GetOrCreateImage(healthBarSlot, "HealthBg");
                healthBg.transform.SetParent(healthBarSlot, false);
                ConfigureCorner(healthBarSlot, healthBg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                healthBg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
                healthBg.color = new Color(12f / 255f, 14f / 255f, 18f / 255f, 0.85f);
                healthBg.raycastTarget = false;
                healthBg.transform.SetAsFirstSibling();
                fillImage.transform.SetSiblingIndex(1);

                TextMeshProUGUI healthText = RequireText(oldHealthText, "HealthText", font);
                ConfigureAnchored(healthText.rectTransform, healthBarSlot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
                ConfigureText(healthText, font, 22f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
                healthText.enableAutoSizing = true;
                healthText.fontSizeMin = 16f;
                healthText.fontSizeMax = 26f;
                healthText.margin = Vector4.zero;
                healthText.outlineColor = new Color(0f, 0f, 0f, 0.9f);
                healthText.outlineWidth = 0.2f;
                healthText.transform.SetAsLastSibling();

                Transform armorStatusTransform = FindNamed(root.transform, "ArmorStatus");
                RectTransform armorStatus = armorStatusTransform != null
                    ? armorStatusTransform.GetComponent<RectTransform>()
                    : GetOrCreateRect(root.transform, "ArmorStatus");
                armorStatus.name = "ArmorStatus";
                ConfigureAnchored(armorStatus, healthFrame.transform, new Vector2(0.04f, 0.14f), new Vector2(0.21f, 0.92f), new Vector2(0.5f, 0.5f));
                Image obsoleteArmorImage = armorStatus.GetComponent<Image>();
                if (obsoleteArmorImage != null) UnityEngine.Object.DestroyImmediate(obsoleteArmorImage, true);
                CanvasRenderer obsoleteRenderer = armorStatus.GetComponent<CanvasRenderer>();
                if (obsoleteRenderer != null) UnityEngine.Object.DestroyImmediate(obsoleteRenderer, true);

                Image shieldImage = GetOrCreateImage(armorStatus, "Shield_Icon");
                shieldImage.sprite = shieldSprite;
                shieldImage.preserveAspect = true;
                shieldImage.raycastTarget = false;
                ConfigureAnchored((RectTransform)shieldImage.transform, armorStatus, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));

                TextMeshProUGUI armorText = RequireText(FindNamed(root.transform, "ArmorText"), "ArmorText", font);
                ConfigureAnchored(armorText.rectTransform, armorStatus, new Vector2(0.15f, 0.12f), new Vector2(0.85f, 0.48f), new Vector2(0.5f, 0.5f));
                ConfigureText(armorText, font, 18f, FontStyles.Bold, new Color(0.8f, 0.91f, 1f), TextAlignmentOptions.Center);
                armorText.enableAutoSizing = true;
                armorText.fontSizeMin = 14f;
                armorText.fontSizeMax = 22f;
                armorText.margin = Vector4.zero;
                armorStatus.SetAsLastSibling();

                Transform oniStatus = FindNamed(root.transform, "OniStatus") ?? FindNamed(root.transform, "OnlStatus");
                if (oniStatus != null)
                {
                    oniStatus.name = "OniStatus";
                    RectTransform oniRect = oniStatus.GetComponent<RectTransform>();
                    if (oniRect != null)
                    {
                        oniRect.SetParent(vitalsHub, false);
                        oniRect.anchorMin = oniRect.anchorMax = new Vector2(0f, 1f);
                        oniRect.pivot = new Vector2(0f, 0f);
                        oniRect.anchoredPosition = new Vector2(24f, 8f);
                        oniRect.sizeDelta = new Vector2(22f, 22f);
                        oniRect.localScale = Vector3.one;
                    }
                }

                Transform oldWeaponFrame = FindNamed(root.transform, "WeaponsBar") ?? FindNamed(root.transform, "WeaponsFrame");
                Image weaponFrame = RequireImage(oldWeaponFrame, "WeaponsFrame");
                weaponFrame.sprite = weaponFrameSprite;
                weaponFrame.preserveAspect = false;
                weaponFrame.raycastTarget = false;
                ConfigureAnchored((RectTransform)weaponFrame.transform, weaponHub, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(560f, weaponFrameHeight));
                AspectRatioFitter weaponFitter = weaponFrame.GetComponent<AspectRatioFitter>();
                if (weaponFitter == null) weaponFitter = weaponFrame.gameObject.AddComponent<AspectRatioFitter>();
                weaponFitter.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight;
                weaponFitter.aspectRatio = weaponAspect;

                RectTransform iconContainer = FindNamed(root.transform, "WeaponIcon_Container")?.GetComponent<RectTransform>() ?? GetOrCreateRect(weaponFrame.transform, "WeaponIcon_Container");
                iconContainer.SetParent(weaponFrame.transform, false);
                ConfigureAnchored(iconContainer, weaponFrame.transform, new Vector2(0.76f, 0.24f), new Vector2(0.89f, 0.84f), new Vector2(0.5f, 0.5f));
                Image weaponIcon = FindNamed(root.transform, "WeaponIcon")?.GetComponent<Image>() ?? GetOrCreateImage(iconContainer, "WeaponIcon");
                weaponIcon.transform.SetParent(iconContainer, false);
                weaponIcon.preserveAspect = true;
                weaponIcon.raycastTarget = false;
                Stretch((RectTransform)weaponIcon.transform, iconContainer);
                weaponIcon.gameObject.SetActive(false);

                Transform slotRowTransform = FindNamed(root.transform, "WeaponSlots_Row");
                RectTransform slotRow = slotRowTransform != null
                    ? slotRowTransform.GetComponent<RectTransform>()
                    : GetOrCreateRect(root.transform, "WeaponSlots_Row");
                slotRow.SetParent(weaponFrame.transform, false);
                slotRow.anchorMin = new Vector2(0.35f, 1.02f);
                slotRow.anchorMax = new Vector2(0.76f, 1.34f);
                slotRow.pivot = new Vector2(0.5f, 0.5f);
                slotRow.offsetMin = Vector2.zero;
                slotRow.offsetMax = Vector2.zero;
                slotRow.localScale = Vector3.one;
                HorizontalLayoutGroup slotLayout = slotRow.GetComponent<HorizontalLayoutGroup>();
                if (slotLayout == null) slotLayout = slotRow.gameObject.AddComponent<HorizontalLayoutGroup>();
                slotLayout.spacing = 12f;
                slotLayout.childAlignment = TextAnchor.MiddleCenter;
                slotLayout.childControlWidth = true;
                slotLayout.childControlHeight = true;
                slotLayout.childForceExpandWidth = true;
                slotLayout.childForceExpandHeight = true;

                var slot1 = BuildWeaponSlot(root.transform, slotRow, "WeaponSlot_1", "SlotBg", "1", Vector2.zero, font);
                var slot2 = BuildWeaponSlot(root.transform, slotRow, "WeaponSlot_2", "SlotBg", "2", Vector2.zero, font);
                slot1.image.sprite = slotActiveSprite;
                slot2.image.sprite = slotInactiveSprite;

                TextMeshProUGUI weaponNameText = GetOrCreateText(weaponHub, "WeaponName_Text", font);
                ConfigureAnchored(weaponNameText.rectTransform, weaponFrame.transform, new Vector2(0.41f, 0.56f), new Vector2(0.74f, 0.78f), new Vector2(0.5f, 0.5f));
                ConfigureText(weaponNameText, font, 20f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
                weaponNameText.enableAutoSizing = true;
                weaponNameText.fontSizeMin = 16f;
                weaponNameText.fontSizeMax = 24f;
                weaponNameText.margin = Vector4.zero;
                weaponNameText.textWrappingMode = TextWrappingModes.NoWrap;
                if (string.IsNullOrEmpty(weaponNameText.text)) weaponNameText.text = "WEAPON";

                TextMeshProUGUI ammoText = GetOrCreateText(weaponHub, "Ammo_Text", font);
                ConfigureAnchored(ammoText.rectTransform, weaponFrame.transform, new Vector2(0.39f, 0.21f), new Vector2(0.76f, 0.49f), new Vector2(0.5f, 0.5f));
                ConfigureText(ammoText, font, 27f, FontStyles.Bold, new Color(1f, 0.83f, 0.48f), TextAlignmentOptions.Center);
                ammoText.enableAutoSizing = true;
                ammoText.fontSizeMin = 22f;
                ammoText.fontSizeMax = 34f;
                ammoText.margin = Vector4.zero;
                ammoText.textWrappingMode = TextWrappingModes.NoWrap;
                if (string.IsNullOrEmpty(ammoText.text)) ammoText.text = "00 / 00";

                slotRow.SetAsLastSibling();
                if (slotRow.parent != weaponFrame.transform || slotRow.offsetMin != Vector2.zero || slotRow.offsetMax != Vector2.zero || slotRow.anchoredPosition != Vector2.zero || slotRow.localScale != Vector3.one)
                    throw new InvalidOperationException("WeaponSlots_Row must remain directly anchored to WeaponsFrame with zero offsets and scale.");

                Transform emptyHealthGroup = FindNamed(root.transform, "HealthBar_Group");
                if (emptyHealthGroup != null && emptyHealthGroup.childCount == 0) UnityEngine.Object.DestroyImmediate(emptyHealthGroup.gameObject, true);
                Transform emptyWeaponsGroup = FindNamed(root.transform, "WeaponsBar_Group");
                if (emptyWeaponsGroup != null && emptyWeaponsGroup.childCount == 0) UnityEngine.Object.DestroyImmediate(emptyWeaponsGroup.gameObject, true);

                PlayerHUD playerHud = root.GetComponent<PlayerHUD>();
                if (playerHud == null) throw new InvalidOperationException("PlayerHUD component was not found on the prefab root.");
                RectTransform roster = RequireRect(root.transform, "TopLeft_TeamRosterHub");
                ConfigureTeamRoster(roster, playerHud, teammateSprites, font);
                SetObject(playerHud, "_vitalsHubRoot", vitalsHub);
                SetObject(playerHud, "_weaponHubRoot", weaponHub);
                SetObject(playerHud, "_healthText", healthText);
                SetObject(playerHud, "_healthFrameImage", healthFrame);
                SetObject(playerHud, "_healthFillImage", fillImage);
                SetObject(playerHud, "_armorIcon", shieldImage);
                SetObject(playerHud, "_armorValueText", armorText);
                SetObject(playerHud, "_weaponsBarFrameImage", weaponFrame);
                SetObject(playerHud, "_weaponSilhouetteIcon", weaponIcon);
                SetObject(playerHud, "_weaponNameText", weaponNameText);
                SetObject(playerHud, "_weaponAmmoText", ammoText);
                SetObject(playerHud, "_slot1Badge", slot1.image);
                SetObject(playerHud, "_slot2Badge", slot2.image);
                SetObject(playerHud, "_slot1Label", slot1.label);
                SetObject(playerHud, "_slot2Label", slot2.label);
                SetObject(playerHud, "healBarFrameSprite", healFrameSprite);
                SetObject(playerHud, "healthFillSprite", healthFillSprite);
                SetObject(playerHud, "shieldSprite", shieldSprite);
                SetObject(playerHud, "weaponsBarFrameSprite", weaponFrameSprite);
                SetObject(playerHud, "slotActiveSprite", slotActiveSprite);
                SetObject(playerHud, "slotInactiveSprite", slotInactiveSprite);
                SetFloat(playerHud, "activeScale", 1.08f);
                SetFloat(playerHud, "inactiveScale", 1f);
                SetFloat(playerHud, "hudScaleMultiplier", 1f);
                SetInt(playerHud, "_activeWeaponSlot", 0);

                GameplayHUD gameplayHud = root.GetComponent<GameplayHUD>();
                if (gameplayHud != null)
                {
                    SetObject(gameplayHud, "_playerHud", playerHud);
                    SetObject(gameplayHud, "_healthText", healthText);
                    SetObject(gameplayHud, "_armorText", armorText);
                    SetObject(gameplayHud, "_weaponNameText", weaponNameText);
                    SetObject(gameplayHud, "_ammoText", ammoText);
                    SetObject(gameplayHud, "_slot1Badge", slot1.image);
                    SetObject(gameplayHud, "_slot2Badge", slot2.image);
                    SetObject(gameplayHud, "_slot1Text", slot1.label);
                    SetObject(gameplayHud, "_slot2Text", slot2.label);
                    SetObject(gameplayHud, "_currentAmmoText", null);
                    SetObject(gameplayHud, "_reserveAmmoText", null);
                }

                foreach (Image image in root.GetComponentsInChildren<Image>(true))
                {
                    if (image.GetComponent<Button>() == null && image.GetComponentInParent<Button>() == null)
                        image.raycastTarget = false;
                }
                foreach (TextMeshProUGUI text in root.GetComponentsInChildren<TextMeshProUGUI>(true))
                    text.raycastTarget = false;

                Canvas.ForceUpdateCanvases();
                ValidateAndLogNormalizedChildren(healthFrame.rectTransform,
                    healthBarSlot, armorStatus);
                ValidateAndLogNormalizedChildren(healthBarSlot, healthBg.rectTransform, fillImage.rectTransform, healthText.rectTransform);
                ValidateAndLogNormalizedChildren(armorStatus, shieldImage.rectTransform, armorText.rectTransform);
                foreach (TeammateHUDWidget widget in playerHud.TeammateWidgets)
                    ValidateTeamCard(widget);
                ValidateAndLogNormalizedChildren(weaponFrame.rectTransform,
                    iconContainer, weaponNameText.rectTransform, ammoText.rectTransform);
                ValidateAndLogNormalizedChildren(iconContainer, weaponIcon.rectTransform);
                ValidateAndLogNormalizedChildren(slot1.image.transform.parent as RectTransform, slot1.image.rectTransform, slot1.label.rectTransform);
                ValidateAndLogNormalizedChildren(slot2.image.transform.parent as RectTransform, slot2.image.rectTransform, slot2.label.rectTransform);
                Debug.Log($"PlayerHUD layout: BottomLeft_VitalsHub sizeDelta={vitalsHub.sizeDelta}, anchors={vitalsHub.anchorMin}..{vitalsHub.anchorMax}, anchoredPosition={vitalsHub.anchoredPosition}; BottomRight_WeaponHub sizeDelta={weaponHub.sizeDelta}, anchors={weaponHub.anchorMin}..{weaponHub.anchorMax}, anchoredPosition={weaponHub.anchoredPosition}; HealthFrame rect={healthFrame.rectTransform.rect.size}, anchors={healthFrame.rectTransform.anchorMin}..{healthFrame.rectTransform.anchorMax}, anchoredPosition={healthFrame.rectTransform.anchoredPosition}; WeaponsFrame rect={weaponFrame.rectTransform.rect.size}, anchors={weaponFrame.rectTransform.anchorMin}..{weaponFrame.rectTransform.anchorMax}, anchoredPosition={weaponFrame.rectTransform.anchoredPosition}; WeaponSlots_Row anchors={slotRow.anchorMin}..{slotRow.anchorMax} (intentionally above frame).");

                EditorUtility.SetDirty(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("PlayerHUD prefab layout and references applied.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [MenuItem("Hellfire/UI/Apply Teammate Roster Layout")]
        public static void ApplyTeamRoster()
        {
            Sprite[] teammateSprites = LoadNamedSprites("Teammate.png", "Teammate_0", "Teammate_1", "Teammate_2", "Teammate_3", "Teammate_4");
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpFontPath);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                PlayerHUD playerHud = root.GetComponent<PlayerHUD>();
                if (playerHud == null) throw new InvalidOperationException("PlayerHUD component was not found on the prefab root.");
                RectTransform roster = RequireRect(root.transform, "TopLeft_TeamRosterHub");
                ConfigureTeamRoster(roster, playerHud, teammateSprites, font);
                GameplayHUD gameplayHud = root.GetComponent<GameplayHUD>();
                if (gameplayHud != null) SetObject(gameplayHud, "_playerHud", playerHud);
                foreach (Image image in roster.GetComponentsInChildren<Image>(true)) image.raycastTarget = false;
                foreach (TextMeshProUGUI text in roster.GetComponentsInChildren<TextMeshProUGUI>(true)) text.raycastTarget = false;
                foreach (TeammateHUDWidget widget in playerHud.TeammateWidgets) ValidateTeamCard(widget);

                EditorUtility.SetDirty(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log("PlayerHUD teammate roster layout and references applied.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Sprite LoadSprite(string fileName)
        {
            string path = HudArtPath + fileName;
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
            if (sprites.Length == 0) throw new InvalidOperationException($"No Sprite subasset found at {path}.");
            string expectedName = Path.GetFileNameWithoutExtension(fileName);
            return sprites.FirstOrDefault(sprite => string.Equals(sprite.name, expectedName, StringComparison.OrdinalIgnoreCase)) ?? sprites[0];
        }

        private static Sprite[] LoadNamedSprites(string fileName, params string[] names)
        {
            string path = HudArtPath + fileName;
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
            return names.Select(name => sprites.FirstOrDefault(sprite => sprite.name == name)
                ?? throw new InvalidOperationException($"Sprite subasset '{name}' was not found at {path}.")).ToArray();
        }

        private static void ConfigureTeamRoster(RectTransform roster, PlayerHUD playerHud, Sprite[] sprites, TMP_FontAsset font)
        {
            roster.anchorMin = roster.anchorMax = new Vector2(0f, 1f);
            roster.pivot = new Vector2(0f, 1f);
            roster.anchoredPosition = new Vector2(36f, -36f);
            roster.localScale = Vector3.one;
            VerticalLayoutGroup layout = roster.GetComponent<VerticalLayoutGroup>();
            if (layout == null) layout = roster.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            string[] cardNames = { "Teammate_2", "Teammate_3", "Teammate_4" };
            var widgets = new TeammateHUDWidget[cardNames.Length];
            for (int i = 0; i < cardNames.Length; i++)
            {
                Transform cardTransform = roster.Find(cardNames[i]);
                if (cardTransform == null) throw new InvalidOperationException($"Roster card '{cardNames[i]}' is missing.");
                RectTransform card = cardTransform as RectTransform;
                card.anchorMin = card.anchorMax = new Vector2(0f, 1f);
                card.pivot = new Vector2(0f, 1f);
                card.anchoredPosition = Vector2.zero;
                card.sizeDelta = new Vector2(260f, 72f);
                card.localScale = Vector3.one;

                Image frame = FindNamed(card, "Avatar_Frame")?.GetComponent<Image>() ?? GetOrCreateImage(card, "PortraitFrame");
                Image avatar = FindNamed(card, "Avatar_Icon")?.GetComponent<Image>() ?? GetOrCreateImage(card, "AvatarIcon");
                Image status = FindNamed(card, "HealthRing_Radial")?.GetComponent<Image>() ?? GetOrCreateImage(card, "StatusRing");
                TextMeshProUGUI hpText = FindNamed(card, "Text_HP")?.GetComponent<TextMeshProUGUI>() ?? GetOrCreateText(card, "HealthText", font);
                TextMeshProUGUI nameText = FindNamed(card, "Text_Name")?.GetComponent<TextMeshProUGUI>() ?? GetOrCreateText(card, "NameText", font);
                GameObject downedOverlay = FindNamed(card, "Downed_Overlay")?.gameObject;
                TextMeshProUGUI timerText = FindNamed(card, "TimerText")?.GetComponent<TextMeshProUGUI>();
                RectTransform portrait = GetOrCreateRect(card, "Portrait_Group");
                portrait.SetParent(card, false);
                ConfigureAnchored(portrait, card, Vector2.zero, new Vector2(72f / 260f, 1f), new Vector2(0f, 0.5f));
                AspectRatioFitter portraitFit = portrait.GetComponent<AspectRatioFitter>();
                if (portraitFit == null) portraitFit = portrait.gameObject.AddComponent<AspectRatioFitter>();
                portraitFit.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
                portraitFit.aspectRatio = 1f;

                frame.gameObject.name = "PortraitFrame";
                frame.transform.SetParent(portrait, false);
                frame.sprite = sprites[0];
                frame.type = Image.Type.Simple;
                frame.preserveAspect = false;
                frame.raycastTarget = false;
                Stretch(frame.rectTransform, portrait);
                avatar.gameObject.name = "AvatarIcon";
                avatar.transform.SetParent(frame.transform, false);
                avatar.preserveAspect = true;
                avatar.enabled = avatar.sprite != null;
                avatar.raycastTarget = false;
                ConfigureAnchored(avatar.rectTransform, frame.transform, new Vector2(0.14f, 0.14f), new Vector2(0.86f, 0.86f), new Vector2(0.5f, 0.5f));

                status.gameObject.name = "StatusRing";
                status.transform.SetParent(portrait, false);
                status.sprite = sprites[1];
                status.type = Image.Type.Simple;
                status.preserveAspect = false;
                status.color = new Color(46f / 255f, 204f / 255f, 113f / 255f);
                status.raycastTarget = false;
                Stretch(status.rectTransform, portrait);

                Image nameplate = GetOrCreateImage(card, "Nameplate");
                nameplate.transform.SetParent(card, false);
                nameplate.sprite = sprites[2];
                nameplate.type = Image.Type.Simple;
                nameplate.preserveAspect = false;
                nameplate.raycastTarget = false;
                ConfigureAnchored(nameplate.rectTransform, card, new Vector2(0.30f, 0.30f), Vector2.one, new Vector2(0.5f, 0.5f));
                nameplate.transform.SetAsFirstSibling();

                Image healthBg = GetOrCreateImage(card, "HealthBar_Background");
                healthBg.transform.SetParent(card, false);
                healthBg.sprite = sprites[3];
                healthBg.type = Image.Type.Simple;
                healthBg.preserveAspect = false;
                healthBg.raycastTarget = false;
                ConfigureAnchored(healthBg.rectTransform, card, new Vector2(0.34f, 0.08f), new Vector2(0.97f, 0.34f), new Vector2(0.5f, 0.5f));
                healthBg.transform.SetAsLastSibling();

                Image healthFill = FindNamed(card, "HealthBar_Fill")?.GetComponent<Image>() ?? GetOrCreateImage(card, "HealthBar_Fill");
                healthFill.transform.SetParent(healthBg.transform, false);
                healthFill.sprite = sprites[4];
                healthFill.type = Image.Type.Filled;
                healthFill.fillMethod = Image.FillMethod.Horizontal;
                healthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                healthFill.fillAmount = 1f;
                healthFill.preserveAspect = false;
                healthFill.raycastTarget = false;
                Stretch(healthFill.rectTransform, healthBg.transform);
                healthFill.transform.SetAsLastSibling();

                nameText.transform.SetParent(card, false);
                nameText.gameObject.name = "NameText";
                ConfigureAnchored(nameText.rectTransform, card, new Vector2(0.34f, 0.42f), new Vector2(0.96f, 0.90f), new Vector2(0.5f, 0.5f));
                ConfigureText(nameText, font, 20f, FontStyles.Bold, Color.white, TextAlignmentOptions.Left);
                nameText.margin = Vector4.zero;
                if (string.IsNullOrEmpty(nameText.text)) nameText.text = $"P{i + 2}";
                hpText.transform.SetParent(healthBg.transform, false);
                hpText.gameObject.name = "HealthText";
                Stretch(hpText.rectTransform, healthBg.transform);
                ConfigureText(hpText, font, 13f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
                hpText.margin = Vector4.zero;
                if (string.IsNullOrEmpty(hpText.text)) hpText.text = "100";

                if (downedOverlay != null)
                {
                    downedOverlay.transform.SetParent(card, false);
                    ConfigureAnchored(downedOverlay.GetComponent<RectTransform>(), card, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
                    downedOverlay.SetActive(false);
                    foreach (Image image in downedOverlay.GetComponentsInChildren<Image>(true)) image.raycastTarget = false;
                    foreach (TextMeshProUGUI text in downedOverlay.GetComponentsInChildren<TextMeshProUGUI>(true)) text.raycastTarget = false;
                    if (timerText != null)
                    {
                        timerText.transform.SetParent(downedOverlay.transform, false);
                        Stretch(timerText.rectTransform, downedOverlay.transform);
                        timerText.raycastTarget = false;
                    }
                }

                widgets[i] = new TeammateHUDWidget
                {
                    root = card.gameObject,
                    avatarImage = avatar,
                    healthRingRadial = status,
                    healthBarFill = healthFill,
                    healthText = hpText,
                    nameText = nameText,
                    downedOverlay = downedOverlay,
                    downedTimerText = timerText
                };
            }

            SerializedObject so = new SerializedObject(playerHud);
            so.FindProperty("_teamRosterRoot").objectReferenceValue = roster;
            SerializedProperty array = so.FindProperty("_teammateWidgets");
            array.arraySize = widgets.Length;
            for (int i = 0; i < widgets.Length; i++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("root").objectReferenceValue = widgets[i].root;
                element.FindPropertyRelative("avatarImage").objectReferenceValue = widgets[i].avatarImage;
                element.FindPropertyRelative("healthRingRadial").objectReferenceValue = widgets[i].healthRingRadial;
                element.FindPropertyRelative("healthBarFill").objectReferenceValue = widgets[i].healthBarFill;
                element.FindPropertyRelative("healthText").objectReferenceValue = widgets[i].healthText;
                element.FindPropertyRelative("nameText").objectReferenceValue = widgets[i].nameText;
                element.FindPropertyRelative("downedOverlay").objectReferenceValue = widgets[i].downedOverlay;
                element.FindPropertyRelative("downedTimerText").objectReferenceValue = widgets[i].downedTimerText;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ValidateTeamCard(TeammateHUDWidget widget)
        {
            if (widget == null || widget.root == null || widget.avatarImage == null || widget.healthRingRadial == null || widget.healthBarFill == null || widget.healthText == null || widget.nameText == null || widget.downedOverlay == null)
                throw new InvalidOperationException("A teammate card has a missing PlayerHUD widget reference.");
            RectTransform card = widget.root.GetComponent<RectTransform>();
            RectTransform portrait = card.Find("Portrait_Group") as RectTransform;
            RectTransform frame = portrait.Find("PortraitFrame") as RectTransform;
            RectTransform nameplate = card.Find("Nameplate") as RectTransform;
            RectTransform healthBg = card.Find("HealthBar_Background") as RectTransform;
            ValidateAndLogNormalizedChildren(portrait, frame, widget.healthRingRadial.rectTransform);
            ValidateAndLogNormalizedChildren(frame, widget.avatarImage.rectTransform);
            ValidateAndLogNormalizedChildren(card, nameplate, healthBg);
            ValidateAndLogNormalizedChildren(healthBg, widget.healthBarFill.rectTransform, widget.healthText.rectTransform);
            ValidateAndLogNormalizedChildren(card, widget.nameText.rectTransform);
        }

        private static void LogSpriteAsset(string label, Sprite sprite)
        {
            if (sprite == null) return;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string guid, out long localId);
            Debug.Log($"{label}: {sprite.name}, rect={sprite.rect}, texture={sprite.texture.width}x{sprite.texture.height}, guid={guid}, fileID={localId}.");
        }

        private static Transform FindNamed(Transform root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(transform => transform.name == name);
        }

        private static RectTransform RequireRect(Transform root, string name)
        {
            Transform found = FindNamed(root, name);
            if (found == null) throw new InvalidOperationException($"Required HUD object '{name}' was not found.");
            RectTransform rect = found.GetComponent<RectTransform>();
            if (rect == null) throw new InvalidOperationException($"HUD object '{name}' has no RectTransform.");
            return rect;
        }

        private static RectTransform GetOrCreateRect(Transform root, string name)
        {
            Transform found = FindNamed(root, name);
            if (found != null && found.GetComponent<RectTransform>() != null) return found.GetComponent<RectTransform>();
            GameObject go = new GameObject(name, typeof(RectTransform));
            return go.GetComponent<RectTransform>();
        }

        private static Image GetOrCreateImage(Transform parent, string name)
        {
            Transform found = FindNamed(parent, name);
            if (found != null)
            {
                Image existing = found.GetComponent<Image>();
                if (existing != null) return existing;
            }
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            return go.GetComponent<Image>();
        }

        private static Image RequireImage(Transform existing, string newName)
        {
            Transform target = existing;
            if (target == null)
            {
                GameObject go = new GameObject(newName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                target = go.transform;
            }
            target.name = newName;
            Image image = target.GetComponent<Image>();
            if (image == null) image = target.gameObject.AddComponent<Image>();
            return image;
        }

        private static TextMeshProUGUI GetOrCreateText(Transform parent, string name, TMP_FontAsset font)
        {
            Transform found = FindNamed(parent, name);
            if (found != null)
            {
                TextMeshProUGUI existing = found.GetComponent<TextMeshProUGUI>();
                if (existing != null) return existing;
            }
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            return text;
        }

        private static TextMeshProUGUI RequireText(Transform existing, string name, TMP_FontAsset font)
        {
            if (existing == null) throw new InvalidOperationException($"Required HUD text '{name}' was not found.");
            TextMeshProUGUI current = existing.GetComponent<TextMeshProUGUI>();
            if (current == null) throw new InvalidOperationException($"HUD object '{name}' has no TextMeshProUGUI component.");
            current.gameObject.name = name;
            if (font != null) current.font = font;
            return current;
        }

        private static (Image image, TextMeshProUGUI label) BuildWeaponSlot(Transform root, RectTransform row, string slotName, string imageName, string labelValue, Vector2 position, TMP_FontAsset font)
        {
            RectTransform slot = GetOrCreateRect(root, slotName);
            slot.SetParent(row, false);
            slot.anchorMin = slot.anchorMax = new Vector2(0f, 0.5f);
            slot.pivot = new Vector2(0.5f, 0.5f);
            slot.anchoredPosition = position;
            slot.sizeDelta = new Vector2(96f, 44f);
            slot.localScale = Vector3.one;

            Image bg = slot.GetComponentInChildren<Image>(true);
            if (bg == null) bg = GetOrCreateImage(slot, imageName);
            bg.gameObject.name = imageName;
            Stretch((RectTransform)bg.transform, slot);
            bg.raycastTarget = false;
            bg.preserveAspect = true;
            bg.useSpriteMesh = true;

            TextMeshProUGUI label = GetOrCreateText(slot, "SlotLabel", font);
            Stretch(label.rectTransform, slot);
            label.text = labelValue;
            ConfigureText(label, font, 24f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            label.margin = Vector4.zero;
            return (bg, label);
        }

        private static void ConfigureHub(RectTransform rect, Vector2 size, Vector2 position, Vector2 anchor, Vector2 pivot)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one;
        }

        private static void ConfigureCorner(Transform parent, string objectName, Vector2 anchor, Vector2 pivot, Vector2 position)
        {
            if (parent == null) return;
            Transform child = FindNamed(parent.root, objectName);
            if (child == null) return;
            RectTransform rect = child.GetComponent<RectTransform>();
            if (rect == null) return;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.localScale = Vector3.one;
        }

        private static void ConfigureCorner(Transform parent, Transform child, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 offsetMin, Vector2 offsetMax)
        {
            RectTransform rect = child.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            rect.localScale = Vector3.one;
        }

        private static void ConfigureAnchored(RectTransform rect, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = Vector2.zero;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;
            rect.localScale = Vector3.one;
        }

        private static void ConfigureAnchored(RectTransform rect, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one;
        }

        private static void ConfigureRect(RectTransform rect, Transform parent, Vector2 position, Vector2 size)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one;
        }

        private static void Stretch(RectTransform rect, Transform parent)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.localScale = Vector3.one;
        }

        private static void ConfigureText(TextMeshProUGUI text, TMP_FontAsset font, float size, FontStyles style, Color color, TextAlignmentOptions alignment)
        {
            if (font != null) text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }

        private static void ValidateAndLogNormalizedChildren(RectTransform parent, params RectTransform[] children)
        {
            foreach (RectTransform child in children)
            {
                if (child == null) continue;
                bool normalized = child.anchorMin.x >= 0f && child.anchorMin.y >= 0f && child.anchorMax.x <= 1f && child.anchorMax.y <= 1f;
                if (!normalized)
                    throw new InvalidOperationException($"HUD child {child.name} has anchors outside [0,1]: {child.anchorMin}..{child.anchorMax}");
                if (child.parent != parent)
                    throw new InvalidOperationException($"HUD child {child.name} is not a direct child of {parent.name}.");
                if (child.offsetMin != Vector2.zero || child.offsetMax != Vector2.zero || child.anchoredPosition != Vector2.zero || child.localScale != Vector3.one)
                    throw new InvalidOperationException($"HUD child {child.name} has non-zero offsets, anchored position, or scale.");
                Debug.Log($"PlayerHUD rect check: {parent.name}/{child.name} rect={child.rect.size}, anchors={child.anchorMin}..{child.anchorMax}, position={child.anchoredPosition}, offsets={child.offsetMin}/{child.offsetMax}.");
            }
        }

        private static void SetObject(UnityEngine.Object target, string propertyName, UnityEngine.Object value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null) throw new InvalidOperationException($"Missing serialized field '{propertyName}' on {target.GetType().Name}.");
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(UnityEngine.Object target, string propertyName, float value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null) throw new InvalidOperationException($"Missing serialized field '{propertyName}' on {target.GetType().Name}.");
            property.floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetInt(UnityEngine.Object target, string propertyName, int value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(propertyName);
            if (property == null) throw new InvalidOperationException($"Missing serialized field '{propertyName}' on {target.GetType().Name}.");
            property.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
