// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;

namespace Devour.Enhancements;

internal enum HudOrder { Progress = 1, Navigation = 2 }

internal static class HudSorting
{
    // Override sorting only on our own roots. Native prompts can then fade,
    // move or become the last sibling without displacing the overlay.
    internal static void Attach(this HudOrder order, RectTransform root)
    {
        var parent = root.parent.gameObject.GetComponentInParent<Canvas>();
        var canvas = root.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingLayerID = parent.sortingLayerID;
        canvas.sortingOrder = parent.sortingOrder + (int)order;
    }
}
