using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Hellfire.UI.InfernalTheme;

namespace Hellfire.UI
{
    internal static class InfernalLayouts
    {
        private static readonly Vector2 Centre = new(.5f, .5f);

        public static void MainMenu(Transform root)
        {
            Controls(root);
            Backdrop(root, "Menu");
            var menu = Find(root, "MainPanel");
            Dim(menu, 0f);
            const float column = -526;
            Place(menu, "TitleText", column, 230, 726, 160);
            var logo = Find(menu, "TitleText")?.GetComponent<TMP_Text>();
            if (logo != null)
            {
                logo.text = "HELLFIRE";
                Display(logo);
                logo.fontSize = 107;
                logo.color = Bone;
                logo.characterSpacing = 3;
                logo.alignment = TextAlignmentOptions.Center;
            }
            if (Find(menu, "SubTitleText") is { } subtitle) subtitle.gameObject.SetActive(false);
            Ornament(menu, "Sigil", Centre, column, 334, 56, 56);
            Rule(menu, column, 153, 368);
            var name = Label(menu, "PlayerNameLabel", "Player Name", column, 107, 452, 34, 21);
            name.color = Muted;
            name.alignment = TextAlignmentOptions.MidlineLeft;
            Place(menu, "PlayerNameInput", column, 68, 460, 48);
            Place(menu, "HostButton", column, -20, 476, 70);
            Place(menu, "JoinIpButton", column - 119, -154, 224, 54);
            Place(menu, "ScanLanButton", column + 119, -154, 224, 54);
            Rule(menu, column, -207, 460);
            Place(menu, "SettingsButton", column - 119, -252, 224, 49);
            Place(menu, "QuitButton", column + 119, -252, 224, 49);
            var host = Find(menu, "HostButton")?.GetComponent<Button>();
            Button(host, true);
            if (host != null)
            {
                var navigation = host.navigation;
                navigation.mode = Navigation.Mode.Explicit;
                navigation.selectOnDown = Find(menu, "JoinIpButton")?.GetComponent<Button>();
                navigation.selectOnUp = Find(menu, "PlayerNameInput")?.GetComponent<TMP_InputField>();
                host.navigation = navigation;
            }

            ConnectionForm(Find(root, "HostPanel"), "HostTitle", "HostRoomLabel", "HostRoomNameInput",
                "HostPortLabel", "HostPortInput", "HostStartBtn", "HostBackBtn");
            ConnectionForm(Find(root, "JoinIpPanel"), "JoinTitle", "JoinIpLabel", "JoinIpInput",
                "JoinPortLabel", "JoinPortInput", "JoinConnectBtn", "JoinIpBackBtn");

            var scan = Find(root, "LanScanPanel");
            Form(scan, "ScanTitle", 910, 644);
            Place(scan, "ScanTitle", 0, 242, 720, 80);
            Place(scan, "ScanStatus", 0, 183, 710, 37);
            Type(scan, "ScanStatus", 23, Muted);
            Place(scan, "ScanRefreshBtn", -130, -247, 232, 55);
            Place(scan, "ScanBackBtn", 130, -247, 232, 55);
            Place(root, "StatusText", 0, -391, 1180, 56);
            Type(root, "StatusText", 24, DangerText);
            if (Find(root, "StatusText") is { } status) status.SetAsLastSibling();

            Settings(Find(root, "SettingsPanel"));
            Dim(Find(root, "DisconnectModal"), .91f);
            var error = Find(root, "ModalBox");
            Place(error, Centre, 0, 0, 712, 356);
            Paint(error, "Panel", FramedPanel);
            Place(error, "DisconnectTitle", 0, 99, 600, 57);
            Title(error, "DisconnectTitle", 39, DangerText);
            Rule(error, 0, 58, 456);
            Place(error, "DisconnectReason", 0, 1, 560, 78);
            Type(error, "DisconnectReason", 24, Bone);
            Place(error, "DisconnectOkBtn", 0, -104, 220, 55);
        }

        private static void ConnectionForm(Transform panel, string title, string firstLabel, string firstInput,
            string secondLabel, string secondInput, string submit, string back)
        {
            if (panel == null) return;
            Form(panel, title, 796, 540);
            Place(panel, title, 0, 183, 620, 72);
            Place(panel, firstLabel, -173, 98, 244, 40);
            Place(panel, secondLabel, -173, 17, 244, 40);
            Type(panel, firstLabel, 23, Muted);
            Type(panel, secondLabel, 23, Muted);
            AlignLeft(panel, firstLabel);
            AlignLeft(panel, secondLabel);
            Place(panel, firstInput, 123, 98, 338, 52);
            Place(panel, secondInput, 123, 17, 338, 52);
            Place(panel, submit, 79, -125, 363, 63);
            Place(panel, back, -195, -125, 170, 54);
            Button(Find(panel, submit)?.GetComponent<Button>(), true);
            Rule(panel, 0, -49, 598);
        }

