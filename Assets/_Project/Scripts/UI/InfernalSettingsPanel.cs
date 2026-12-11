using System;
using Hellfire.Player;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Hellfire.UI.InfernalTheme;

namespace Hellfire.UI
{
    internal static class InfernalSettingsPanel
    {
        public static GameObject Create(Transform parent, Action back)
        {
            var bg = Surface(parent, "PauseSettingsPanel", Color.clear);
            bg.rectTransform.anchorMin = Vector2.zero;
            bg.rectTransform.anchorMax = Vector2.one;
            bg.rectTransform.offsetMin = bg.rectTransform.offsetMax = Vector2.zero;
            var root = bg.transform;
            Label(root, "SettingsTitle", "Settings", 0, 0, 800, 65, 52);
            AddSlider(root, "Fov", "Field of View", GameSettings.MinFOV, GameSettings.MaxFOV,
                GameSettings.FieldOfView, GameSettings.SetFOV, value => $"{Mathf.RoundToInt(value)}°");
            AddSlider(root, "Sensitivity", "Mouse Sensitivity", .1f, 10f,
                GameSettings.MouseSensitivity, GameSettings.SetMouseSensitivity, value => value.ToString("F1"));
            AddSlider(root, "Volume", "Master Volume", 0f, 1f, GameSettings.MasterVolume,
                GameSettings.SetMasterVolume, value => $"{Mathf.RoundToInt(value * 100)}%");
            if (GameSettings.CanSwitchGraphicsProfile)
            {
                var graphics = ActionButton(root, "GraphicsProfileButton", GraphicsCaption, 0, 0, 436, 49);
                var value = graphics.GetComponentInChildren<TMP_Text>();
                value.name = "GraphicsProfileValue";
                graphics.onClick.AddListener(() =>
                {
                    GameSettings.SetPerformanceProfile(!GameSettings.UsesPerformanceProfile);
                    value.text = GraphicsCaption;
                });
            }

            var effects = ActionButton(root, "EnvironmentVfxButton", VfxCaption, 0, 0, 436, 49);
            var effectValue = effects.GetComponentInChildren<TMP_Text>();
            effectValue.name = "EnvironmentVfxValue";
            effects.onClick.AddListener(() =>
            {
                GameSettings.SetEnvironmentVfx((EnvironmentVfxQuality)(((int)GameSettings.EnvironmentVfx + 1) % 3));
                effectValue.text = VfxCaption;
            });

            AddScreenShake(root);
            ActionButton(root, "SettingsBackBtn", "Back", 0, 0, 260, 58)
                .onClick.AddListener(() => back());
            Controls(root);
            InfernalLayouts.Settings(root);
            return bg.gameObject;
        }

        public static string GraphicsCaption => GameSettings.UsesPerformanceProfile ? "Graphics: Performance" : "Graphics: Standard";
        public static string VfxCaption => $"Environment Effects: {GameSettings.EnvironmentVfx}";

        private static void AddScreenShake(Transform root)
        {
            var image = Surface(root, "ScreenShakeToggle", Color.white);
            image.raycastTarget = true;
            var toggle = image.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = image;
            var box = Surface(image.transform, "Checkbox", Color.white);
            Paint(box.transform, "Panel", Color.white);
            box.pixelsPerUnitMultiplier = 5f;
            toggle.graphic = Ornament(box.transform, "Sigil", new Vector2(.5f, .5f), 0, 0, 25, 25);
            var label = Label(image.transform, "Label", "Reduce Screen Shake", 0, 0, 295, 42, 22);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            var state = Label(image.transform, "ShakeStateText", "", 0, 0, 58, 42, 22);
            toggle.SetIsOnWithoutNotify(GameSettings.ReduceScreenShake);
            state.text = toggle.isOn ? "On" : "Off";
            toggle.onValueChanged.AddListener(on =>
            {
                GameSettings.SetReduceScreenShake(on);
                state.text = on ? "On" : "Off";
                state.color = on ? Gold : Bone;
            });
        }

        private static void AddSlider(Transform root, string id, string caption, float min, float max,
            float current, Action<float> apply, Func<float, string> format)
        {
            Label(root, id + "Label", caption, 0, 0, 340, 36, 23);
            var value = Label(root, id + "Value", format(current), 0, 0, 88, 36, 23);
            var control = new GameObject(id + "Slider", typeof(RectTransform), typeof(Slider)).GetComponent<Slider>();
            control.transform.SetParent(root, false);
            var background = Surface(control.transform, "Background", DarkPanel);
            Stretch(background.rectTransform, new Vector2(0, 5), new Vector2(0, -5));
            var fill = Surface(control.transform, "Fill", Gold);
            Stretch(fill.rectTransform, new Vector2(3, 8), new Vector2(-3, -8));
            var handleArea = new GameObject("Handle Area", typeof(RectTransform)).GetComponent<RectTransform>();
            handleArea.SetParent(control.transform, false);
            Stretch(handleArea, new Vector2(13, 0), new Vector2(-13, 0));
            var handle = Surface(handleArea, "Handle", Bone);
            handle.rectTransform.sizeDelta = new Vector2(28, 27);
            handle.raycastTarget = true;
            control.fillRect = fill.rectTransform;
            control.handleRect = handle.rectTransform;
            control.targetGraphic = handle;
            control.minValue = min;
            control.maxValue = max;
            control.SetValueWithoutNotify(current);
            control.onValueChanged.AddListener(next =>
            {
                apply(next);
                value.text = format(next);
            });
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = min;
            rect.offsetMax = max;
        }
    }
}
