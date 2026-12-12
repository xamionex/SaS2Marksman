using System;
using System.Text;
using Common;
using HarmonyLib;
using Menumancer.hud;
using Menumancer.UIFormat;
using ProjectMage.player;
using ProjectMage.player.menu;

namespace SaS2Marksman;

[HarmonyPatch]
internal static class OwnedMarkers
{
    private const int ItemListType = 11;
    private const int CraftingListType = 14;
    private const int UpgradeListType = 17;

    private static readonly string[] Roman = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X"];
    private static readonly StringBuilder Buffer = new(4);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(UIComponent), "Draw")]
    public static void DrawOwnedCounts(
        // ReSharper disable once InconsistentNaming
        UIComponent __instance,
        Texture2D interfaceTex,
        Vector2 loc,
        float scale,
        float alpha)
    {
        try
        {
            if (__instance == null ||
                (__instance.type != ItemListType && __instance.type != CraftingListType &&
                 __instance.type != UpgradeListType) ||
                scale <= 0f || alpha <= 0f)
                return;

            var level = __instance.screen?.level;
            var player = level?.player;
            if (level == null || player?.equipment?.invItem == null || player.menu == null)
                return;

            var context = GetContext(level, player.menu);
            var style = GetStyle(context);
            if (style == null || string.Equals(style, "Off", StringComparison.OrdinalIgnoreCase))
                return;

            var color = GetColor(context);
            if (color.A == 0)
                return;

            var data = ComponentData.Get(__instance, scale);
            if (data.Cols <= 0 || data.VisibleRows <= 0 || data.Width <= 0f ||
                data.Height <= 0f || data.ColumnStride <= 0f)
                return;

            var iconSize = Math.Min(data.Width, data.Height) * 0.008f;
            if (iconSize <= 0f)
                return;

            var drawColor = new Color(color.R / 255f, color.G / 255f, color.B / 255f,
                color.A / 255f * alpha);
            var shadowColor = new Color(0f, 0f, 0f, drawColor.A / 255f * 0.85f);
            var shadowOffset = new Vector2(1.5f, 1.5f) * iconSize;

            var startRow = data.GetStartY();
            var endRow = startRow + data.VisibleRows;
            for (var row = startRow; row < endRow; row++)
            {
                for (var col = 0; col < data.Cols; col++)
                {
                    var itemIndex = row * data.Cols + col;
                    var stockpile = __instance.type != CraftingListType &&
                                    __instance.GetBooleanData(11);
                    if (!TryGetLootIdx(level, player, itemIndex, stockpile, out var lootIdx))
                        continue;

                    var owned = GetOwnedCount(player, lootIdx);
                    if (owned <= 0)
                        continue;

                    if (string.Equals(style, "Icon", StringComparison.OrdinalIgnoreCase))
                    {
                        DrawOwnedIcon(interfaceTex, player, lootIdx, data, loc, col, row, drawColor);
                        continue;
                    }

                    var center = new Vector2(
                        loc.X + data.X + data.ColumnStride * col + data.Width * 0.5f,
                        loc.Y + data.Y + data.Height * (row + 0.5f) - data.Scroll);
                    // The 128x128 icon is drawn around the cell center, so these offsets put the text in the top-left corner.
                    var position = new Vector2(
                        center.X - 56f * iconSize, center.Y - 20f * iconSize);

                    DrawCount(owned, position + shadowOffset, shadowColor, iconSize, 0, style);
                    DrawCount(owned, position, drawColor, iconSize, 0, style);
                }
            }
        }
        catch
        {
            // An owned marker must never break the menu draw.
        }
    }

    private enum MarkerContext
    {
        Crafting,
        Shops,
        Other
    }

    private static MarkerContext GetContext(LevelBase level, PlayerMenu menu)
    {
        if (level == menu.GetLevelByScreen(12))
            return MarkerContext.Crafting;
        if (level == menu.GetLevelByScreen(32))
            return MarkerContext.Shops;
        return MarkerContext.Other;
    }

    private static string GetStyle(MarkerContext context) => context switch
    {
        MarkerContext.Crafting => Plugin.OwnedMarkersCraftingStyle?.Value,
        MarkerContext.Shops => Plugin.OwnedMarkersShopsStyle?.Value,
        _ => Plugin.OwnedMarkersOtherStyle?.Value
    };

    private static Color GetColor(MarkerContext context) => context switch
    {
        MarkerContext.Crafting => Plugin.OwnedMarkersCraftingColorParsed,
        MarkerContext.Shops => Plugin.OwnedMarkersShopsColorParsed,
        _ => Plugin.OwnedMarkersOtherColorParsed
    };

    private static bool TryGetLootIdx(LevelBase level, Player player, int itemIndex, bool stockpile,
        out int lootIdx)
    {
        lootIdx = -1;

        var lootItems = level.lootItem;
        if (lootItems != null)
        {
            if (itemIndex < 0 || itemIndex >= lootItems.Count)
                return false;
            lootIdx = lootItems[itemIndex];
            return lootIdx > -1;
        }

        var invItems = stockpile ? level.stockItem : level.invItem;
        if (invItems == null || itemIndex < 0 || itemIndex >= invItems.Count)
            return false;

        var invIdx = invItems[itemIndex];
        if (invIdx < 0 || invIdx >= player.equipment.invItem.Count)
            return false;

        lootIdx = player.equipment.invItem[invIdx].lootIdx;
        return lootIdx > -1;
    }

    private static int GetOwnedCount(Player player, int lootIdx)
    {
        var total = 0;
        var items = player.equipment.invItem;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item != null && item.lootIdx == lootIdx && item.count > 0)
                total += item.count;
        }

        return total;
    }

    private static void DrawOwnedIcon(Texture2D interfaceTex, Player player, int lootIdx, ComponentData data,
        Vector2 loc, int col, int row, Color color)
    {
        if (!TryGetOwnedState(player, lootIdx, out var inventory, out var stockpile))
            return;

        Rectangle iconRect;
        if (inventory)
            iconRect = UIRender.GetIconRect(14);
        else if (stockpile)
            iconRect = UIRender.GetIconRect(62);
        else
            return;

        var position = new Vector2(
            loc.X + data.X + data.Width * (col + 0.05f),
            loc.Y + data.Y + data.Height * (row + 0.05f) - data.Scroll);
        var iconScale = Math.Min(data.Width / iconRect.Width, data.Height / iconRect.Height) * 0.25f;
        SpriteTools.sprite.Draw(interfaceTex, position, iconRect, color, 0f, Vector2.Zero, iconScale, 0, 1f);
    }

    private static bool TryGetOwnedState(Player player, int lootIdx, out bool inventory, out bool stockpile)
    {
        inventory = false;
        stockpile = false;

        var items = player.equipment.invItem;
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item == null || item.lootIdx != lootIdx || item.count <= 0)
                continue;

            if (item.stockPiled)
                stockpile = true;
            else
                inventory = true;
        }

        return inventory || stockpile;
    }

    private static void DrawCount(int count, Vector2 position, Color color, float size, int align, string style)
    {
        if (string.Equals(style, "Roman", StringComparison.OrdinalIgnoreCase) &&
            count is > 0 and <= 10)
        {
            Buffer.Clear();
            Buffer.Append(Roman[count]);
            Text.DrawText(Buffer, position, color, size, align);
            return;
        }

        Text.DrawScore(count, position, color, size, align);
    }

    private struct ComponentData
    {
        public int Cols;
        public int VisibleRows;
        public float X;
        public float Y;
        public float Width;
        public float Height;
        public float ColumnStride;
        public float Scroll;

        public int GetStartY() => (int)(Scroll / Height + 0.25f);

        public static ComponentData Get(UIComponent c, float scale)
        {
            var scrollId = c.GetIntData(10);
            var scrollVal = 0f;
            var scrollMap = c.screen.level.componentScroll;
            scrollMap?.TryGetValue(scrollId, out scrollVal);

            var width = c.GetFloatData(4) * scale;

            return new ComponentData
            {
                Cols = c.GetIntData(2),
                VisibleRows = c.GetIntData(3),
                X = c.GetFloatData(0) * scale,
                Y = c.GetFloatData(1) * scale,
                Width = width,
                Height = c.GetFloatData(5) * scale,
                ColumnStride = c.type == UpgradeListType ? c.GetFloatData(11) * scale : width,
                Scroll = scrollVal * scale
            };
        }
    }
}