        public static void Settings(Transform panel)
        {
            if (panel == null) return;
            Form(panel, "SettingsTitle", 1072, 710);
            Place(panel, "SettingsTitle", 0, 272, 650, 80);
            Section(panel, "Graphics", -245, 188);
            Section(panel, "Controls", 245, 188);
            Section(panel, "Audio", -245, -118);
            Section(panel, "Gameplay", 245, 10);
            SettingRow(panel, "Fov", -245, 125);
            SettingRow(panel, "Sensitivity", 245, 125);
            SettingRow(panel, "Volume", -245, -171);
            Place(panel, "GraphicsProfileButton", -245, 21, 436, 49);
            Place(panel, "EnvironmentVfxButton", -245, -40, 436, 49);
            Place(panel, "GraphicsProfileValue", 0, 0, 390, 44);
            Place(panel, "EnvironmentVfxValue", 0, 0, 390, 44);
            Type(panel, "GraphicsProfileValue", 22, Bone);
            Type(panel, "EnvironmentVfxValue", 22, Bone);
            Place(panel, "ScreenShakeToggle", 245, -57, 436, 56);
            var shake = Find(panel, "ScreenShakeToggle");
            Place(shake, "Label", -48, 0, 295, 42);
            Place(shake, "Checkbox", 110, 0, 38, 38);
            Place(shake, "ShakeStateText", 165, 0, 59, 42);
            Place(panel, "SettingsBackBtn", 0, -280, 260, 58);
        }

        private static void Form(Transform panel, string title, float width, float height)
        {
            if (panel == null) return;
            Dim(panel, .70f);
            Panel(panel, width, height);
            Title(panel, title, 52, Bone);
        }

        private static void Title(Transform root, string name, float size, Color color)
        {
            var title = Find(root, name)?.GetComponent<TMP_Text>();
            Type(title, size, color, true);
            Display(title);
        }

        private static void Section(Transform root, string text, float x, float y)
        {
            var label = Label(root, text + "Heading", text, x, y, 426, 34, 25);
            Type(label, 25, Gold, true);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Rule(root, x, y - 25, 426);
        }

        private static void AlignLeft(Transform root, string name)
        {
            if (Find(root, name)?.GetComponent<TMP_Text>() is { } label)
                label.alignment = TextAlignmentOptions.MidlineLeft;
        }

        private static void SettingRow(Transform root, string id, float x, float y)
        {
            Place(root, id + "Label", x - 45, y, 342, 36);
            AlignLeft(root, id + "Label");
            Type(root, id + "Label", 23, Bone);
            Place(root, id + "Value", x + 169, y, 87, 36);
            Type(root, id + "Value", 23, Gold, true);
            Place(root, id + "Slider", x, y - 34, 425, 27);
        }

        public static void Lobby(Transform root)
        {
            Controls(root);
            var panel = Find(root, "LobbyPanel");
            Backdrop(panel, "Menu");
            Panel(panel, 1120, 688);
            Place(panel, "LobbyTitle", 0, 255, 972, 70);
            Title(panel, "LobbyTitle", 51, Bone);
            Rule(panel, 0, 197, 936);
            Section(panel, "Connection", -309, 140);
            var connectionHeading = Find(panel, "ConnectionHeading")?.GetComponent<TMP_Text>();
            if (connectionHeading != null) connectionHeading.rectTransform.sizeDelta = new Vector2(300, 34);
            Place(panel, "ConnectionHeading", -304, 140, 322, 34);
            Place(panel, "ConnectionInfo", -304, 60, 322, 86);
            if (Find(panel, "ConnectionInfo")?.GetComponent<TMP_Text>() is { } connection)
            {
                connection.alignment = TextAlignmentOptions.MidlineLeft;
                connection.overflowMode = TextOverflowModes.Ellipsis;
            }
            Place(panel, "CopyIpButton", -304, -23, 322, 54);
            Type(panel, "ConnectionInfo", 23, Bone);
            Place(panel, "PlayerCount", 231, 140, 516, 38);
            Type(panel, "PlayerCount", 25, Gold, true);
            AlignLeft(panel, "PlayerCount");
            for (int i = 1; i <= 4; i++)
            {
                var slot = Find(panel, "PlayerSlot_" + i);
                if (i == 4) { if(slot) slot.gameObject.SetActive(false); continue; }
                if (slot == null) continue;
                float y = 142 - 62 * i;
                var row = Ornament(panel, "Panel", Centre, 220, y, 538, 54);
                row.preserveAspect = false;
                Paint(row.transform, "Panel", FramedPanel);
                row.pixelsPerUnitMultiplier = 2.5f;
                row.transform.SetSiblingIndex(slot.GetSiblingIndex());
                Place(slot, Centre, 220, y, 488, 50);
                var label = slot.GetComponentInChildren<TMP_Text>(true);
                Type(label, 22, Bone);
                if (label != null)
                {
                    label.alignment = TextAlignmentOptions.MidlineLeft;
                    label.overflowMode = TextOverflowModes.Ellipsis;
                }
            }
            Rule(panel, 0, -151, 936);
            Place(panel, "StartGameButton", 288, -221, 388, 61);
            Place(panel, "ReadyButton", 288, -221, 388, 61);
            Place(panel, "LeaveButton", -315, -221, 246, 54);
            Button(Find(panel, "StartGameButton")?.GetComponent<Button>(), true);
            Button(Find(panel, "ReadyButton")?.GetComponent<Button>(), true);
            Place(panel, "WaitingHostText", 175, -284, 620, 40);
            Type(panel, "WaitingHostText", 21, Muted);
        }

