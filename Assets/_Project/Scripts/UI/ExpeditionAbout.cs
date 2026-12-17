using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Hellfire.UI
{
    internal sealed class ExpeditionAbout : MonoBehaviour
    {
        private TMP_FontAsset _namesFont;
        private TMP_FontAsset _fallback;
        private Font _nativeFont;

        internal static Transform Open(Transform parent, bool credits = false)
        {
            var focus = EventSystem.current?.currentSelectedGameObject;
            string panelName = credits ? "CampaignCredits" : "AboutPanel";
            var panel = InfernalTheme.Modal(parent, panelName, 850, 690);
            var view = panel.gameObject.AddComponent<ExpeditionAbout>();
            InfernalTheme.Label(panel, "Title", "HELLFIRE", 0, 267, 750, 68, 55);
            InfernalTheme.Label(panel, "Genre", "3D CO-OP FPS ROGUELITE", 0, 208, 750, 36, 24);
            InfernalTheme.Label(panel, "TeamHeader", "DEVELOPMENT TEAM — GROUP 09", 0, 140, 750, 35, 28);
            view.NameLine(panel, "2312704 — Tạ Nhật Nguyên", 84);
            view.NameLine(panel, "2312687 — Võ Hùng Mạnh", 42);
            view.NameLine(panel, "2312719 — Trần Ngọc Bảo Phước", 0);
            InfernalTheme.Label(panel, "SupervisorHeader", "SUPERVISOR", 0, -61, 750, 32, 24);
            view.NameLine(panel, "ThS. Thái Duy Quý", -104);
            InfernalTheme.Label(panel, "Faculty", "FACULTY OF INFORMATION TECHNOLOGY", 0, -157, 750, 36, 22);
            InfernalTheme.Label(panel, "University", "DALAT UNIVERSITY  ·  DECEMBER 2026", 0, -198, 750, 36, 23);
            var close = InfernalTheme.ActionButton(panel, "AboutBack", "BACK", 0, -270, 260, 52, true);
            close.onClick.AddListener(() =>
            {
                panel.gameObject.SetActive(false);
                Destroy(panel.gameObject);
                if (focus) EventSystem.current?.SetSelectedGameObject(focus);
            });
            InfernalTheme.Focus(close);
            return panel;
        }

        private void NameLine(Transform panel, string text, float y)
        {
            var label = InfernalTheme.Label(panel, "Name", text, 0, y, 760, 40, 27);
            if (_namesFont == null)
            {
                _namesFont = Instantiate(label.font);
                _namesFont.fallbackFontAssetTable = new List<TMP_FontAsset>(_namesFont.fallbackFontAssetTable ?? new List<TMP_FontAsset>());
            }

            foreach (char character in text)
            {
                if (_namesFont.HasCharacter(character, false, true)) continue;
                if (_fallback == null)
                {
                    _nativeFont = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Arial Unicode MS", "Noto Sans" }, 34);
                    if (_nativeFont)
                    {
                        _fallback = TMP_FontAsset.CreateFontAsset(_nativeFont);
                        _namesFont.fallbackFontAssetTable.Insert(0, _fallback);
                    }
                }
                if (!_namesFont.HasCharacter(character, true, true))
                    Debug.LogWarning($"[About] Missing glyph U+{(int)character:X4}.");
            }

            label.font = _namesFont;
        }

        private void OnDestroy()
        {
            if (_namesFont) Destroy(_namesFont);
            if (_fallback) Destroy(_fallback);
            if (_nativeFont) Destroy(_nativeFont);
        }
    }
}
