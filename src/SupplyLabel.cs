// SPDX-License-Identifier: AGPL-3.0-only
using Devour.LocalizationAPI;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;
using Opsive.UltimateCharacterController.UI;

namespace Devour.Enhancements;

internal sealed class SupplyLabel
{
    private Text text;
    internal void Clear()
    {
        if (text) UnityEngine.Object.Destroy(text.gameObject);
        text = null;
    }

    internal void Show(NolanBehaviour player, string value)
    {
        if (value == null) { Clear(); return; }
        var group = player.gameUI.messageMonitorCanvasGroup;
        if (!group || !group.transform.parent) { Clear(); return; }
        if (!text || text.transform.parent != group.transform.parent)
        {
            Clear();
            var rect = new GameObject("Supplies", Il2CppType.Of<RectTransform>()).GetComponent<RectTransform>();
            rect.SetParent(group.transform.parent, false);
            rect.gameObject.layer = group.gameObject.layer;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(500, 42);
            rect.anchoredPosition = new Vector2(0, -135);
            text = rect.gameObject.AddComponent<Text>();
            text.raycastTarget = false;
            text.alignment = TextAnchor.MiddleCenter;
            text.fontSize = 20;
            text.color = Color.white;
            rect.gameObject.AddComponent<UnityEngine.UI.Outline>();
        }
        var font = LocalizationApi.LanguageFont;
        if (font) text.font = font;
        else if (!text.font)
        {
            var monitor = group.GetComponent<SurvivalMessageMonitor>();
            if (monitor && monitor.m_Text) text.font = monitor.m_Text.font;
        }
        text.text = value;
    }
}
