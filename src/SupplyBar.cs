// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using Devour.LocalizationAPI;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Devour.Enhancements;

// The native hand owns its icon, binding and controller glyph. The inventory
// below it is a separate, read-only view of every backpack slot.
internal sealed class SupplyBar
{
    private readonly Cell[] cells = new Cell[Supplies.MaxSlots];
    private RectTransform root;
    private static readonly SupplyInventory Waiting = new();
    private SupplyInventory shown;
    private uint revision;
    private int columns, limit, language;
    internal static float Bottom { get; private set; }

    internal void Clear()
    {
        if (root)
        {
            root.gameObject.SetActive(false);
            Object.Destroy(root.gameObject);
        }
        root = null;
        shown = null;
        Array.Clear(cells);
        Bottom = 0;
    }

    private static RectTransform Rect(Transform parent, string name, float w, float h, float x = 0, float y = 0)
    {
        var rect = new GameObject(name, Il2CppType.Of<RectTransform>()).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.gameObject.layer = parent.gameObject.layer;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    internal void Show(GameUI ui, SupplyInventory pack, int slots)
    {
        pack ??= Waiting;
        var native = ui.heldItemCanvasGroup;
        var hand = native && slots > 0 ? native.GetComponent<RectTransform>() : null;
        if (!hand || !hand.parent)
        {
            if (shown != null || root) Clear();
            return;
        }
        var bounds = hand.rect;
        var size = new Vector2(bounds.width * .5f, bounds.height * .5f);
        if (size.x <= 0 || size.y <= 0) { Clear(); return; }
        if (!root || root.parent != hand.parent || root.sizeDelta != size)
        {
            Clear();
            root = Rect(hand.parent, "Carry slots", size.x, size.y);
            HudOrder.Navigation.Attach(root);
            root.anchorMin = hand.anchorMin;
            root.anchorMax = hand.anchorMax;
            root.pivot = hand.pivot;
        }
        // The binding background extends 25 canvas units below Held Item.
        var home = hand.anchoredPosition;
        var origin = new Vector2(home.x, home.y - bounds.height - 25 - 10);
        float width = root.parent.GetComponent<RectTransform>().rect.width;
        float spacing = size.x + 12;
        int maxColumns = Math.Clamp((int)((width * .215f - origin.x + 12) / spacing), 1, Supplies.MaxSlots);
        int rows = (slots + maxColumns - 1) / maxColumns;
        int across = (slots + rows - 1) / rows;
        if (shown == pack && revision == pack.Revision && columns == across && limit == slots &&
            language == LocalizationApi.Revision && root.anchoredPosition == origin) return;

        var font = LocalizationApi.LanguageFont;
        if (!font && ui.messageMonitorCanvasGroup)
            font = ui.messageMonitorCanvasGroup.GetComponent<Opsive.UltimateCharacterController.UI.SurvivalMessageMonitor>()?.m_Text?.font;
        if (!font) return;
        root.anchoredPosition = origin;
        float height = 0;
        for (int i = 0; i < cells.Length; i++)
        {
            var item = pack[i];
            if (i >= slots)
            {
                cells[i]?.Hide();
                continue;
            }
            float x = i % across * spacing, y = i / across * (size.y + 25);
            height = Math.Max(height, y + size.y + 20 - origin.y);
            var cell = cells[i] ??= new Cell(root, i, size);
            cell.Show(ui, item, new Vector2(x, -y), font, pack == Waiting);
        }
        Bottom = height;
        columns = across;
        limit = slots;
        language = LocalizationApi.Revision;
        revision = pack.Revision;
        shown = pack;
    }

    private sealed class Cell
    {
        private readonly RectTransform root;
        private readonly Image image, detail;
        private readonly Text number, count;

        internal Cell(RectTransform parent, int slot, Vector2 size)
        {
            root = Rect(parent, "Carry slot " + (slot + 1), size.x, size.y);
            Picture("Shade", size.x, size.y).color = new Color(.02f, .014f, .01f, .56f);
            image = Picture("Item", size.x, size.y);
            detail = Picture("Mark", size.x, size.y);
            number = Caption("Key", 3 - size.x / 2, size.y / 2 - 3, 14, 12);
            number.text = ((slot + 1) % 10).ToString(CultureInfo.InvariantCulture);
            count = Caption("Quantity", 0, -size.y / 2 - 10, size.x + 9, 13);
        }

        private Image Picture(string name, float w, float h, float y = 0)
        {
            var graphic = Rect(root, name, w, h, 0, y).gameObject.AddComponent<Image>();
            graphic.raycastTarget = false;
            graphic.enabled = true;
            return graphic;
        }

        private Text Caption(string name, float x, float y, float w, int size)
        {
            var rect = Rect(root, name, w, 16, x, y);
            var label = rect.gameObject.AddComponent<Text>();
            label.raycastTarget = label.supportRichText = false;
            label.alignment = TextAnchor.MiddleCenter;
            label.resizeTextForBestFit = true;
            label.fontSize = label.resizeTextMaxSize = size;
            label.resizeTextMinSize = 8;
            var edge = rect.gameObject.AddComponent<UnityEngine.UI.Outline>();
            edge.effectColor = new Color(0, 0, 0, 1);
            edge.effectDistance = new Vector2(1, -1);
            return label;
        }

        internal void Hide() => root.gameObject.SetActive(false);

        internal void Show(GameUI ui, SupplyItem item, Vector2 offset, Font font, bool waiting)
        {
            root.gameObject.SetActive(true);
            root.anchoredPosition = offset;
            number.font = count.font = font;
            number.color = count.color = Color.white;
            image.enabled = item.Count > 0;
            if (!image.enabled)
            {
                image.sprite = detail.sprite = null;
                detail.enabled = false;
                count.text = waiting ? "…" : "";
                return;
            }
            image.sprite = Icon(ui, item, out var overlay);
            detail.sprite = overlay;
            detail.enabled = overlay;
            count.text = "×" + item.Count.ToString(CultureInfo.InvariantCulture);
        }

        private static Sprite Icon(GameUI ui, SupplyItem item, out Sprite overlay)
        {
            overlay = null;
            string name = item.Name;
            var kind = item.Kind;
            if (kind == SupplyKind.MusicBox)
                return name == "MusicBox-Armed" ? ui.heldItemMusicBoxArmedIcon : ui.heldItemMusicBoxIdleIcon;
            if (kind is SupplyKind.Head or SupplyKind.Egg or SupplyKind.Book)
            {
                var parts = name.Split('-');
                if (kind == SupplyKind.Head)
                    return parts.Length > 2 && parts[1] == "Clean"
                        ? ui.mapController.TryCast<ManorMapController>().GetHeadSprite(parts[2]) : ui.heldItemHeadDefaultIcon;
                var sprites = kind == SupplyKind.Egg ? ui.heldItemEggTypeSprites : ui.heldItemRitualBookSprites;
                if (parts.Length > 2 && int.TryParse(parts[2], out int index) && index >= 0 && index < sprites.Length &&
                    (kind == SupplyKind.Book || parts[1] == "Clean")) overlay = sprites[index];
            }
            var source = kind switch
            {
                SupplyKind.Hay => ui.heldItemHayIcon,
                SupplyKind.Gasoline => ui.heldItemGasolineIcon,
                SupplyKind.FirstAid => ui.heldItemFirstAidIcon,
                SupplyKind.Bleach => ui.heldItemAntidoteIcon,
                SupplyKind.Fuse => ui.heldItemFuseIcon,
                SupplyKind.Battery => ui.heldItemBatteryIcon,
                SupplyKind.RottenFood => ui.heldItemRottenFoodIcon,
                SupplyKind.Bone => ui.heldItemBoneIcon,
                SupplyKind.Cake => ui.heldItemCakeIcon,
                SupplyKind.Goat => ui.heldItemGoatIcon,
                SupplyKind.Rat => ui.heldItemRatIcon,
                SupplyKind.Pig => ui.heldItemPigIcon,
                SupplyKind.Spade => ui.heldItemSpadeIcon,
                SupplyKind.Coin => ui.heldItemCoinIcon,
                SupplyKind.DollHead => ui.heldItemDollIcon,
                SupplyKind.Matchbox => ui.heldItemMatchboxIcon,
                SupplyKind.Egg => name.StartsWith("Egg-Clean-", StringComparison.Ordinal)
                    ? ui.heldItemEggCleanIcon : ui.heldItemEggDirtyIcon,
                SupplyKind.Book => name.StartsWith("RitualBook-Active-", StringComparison.Ordinal)
                    ? ui.heldItemRitualBookActiveIcon : ui.heldItemRitualBookInactiveIcon,
                _ => throw new ArgumentOutOfRangeException(nameof(item))
            };
            return source.GetComponent<Image>().sprite;
        }
    }
}
