using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Common;
using HarmonyLib;
using Menumancer.hud;
using LootHero.loot;
using Menumancer.UIFormat;
using ProjectMage.player;

namespace SaS2Marksman;

[HarmonyPatch]
internal static class NumberedRanks
{
    private static readonly string[] Roman = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X"];
    private static readonly StringBuilder RankText = new(4);

    // DrawUpgrade transpiler
    //
    // Original IL contains:
    //   ldsfld SpriteTools.sprite
    //   ...args...
    //   callvirt SpriteBatch.Draw(...)
    //
    // We replace "ldsfld SpriteTools.sprite" with a nop, insert "ldloc.0" (the rank local) just before the callvirt, then swap the callvirt for a call to DrawRank, which has the same signature plus an extra int rank.
    [HarmonyTranspiler]
    [HarmonyPatch(typeof(UIRender), "DrawUpgrade")]
    public static IEnumerable<CodeInstruction> DrawUpgradeTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var spriteField = typeof(SpriteTools).GetField("sprite", BindingFlags.Static | BindingFlags.Public);
        var drawMethod = typeof(SpriteBatch).GetMethod("Draw", BindingFlags.Instance | BindingFlags.Public, null,
        [
            typeof(Texture2D), typeof(Vector2), typeof(Rectangle?), typeof(Color), typeof(float), typeof(Vector2),
            typeof(float), typeof(SpriteEffects), typeof(float)
        ], null);
        var drawRank = typeof(NumberedRanks).GetMethod(nameof(DrawRank), BindingFlags.Static | BindingFlags.Public);
        var list = new LinkedList<CodeInstruction>(instructions);
        var sprNode = FindLast(list, i => i.opcode == OpCodes.Ldsfld && i.operand as FieldInfo == spriteField);
        var callNode = FindLast(list, i => i.opcode == OpCodes.Callvirt && i.operand as MethodInfo == drawMethod);
        if (sprNode == null || callNode == null)
        {
            // Couldn't find the expected pattern, return instructions untouched
            Plugin.Instance?.Log.LogWarning(
                "[SaS2Marksman] NumberedRanks: could not locate DrawUpgrade injection point; patch skipped.");
            return list;
        }

        // Mutate in-place so that any branch labels attached to these instructions are preserved
        // (creating a new CodeInstruction would orphan them and cause "Label #N is not marked" at IL compile time).
        sprNode.Value.opcode = OpCodes.Nop;
        sprNode.Value.operand = null;

        // Push rank local just before the Draw call, then redirect to DrawRank
        list.AddBefore(callNode, new CodeInstruction(OpCodes.Ldloc_0));
        callNode.Value.opcode = OpCodes.Call;
        callNode.Value.operand = drawRank;
        return list;
    }

    /// <summary>Scans backwards through <paramref name="instructions"/> and returns the last node matching <paramref name="predicate"/>.</summary>
    private static LinkedListNode<CodeInstruction> FindLast(
        LinkedList<CodeInstruction> instructions,
        Func<CodeInstruction, bool> predicate)
    {
        for (var node = instructions.Last; node != null; node = node.Previous)
        {
            if (predicate(node.Value)) return node;
        }

        return null;
    }

    /// Drop-in replacement for the SpriteBatch.Draw call inside UIRender.DrawUpgrade.
    /// Default delegates to the original draw. Disabled draws nothing.
    public static void DrawRank(Texture2D texture, Vector2 position, Rectangle? sourceRectangle, Color color,
        float rotation, Vector2 origin, float scale, SpriteEffects effects, float layerDepth, int rank)
    {
        var menuOpen = Plugin.IsAnyMenuOpen();
        var styleName = menuOpen
            ? Plugin.NumberedRanksStyleInInventory?.Value
            : Plugin.NumberedRanksStyleOutside?.Value;
        var style = Plugin.NumberedRanksEnabled.Value ? Plugin.GetRankStyleIndex(styleName) : 0;
        if (style == 3)
            return;

        if (style != 0 && rank is > 0 and <= 10)
        {
            // Draw text label offset slightly so it reads cleanly over the slot
            position.X -= 10f;
            position.Y += 6f;
            DrawLabel(style == 2 ? Roman[rank] : rank.ToString(), position, color.A / 255f, scale, menuOpen);
            return;
        }

        // Default: fall through to original sprite draw
        SpriteTools.sprite.Draw(texture, position, sourceRectangle, color, rotation, origin, scale, effects,
            layerDepth);
    }

    // The game draws nothing for rank 0, so the transpiled draw above never runs for it.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(UIRender), "DrawUpgrade")]
    public static void ZeroRankPostfix(Vector2 itemVec, float size, float alpha, LootDef lDef, PlayerItem playerItem)
    {
        if (Plugin.NumberedRanksEnabled?.Value != true || Plugin.NumberedRanksShowZero?.Value != true)
            return;

        // Same rank fields as the game: weapons, armor and ranged weapons are the types with ranks.
        var field = lDef.type switch
        {
            0 => 15,
            1 or 2 => 13,
            _ => -1
        };
        if (field < 0 || lDef.lootField[field].iData > 0 || playerItem is { upgrade: > 0 })
            return;

        var menuOpen = Plugin.IsAnyMenuOpen();
        var style = Plugin.GetRankStyleIndex(menuOpen
            ? Plugin.NumberedRanksStyleInInventory?.Value
            : Plugin.NumberedRanksStyleOutside?.Value);
        if (style is not (1 or 2))
            return;

        var position = itemVec + new Vector2(-1f, 1f) * size * 32f + new Vector2(-10f, 6f);
        DrawLabel("0", position, alpha, size * 0.6f, menuOpen);
    }

    private static void DrawLabel(string label, Vector2 position, float alpha, float scale, bool menuOpen)
    {
        RankText.Clear();
        RankText.Append(label);
        var configured = menuOpen
            ? Plugin.NumberedRanksColorInInventoryParsed
            : Plugin.NumberedRanksColorOutsideParsed;
        var textColor = new Color(configured.R / 255f, configured.G / 255f, configured.B / 255f,
            configured.A / 255f * alpha);
        Text.DrawText(RankText, position, textColor, scale * 1.5f * Plugin.NumberedRanksSize.Value, 0);
    }
}