using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Hellfire.UI
{
    internal static class ExpeditionAbout
    {
        private static TMP_FontAsset _namesFont;

        internal static Transform Open(Transform parent, bool credits = false)
        {
            var focus = EventSystem.current?.currentSelectedGameObject;
            string panelName = credits ? "CampaignCredits" : "AboutPanel";
            var panel = InfernalTheme.Modal(parent, panelName, 850, 690);
            InfernalTheme.Label(panel, "Title", "HELLFIRE", 0, 267, 750, 68, 55);
            InfernalTheme.Label(panel, "Genre", "3D CO-OP FPS ROGUELITE", 0, 208, 750, 36, 24);
            InfernalTheme.Label(panel, "TeamHeader", "DEVELOPMENT TEAM — GROUP 09", 0, 140, 750, 35, 28);
            NameLine(panel, "2312704 — Tạ Nhật Nguyên", 84);
            NameLine(panel, "2312687 — Võ Hùng Mạnh", 42);
            NameLine(panel, "2312719 — Trần Ngọc Bảo Phước", 0);
            InfernalTheme.Label(panel, "SupervisorHeader", "SUPERVISOR", 0, -61, 750, 32, 24);
            NameLine(panel, "ThS. Thái Duy Quý", -104);
            InfernalTheme.Label(panel, "Faculty", "FACULTY OF INFORMATION TECHNOLOGY", 0, -157, 750, 36, 22);
            InfernalTheme.Label(panel, "University", "DALAT UNIVERSITY  ·  DECEMBER 2026", 0, -198, 750, 36, 23);
            var close = InfernalTheme.ActionButton(panel, "AboutBack", "BACK", 0, -270, 260, 52, true);
            close.onClick.AddListener(() =>
            {
                panel.gameObject.SetActive(false);
                Object.Destroy(panel.gameObject);
                if (focus) EventSystem.current?.SetSelectedGameObject(focus);
            });
            InfernalTheme.Focus(close);
            return panel;
        }

        private static void NameLine(Transform panel, string text, float y)
        {
            var label = InfernalTheme.Label(panel, "Name", text, 0, y, 760, 40, 27);
            if (!_namesFont)
            {
                var cinzel = Resources.Load<Font>("Infernal/Fonts/Cinzel-Regular");
                var fallbackSource = Resources.Load<Font>("Expedition/AboutNames");
                var fallback = fallbackSource ? TMP_FontAsset.CreateFontAsset(fallbackSource) : null;
                _namesFont = cinzel ? TMP_FontAsset.CreateFontAsset(cinzel) : fallback;
                if (_namesFont && fallback && _namesFont != fallback)
                    _namesFont.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            }

            if (_namesFont && _namesFont.material)
            {
                label.font = _namesFont;
                label.fontSharedMaterial = _namesFont.material;
                foreach (char character in text)
                    if (!_namesFont.HasCharacter(character, true, true))
                        Debug.LogWarning($"[About] Missing glyph U+{(int)character:X4}.");
            }
        }
    }
}
