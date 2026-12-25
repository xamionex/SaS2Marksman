using System;
using Bestiary.monsters;
using Cartographer.TextureSheet;
using Common;
using HarmonyLib;
using Menumancer.UIFormat;
using ProjectMage.character;
using ProjectMage.player;
using ProjectMage.texturesheet;

namespace SaS2Marksman;

[HarmonyPatch]
internal static class MageMarkers
{
    // Arrow sprite
    private static readonly Rectangle ArrowSrcRect = new(128, 512, 64, 64);
    private static readonly Vector2 ArrowOrigin = new(32f, 32f);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayerMgr), "Draw")]
    public static void DrawMageMarkers()
    {
        if (!Plugin.MageMarkersEnabled.Value) return;

        var style = Plugin.MageMarkersStyle.Value ?? "Icon";
        if (string.Equals(style, "Disabled", StringComparison.OrdinalIgnoreCase)) return;

        var useArrow = string.Equals(style, "Arrow", StringComparison.OrdinalIgnoreCase);
        var cfg = Plugin.IsAnyMenuOpen()
            ? Plugin.MageMarkersColorInInventoryParsed
            : Plugin.MageMarkersColorOutsideParsed;
        var fadeStrength = Plugin.MageMarkersFadeStrength.Value;

        var mainPlayer = GetMainPlayer();
        if (mainPlayer.charIdx < 0) return;

        var viewport = FrameworkImpl.GraphicsDevice.Viewport;
        var screenSize = new Vector2(viewport.Width, viewport.Height);
        var screenHalf = screenSize * 0.5f;
        var mainChar = CharMgr.character[mainPlayer.charIdx];

        SpriteTools.End();
        SpriteTools.BeginAlpha();

        foreach (var character in CharMgr.character)
        {
            if (!character.exists || character.monsterIdx < 0 || character.mageIdx < 0) continue;

            var diff = character.loc - mainChar.loc;
            var diffSq = diff.LengthSquared();
            var screenSq = Vector2.Dot(screenHalf, screenHalf);

            // Only draw when the mage is off-screen
            if (diffSq <= screenSq) continue;

            var dist = (float)Math.Sqrt(diffSq);

            // Distance-based fade (alpha rises and brightness drops as the mage moves further away)
            var screenDist = (float)Math.Sqrt(screenSq);
            var distRatio = dist / screenDist - 1f;
            var alpha = Math.Min(1f, distRatio * 0.15f);
            var brightness = MathHelper.Clamp(1f - distRatio * 0.1f, 0.25f, 1f);

            // Fade strength 0 ignores the distance and higher values exaggerate it.
            // LerpPrecise returns the values unchanged at the default strength of 1.
            alpha = MathHelper.Clamp(MathHelper.LerpPrecise(1f, alpha, fadeStrength), 0f, 1f);
            brightness = MathHelper.Clamp(MathHelper.LerpPrecise(1f, brightness, fadeStrength), 0.25f, 1f);

            // Combine with configured color
            var col = new Color(
                cfg.R / 255f * brightness,
                cfg.G / 255f * brightness,
                cfg.B / 255f * brightness,
                cfg.A / 255f * alpha);

            if (useArrow)
            {
                DrawArrow(diff, dist, screenSize, screenHalf, col);
            }
            else
            {
                DrawIcon(character, diff, dist, screenHalf, col);
            }
        }

        SpriteTools.End();
        SpriteTools.BeginAlpha();
    }

    // Icon style

    private static void DrawIcon(Character character, Vector2 diff, float dist, Vector2 screenHalf, Color color)
    {
        var monsterDef = MonsterCatalog.monsterDef[character.monsterIdx];
        var tex = Textures.tex[monsterDef.texIdx];
        if (!tex.IsLoaded()) return;

        var head = FindSprite(tex, "head1") ?? FindSprite(tex, "hood1");
        if (head == null) return;

        var iconSize = GetIconSize();
        var headSize = new Vector2(head.srcRect.Width, head.srcRect.Height);
        var scale = GetIconScale(iconSize, headSize);
        var drawLoc = GetEdgeLocation(head, diff, dist, screenHalf, iconSize);

        SpriteTools.sprite.Draw(tex.texture, drawLoc, head.srcRect,
            color, 0f, headSize * 0.5f, scale, 0, 0f);
    }

    private static XSprite FindSprite(XTexture tex, string name)
    {
        return Array.Find(tex.cell, x => x.name == name);
    }

    private static Vector2 GetIconSize()
    {
        var baseSize = 64f * Plugin.MageMarkersSize.Value;
        var raw = new Vector2(baseSize, baseSize) * new Vector2(1920f, 1080f) / ScrollManager.screenSize;
        var side = Math.Min(raw.X, raw.Y);
        return new Vector2(side, side);
    }

    private static float GetIconScale(Vector2 iconSize, Vector2 spriteSize)
    {
        var ratio = iconSize / spriteSize;
        var min = Math.Min(ratio.X, ratio.Y);
        return ScrollManager.cannedDepth[0] * min;
    }

    private static Vector2 GetEdgeLocation(XSprite head, Vector2 diff, float dist, Vector2 screenHalf, Vector2 iconSize)
    {
        var dir = diff / dist;
        var abs = new Vector2(Math.Abs(dir.X), Math.Abs(dir.Y));
        dir /= Math.Max(abs.X, abs.Y);

        var edgePos = screenHalf + dir * screenHalf;
        var sign = new Vector2(Math.Sign(dir.X), Math.Sign(dir.Y)) * -0.5f;
        var headSize = new Vector2(head.srcRect.Width, head.srcRect.Height);
        var ratio = iconSize / headSize;
        var scale = ScrollManager.cannedDepth[0] * Math.Min(ratio.X, ratio.Y);

        return edgePos + abs * sign * headSize * scale;
    }

    // Arrow style (mirrors PlayerMarker.DrawCoopMarkerPrefix edge logic)

    private static void DrawArrow(Vector2 diff, float dist, Vector2 screenSize, Vector2 screenHalf, Color color)
    {
        // Normalise direction then clamp to a safe inner rectangle
        var dir = diff / dist;
        var edge = ClampToEdge(dir, screenSize, screenHalf);
        var angle = (float)Math.Atan2(dir.Y, dir.X);

        var markerScale = (float)(screenSize.Y / 1080.0 * 0.75 * Plugin.MageMarkersSize.Value);

        SpriteTools.sprite.Draw(UIRender.interfaceTex, edge,
            ArrowSrcRect, color,
            angle, ArrowOrigin, markerScale, SpriteEffects.None, 0f);
    }

    // Shared edge-clamping

    private static Vector2 ClampToEdge(Vector2 dir, Vector2 screenSize, Vector2 screenHalf)
    {
        var margin = (float)(Plugin.MageMarkersMargin.Value * (screenSize.Y / 1080.0));
        var halfW = screenHalf.X - margin;
        var halfH = screenHalf.Y - margin;

        var v = dir * 9999f; // project far out in the direction

        if (v.X > halfW) v *= halfW / v.X;
        if (v.X < -halfW) v *= -halfW / v.X;
        if (v.Y > halfH) v *= halfH / v.Y;
        if (v.Y < -halfH) v *= -halfH / v.Y;

        return screenHalf + v;
    }

    // Reverse patch
    [HarmonyReversePatch]
    [HarmonyPatch(typeof(PlayerMgr), "GetMainPlayer")]
    private static Player GetMainPlayer()
    {
        throw new NotImplementedException("Replaced by PlayerMgr.GetMainPlayer()");
    }
}