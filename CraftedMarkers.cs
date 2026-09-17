using System;
using System.Linq;
using Common;
using HarmonyLib;
using Menumancer.UIFormat;
using ProjectMage.player;

namespace SaS2Marksman;

[HarmonyPatch]
internal static class CraftedMarkers
{
    private const int VisibleRows = 4;

    [HarmonyPostfix]
    [HarmonyPatch(typeof(UIComponent), "Draw")]
    public static void DrawIcons(
        // ReSharper disable once InconsistentNaming
        UIComponent __instance,
        Texture2D interfaceTex,
        Vector2 loc,
        float scale,
        float alpha)
    {
        if (!Plugin.CraftedMarkersEnabled.Value) return;
        if (Plugin.CraftedMarkersHideInMenus.Value && Plugin.IsAnyMenuOpen()) return;

        // Only run on the BuySell screen (screen index 12) and component type 14 (item grid)
        var levelBuySell = __instance.screen.player.menu.GetLevelByScreen(12);
        if (__instance.screen.level != levelBuySell || __instance.type != 14) return;

        var data = ComponentData.Get(__instance, scale);
        var startY = data.GetStartY();

        var topLeft = string.Equals(
            Plugin.CraftedMarkersPosition.Value, "TopLeft", StringComparison.OrdinalIgnoreCase);

        for (var col = 0; col < data.Cols; col++)
        {
            for (var row = startY; row < startY + VisibleRows; row++)
            {
                var itemIndex = row * data.Cols + col;
                if (itemIndex >= levelBuySell.lootItem.Count) continue;

                var lootIdx = levelBuySell.lootItem[itemIndex];
                FindItemState(__instance.screen.player, lootIdx,
                    out var stockpile, out var inventory);

                if (!stockpile && !inventory) continue;

                DrawItemIcon(interfaceTex, stockpile, inventory, data, loc, col, row, topLeft);
            }
        }
    }

    private static void DrawItemIcon(
        Texture2D interfaceTex,
        bool stockpile,
        bool inventory,
        ComponentData data,
        Vector2 pos,
        int col,
        int row,
        bool topLeft)
    {
        Rectangle iconRect;
        Color color;

        if (inventory)
        {
            iconRect = UIRender.GetIconRect(14);
            color = Color.Lime;
        }
        else if (stockpile)
        {
            iconRect = UIRender.GetIconRect(62);
            color = Color.Cyan;
        }
        else return;

        // Offset within the cell: BottomRight = (0.7, 0.7), TopLeft = (0.05, 0.05)
        var cellOffsetX = topLeft ? 0.05f : 0.70f;
        var cellOffsetY = topLeft ? 0.05f : 0.70f;

        var x = data.Width * (col + cellOffsetX);
        var y = data.Height * (row + cellOffsetY) - data.Scroll;

        var scaleX = data.Width / iconRect.Width;
        var scaleY = data.Height / iconRect.Height;
        var iconScale = Math.Min(scaleX, scaleY) * 0.25f;

        pos += new Vector2(data.X + x, data.Y + y);

        SpriteTools.sprite.Draw(interfaceTex, pos, iconRect, color, 0f, Vector2.Zero, iconScale, 0, 1f);
    }

    // Item state query

    private static void FindItemState(Player player, int lootIdx,
        out bool stockpile, out bool inventory)
    {
        stockpile = false;
        inventory = false;
        if (lootIdx < 0) return;

        foreach (var item in player.equipment.invItem.Where(item => item.lootIdx == lootIdx))
        {
            inventory |= !item.stockPiled;
            stockpile |= item.stockPiled;
        }
    }

    private struct ComponentData
    {
        public int Cols;
        public int Rows;
        public float X;
        public float Y;
        public float Width;
        public float Height;
        public float Scroll;

        public int GetStartY() => (int)(Scroll / Height + 0.25f);

        public static ComponentData Get(UIComponent c, float scale)
        {
            var cols = c.GetIntData(2);
            var rows = c.GetIntData(3);
            var scrollId = c.GetIntData(10);

            var scrollVal = 0f;
            var scrollMap = c.screen.level.componentScroll;
            scrollMap?.TryGetValue(scrollId, out scrollVal);

            var lootItems = c.screen.level.lootItem;
            if (lootItems != null)
            {
                var needed = (lootItems.Count - 1) / cols + 1;
                if (needed > rows) rows = needed;
            }

            return new ComponentData
            {
                Cols = cols,
                Rows = rows,
                X = c.GetFloatData(0) * scale,
                Y = c.GetFloatData(1) * scale,
                Width = c.GetFloatData(4) * scale,
                Height = c.GetFloatData(5) * scale,
                Scroll = scrollVal * scale
            };
        }
    }
}