        public static void Gameplay(Transform root)
        {
            Controls(root);
            var left = Find(root, "HealthPanel");
            var right = Find(root, "AmmoPanel");
            Place(left, Vector2.zero, 194, 86, 316, 112);
            Place(right, Vector2.right, -185, 86, 298, 112);
            Paint(left, "Panel", FramedPanel);
            Paint(right, "Panel", FramedPanel);
            Place(left, "HealthText", 1, 29, 257, 44);
            Type(left, "HealthText", 30, Bone, true);
            Place(left, "HealthSlider", 0, 0, 260, 15);
            Meter(Find(left, "HealthSlider")?.GetComponent<Slider>(), Blood);
            Place(right, "WeaponNameText", 0, 30, 266, 29);
            Type(right, "WeaponNameText", 21, Gold, true);
            Place(right, "AmmoText", 0, -9, 236, 62);
            Type(right, "AmmoText", 44, Bone, true);
            Place(right, "ReloadPromptText", 0, -43, 258, 24);
            Type(right, "ReloadPromptText", 17, Ember, true);
            var run = new GameObject("RunStatus", typeof(RectTransform)).transform;
            run.SetParent(root, false);
            Place(run, Vector2.one, -149, -62, 230, 51);
            Panel(run, 230, 51);
            run.SetAsFirstSibling();
            Place(Find(root, "SoulsText"), Vector2.one, -113, -62, 125, 35);
            Place(Find(root, "FloorText"), Vector2.one, -219, -62, 90, 35);
            Type(root, "SoulsText", 20, Gold, true);
            Type(root, "FloorText", 18, Bone);
            Place(Find(root, "PlayerInfoText"), Vector2.up, 169, -40, 270, 30);

            Dim(Find(root, "PauseMenuPanel"), .88f);
            var pauseBox = Find(root, "PauseBox");
            Paint(pauseBox, "Panel", FramedPanel);
            Place(pauseBox, Centre, 0, 0, 580, 463);
            Place(pauseBox, "PauseTitle", 0, 131, 484, 80);
            if (Find(pauseBox, "PauseTitle")?.GetComponent<TMP_Text>() is { } pauseTitle) pauseTitle.text = "Paused";
            Title(pauseBox, "PauseTitle", 54, Bone);
            Rule(pauseBox, 0, 76, 364);
            Place(pauseBox, "ResumeButton", 0, 16, 378, 64);
            Button(Find(pauseBox, "ResumeButton")?.GetComponent<Button>(), true);
            Place(pauseBox, "LeaveGameButton", 0, -136, 352, 54);
            Place(root, "DownedTimerText", 0, 150, 536, 52);
            Type(root, "DownedTimerText", 31, DangerText, true);
            Type(root, "BuffToastText", 26, Gold, true);
            var hit = Find(root, "Hitmarker");
            Paint(hit, "Sigil", Color.white, false);
            Place(hit, Centre, 0, 0, 34, 34);
            Outcome(root, "Victory", "Victory");
            Outcome(root, "GameOver", "Defeat");
        }

        private static void Outcome(Transform root, string prefix, string artwork)
        {
            var panel = Find(root, prefix + "OverlayPanel");
            if (panel == null) return;
            Backdrop(panel, artwork);
            Panel(panel, 1120, 506, 0, -16);
            Title(panel, prefix + "Title", 72, prefix == "Victory" ? Gold : DangerText);
            Place(panel, prefix + "Title", 0, 154, 936, 104);
            Place(panel, prefix + "StatsText", 0, 82, 800, 37);
            Type(panel, prefix + "StatsText", 23, Muted);
            Rule(panel, 0, 56, 920);
            Place(panel, prefix + "ReturnButton", 0, -183, 370, 64);
            Button(Find(panel, prefix + "ReturnButton")?.GetComponent<Button>(), true);
            Place(panel, prefix + "WaitingText", 0, -183, 720, 52);
        }
    }
}
