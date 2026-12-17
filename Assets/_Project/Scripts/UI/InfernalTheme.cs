using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Hellfire.UI
{
    internal static class InfernalTheme
    {
        public static readonly Color Obsidian = new Color32(13, 13, 16, 255);
        public static readonly Color DarkPanel = new Color32(25, 25, 31, 255);
        public static readonly Color Bone = new Color32(232, 224, 210, 255);
        public static readonly Color Muted = new Color32(183, 173, 158, 255);
        public static readonly Color Gold = new Color32(184, 155, 96, 255);
        public static readonly Color Ember = new Color32(211, 133, 77, 255);
        public static readonly Color Blood = new Color32(140, 37, 44, 255);
        public static readonly Color DangerText = new Color32(247, 166, 153, 255);
        public static readonly Color FramedPanel = new Color32(171, 165, 157, 255);
        private const string FontPath = "Infernal/Fonts/Cinzel-";
        private static readonly Dictionary<string, Sprite> Artwork = new();
        private static TMP_FontAsset _regular, _bold, _black;
        public static TMP_FontAsset Regular => _regular ??= Resources.Load<TMP_FontAsset>(FontPath + "Regular SDF");
        public static TMP_FontAsset Bold => _bold ??= Resources.Load<TMP_FontAsset>(FontPath + "Bold SDF");
        private static TMP_FontAsset Black => _black ??= Resources.Load<TMP_FontAsset>(FontPath + "Black SDF");

        public static void Display(TMP_Text label)
        {
            ApplyFont(label, Black);
        }

        private static void ApplyFont(TMP_Text label, TMP_FontAsset font)
        {
            if (label == null || font == null) return;
            if (label.font != font)
            {
                label.font = font;
                label.fontSharedMaterial = font.material;
            }
            label.fontStyle &= ~FontStyles.Bold;
            label.fontWeight = FontWeight.Regular;
            label.raycastTarget = false;
        }

        public static Sprite Art(string file)
        {
            if (!Artwork.TryGetValue(file, out var sprite))
                Artwork.Add(file, sprite = Resources.Load<Sprite>("Infernal/" + file));
            return sprite;
        }

        public static string DisplayName(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var name = new StringBuilder(value.Length);
            foreach (char raw in value.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(raw) == UnicodeCategory.NonSpacingMark ||
                    char.IsLowSurrogate(raw)) continue;
                name.Append(SupportedNameCharacter(raw));
            }
            return name.ToString();
        }

        public static char SupportedNameCharacter(char value)
        {
            if (value == 'Đ') return 'D';
            if (value == 'đ') return 'd';
            return value >= ' ' && value <= '~' && value != '<' && value != '>' ? value : '?';
        }

        public static Transform Find(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var item in root.GetComponentsInChildren<RectTransform>(true))
                if (item.name == name) return item;
            return null;
        }

        public static void Place(Transform element, Vector2 anchor, float x, float y, float width, float height)
        {
            if (!(element is RectTransform rect)) return;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
        }

        public static void Place(Transform parent, string name, float x, float y, float width, float height) =>
            Place(Find(parent, name), new Vector2(.5f, .5f), x, y, width, height);

        public static void Paint(Transform element, string artwork, Color tint, bool sliced = true)
        {
            if (element == null || !element.TryGetComponent<Image>(out var image)) return;
            var sprite = Art(artwork);
            if (sprite == null) return;
            image.sprite = sprite;
            image.overrideSprite = null;
            image.color = tint;
            image.type = sliced && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            bool framed = artwork == "Panel" || artwork == "Button";
            image.pixelsPerUnitMultiplier = framed ? 1.55f : 1f;
            if (framed && image.GetComponent<RoundedSpriteCorners>() == null)
                image.gameObject.AddComponent<RoundedSpriteCorners>();
        }

        public static void Backdrop(Transform parent, string artwork)
        {
            var image = new GameObject("InfernalArtwork", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.transform.SetAsFirstSibling();
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            Paint(image.transform, artwork, Color.white, false);
            image.raycastTarget = false;
            if (image.sprite == null) image.color = Obsidian;
        }

        public static Image Ornament(Transform parent, string artwork, Vector2 anchor, float x, float y, float w, float h)
        {
            var image = new GameObject(artwork, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            Place(image.transform, anchor, x, y, w, h);
            image.raycastTarget = false;
            Paint(image.transform, artwork, Color.white, false);
            image.preserveAspect = true;
            if (image.sprite == null) image.enabled = false;
            return image;
        }

        public static Image Surface(Transform parent, string name, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Transform Modal(Transform parent, string name, float w, float h)
        {
            var overlay = Surface(parent, name, new Color(Obsidian.r, Obsidian.g, Obsidian.b, .89f));
            overlay.raycastTarget = true;
            overlay.rectTransform.anchorMin = Vector2.zero;
            overlay.rectTransform.anchorMax = Vector2.one;
            overlay.rectTransform.offsetMin = overlay.rectTransform.offsetMax = Vector2.zero;
            Panel(overlay.transform, w, h);
            return overlay.transform;
        }

        public static Button ActionButton(Transform parent, string name, string caption, float x, float y,
            float width, float height, bool primary = false)
        {
            var image = Surface(parent, name, Color.white);
            image.raycastTarget = true;
            Place(image.transform, new Vector2(.5f, .5f), x, y, width, height);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            Label(image.transform, "Label", caption, 0, 0, width - 28, height - 6, 23);
            Button(button, primary);
            return button;
        }

        public static void Panel(Transform parent, float w, float h, float x = 0f, float y = 0f)
        {
            if (parent == null || Art("Panel") == null) return;
            var image = new GameObject("InfernalPanel", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            bool aboveBackdrop = parent.childCount > 1 && parent.GetChild(0).name == "InfernalArtwork";
            image.transform.SetSiblingIndex(aboveBackdrop ? 1 : 0);
            Place(image.transform, new Vector2(.5f, .5f), x, y, w, h);
            image.raycastTarget = false;
            Paint(image.transform, "Panel", FramedPanel);
        }

        public static void UseBodyFont(TMP_Text label)
        {
            if (label == null) return;
            var current = label.font;
            var body = current == Black || current == Bold ||
                current == Regular && (label.fontStyle & FontStyles.Bold) == 0
                ? current : (label.fontStyle & FontStyles.Bold) != 0 ? Bold : Regular;
            ApplyFont(label, body);
        }

        public static void UseBodyFonts(Transform root)
        {
            if (root == null) return;
            foreach (var label in root.GetComponentsInChildren<TMP_Text>(true)) UseBodyFont(label);
        }

        public static void Type(TMP_Text label, float size, Color color, bool heading = false)
        {
            if (label == null) return;
            ApplyFont(label, heading ? Bold : Regular);
            label.fontSize = size;
            label.color = color;
            label.fontStyle = FontStyles.Normal;
        }

        public static void Type(Transform parent, string name, float size, Color color, bool heading = false) =>
            Type(Find(parent, name)?.GetComponent<TMP_Text>(), size, color, heading);

        public static TMP_Text Label(Transform parent, string name, string value, float x, float y, float w, float h, float size)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            label.transform.SetParent(parent, false);
            Place(label.transform, new Vector2(.5f, .5f), x, y, w, h);
            Type(label, size, Bone);
            label.alignment = TextAlignmentOptions.Center;
            label.text = value;
            label.raycastTarget = false;
            return label;
        }

        public static void Controls(Transform root)
        {
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                Type(text, text.fontSize, Bone, (text.fontStyle & FontStyles.Bold) != 0);
            foreach (var action in root.GetComponentsInChildren<Button>(true))
                Button(action);
            foreach (var input in root.GetComponentsInChildren<TMP_InputField>(true))
            {
                StyleSelectable(input, "Panel");
                input.selectionColor = new Color32(125, 77, 48, 242);
                input.customCaretColor = true;
                input.caretColor = Bone;
                Type(input.textComponent, 22, Bone);
                if (input.placeholder is TMP_Text placeholder) Type(placeholder, 22, Gold);
                if (input.textViewport != null)
                {
                    var offset = input.textViewport.offsetMin;
                    offset.x = 19;
                    input.textViewport.offsetMin = offset;
                }
            }
            foreach (var slider in root.GetComponentsInChildren<Slider>(true))
            {
                Meter(slider, Ember);
                if (slider.handleRect != null)
                    Paint(slider.handleRect, "Sigil", Color.white, false);
            }
            foreach (var toggle in root.GetComponentsInChildren<Toggle>(true))
                StyleSelectable(toggle, "Panel");
            foreach (var dropdown in root.GetComponentsInChildren<TMP_Dropdown>(true))
                StyleSelectable(dropdown, "Panel");
        }

        public static void Button(Button button, bool primary = false)
        {
            if (button == null) return;
            StyleSelectable(button, "Button", primary);
            if (button.GetComponentInChildren<TMP_Text>(true) is { } label)
            {
                Type(label, 23, Bone, true);
                label.overflowMode = TextOverflowModes.Truncate;
                label.raycastTarget = false;
            }
        }

        public static void CardButton(Button button) => StyleSelectable(button, "Panel", true);

        private static void StyleSelectable(Selectable selectable, string art, bool primary = false)
        {
            if (selectable.targetGraphic is Image graphic)
                Paint(graphic.transform, art, Color.white);

            var colors = selectable.colors;
            colors.normalColor = primary ? new Color(1f, .88f, .73f) : new Color(.74f, .71f, .67f);
            colors.highlightedColor = new Color(1f, .98f, .90f);
            colors.selectedColor = new Color(.93f, .81f, .63f);
            colors.pressedColor = new Color(.73f, .48f, .37f);
            colors.disabledColor = new Color(.48f, .46f, .44f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = .1f;
            selectable.transition = Selectable.Transition.ColorTint;
            selectable.colors = colors;
            var navigation = selectable.navigation;
            if (navigation.mode == Navigation.Mode.None)
            {
                navigation.mode = Navigation.Mode.Automatic;
                selectable.navigation = navigation;
            }
        }

        public static void Meter(Slider slider, Color color, string artwork = "Meter")
        {
            if (slider == null) return;
            Paint(Find(slider.transform, "Background"), artwork, Color.white);
            if (slider.fillRect != null && slider.fillRect.TryGetComponent<Image>(out var fill))
            {
                fill.sprite = null;
                fill.overrideSprite = null;
                fill.type = Image.Type.Simple;
                fill.color = color;
                if (slider.fillRect.parent is RectTransform fillArea && slider.handleRect == null)
                {
                    fillArea.offsetMin = new Vector2(19f, 4f);
                    fillArea.offsetMax = new Vector2(-19f, -4f);
                }
            }
        }

        public static void Focus(Selectable selectable)
        {
            if (selectable != null && selectable.isActiveAndEnabled && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(selectable.gameObject);
        }

        public static void Rule(Transform parent, float x, float y, float width)
        {
            if (parent == null) return;
            var image = new GameObject("Rule", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            Place(image.transform, new Vector2(.5f, .5f), x, y, width, 1f);
            image.color = new Color(Gold.r, Gold.g, Gold.b, .46f);
            image.raycastTarget = false;
        }

        public static void Dim(Transform element, float alpha)
        {
            if (element != null && element.TryGetComponent<Image>(out var image))
                image.color = new Color(Obsidian.r, Obsidian.g, Obsidian.b, alpha);
        }
    }
}
