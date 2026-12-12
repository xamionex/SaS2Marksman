using System;
using Cartographer.TextureSheet;
using Common;
using HarmonyLib;
using Menumancer.UIFormat;
using ProjectMage.character;
using ProjectMage.player;

namespace SaS2Marksman;

[HarmonyPatch]
internal static class DoorMarkers
{
    // Arrow sprite
    private static readonly Rectangle ArrowSrcRect = new(128, 512, 64, 64);
    private static readonly Vector2 ArrowOrigin = new(32f, 32f);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(PlayerMgr), "Draw")]
    public static void DrawDoorMarkers()
    {
        if (!Plugin.DoorMarkersEnabled.Value) return;

        var style = Plugin.DoorMarkersStyle.Value ?? "Icon";
        if (string.Equals(style, "Disabled", StringComparison.OrdinalIgnoreCase)) return;

        var useArrow = string.Equals(style, "Arrow", StringComparison.OrdinalIgnoreCase);
        var menuOpen = Plugin.IsAnyMenuOpen();

        var mainPlayer = GetMainPlayer();
        var mainChar = CharMgr.character[mainPlayer.charIdx];

        var viewport = FrameworkImpl.GraphicsDevice.Viewport;
        var screenSize = new Vector2(viewport.Width, viewport.Height);
        var screenHalf = screenSize * 0.5f;

        foreach (var character in CharMgr.character)
        {
            if (!character.exists || character.monsterIdx < 0) continue;

            var monsterDef = character.GetMonsterDef();
            // type == 3 identifies locked doors in the game data
            if (monsterDef is not { type: 3 }) continue;

            var mageKillReq = monsterDef.monsterField[0].iData;
            if (mageKillReq <= 0) continue;

            // Skip already-opened doors
            if (character.anim.animName == "activated") continue;

            var tex = character.GetTexture();
            if (tex == null || !tex.IsLoaded()) continue;

            var diff = character.loc - mainChar.loc;
            var dist = diff.Length();

            // Only draw when the door is off-screen
            if (dist <= screenHalf.Length()) continue;

            // Distance-based alpha
            var relDist = dist / screenHalf.Length();
            var alpha = Math.Min(1f, relDist * 0.15f);

            // Unlocked when the player has enough named mage kills to open it,
            // matching the game's own check in CharBuff.MakeHazeBurnParticles.
            var unlocked = mageKillReq <= GetNamedMageKills();
            var cfg = unlocked
                ? menuOpen
                    ? Plugin.DoorMarkersUnlockedColorInInventoryParsed
                    : Plugin.DoorMarkersUnlockedColorOutsideParsed
                : menuOpen
                    ? Plugin.DoorMarkersLockedColorInInventoryParsed
                    : Plugin.DoorMarkersLockedColorOutsideParsed;
            var col = new Color(
                cfg.R / 255f,
                cfg.G / 255f,
                cfg.B / 255f,
                cfg.A / 255f * alpha);

            if (useArrow)
            {
                DrawArrow(diff, dist, screenSize, screenHalf, col);
            }
            else
            {
                DrawIcon(character, tex, diff, dist, screenHalf, col);
            }
        }
    }

    // Icon Style
    private static void DrawIcon(Character character, XTexture tex,
        Vector2 diff, float dist, Vector2 screenHalf, Color color)
    {
        var spriteRect = tex.GetSpriteRect(0);
        var spriteSize = new Vector2(spriteRect.Width, spriteRect.Height);
        var dir = diff / dist;

        var edgePos = GetScreenEdge(screenHalf * 2f, dir);
        var sign = new Vector2(Math.Sign(dir.X), Math.Sign(dir.Y));
        var scale = GetIconScale(tex);

        edgePos -= sign * spriteSize * scale * 0.5f;

        SpriteTools.sprite.Draw(tex.texture, edgePos, null, color, 0f, spriteSize * 0.5f, scale, 0, 0f);
    }

    private static float GetIconScale(XTexture tex)
    {
        var baseSize = 64f * Plugin.DoorMarkersSize.Value;
        var ratio = ScrollManager.screenSize / new Vector2(1920f, 1080f)
                    * new Vector2(baseSize, baseSize)
                    / new Vector2(tex.texture.Width, tex.texture.Height);
        return Math.Min(ratio.X, ratio.Y);
    }

    private static Vector2 GetScreenEdge(Vector2 screenSize, Vector2 dir)
    {
        var half = screenSize * 0.5f;
        var norm = dir / Math.Max(Math.Abs(dir.X), Math.Abs(dir.Y));
        return half + norm * half;
    }

    // Arrow Style
    private static void DrawArrow(Vector2 diff, float dist,
        Vector2 screenSize, Vector2 screenHalf, Color color)
    {
        var dir = diff / dist;
        var edge = ClampToEdge(dir, screenSize, screenHalf);
        var angle = (float)Math.Atan2(dir.Y, dir.X);

        var markerScale = (float)(screenSize.Y / 1080.0 * 0.75 * Plugin.DoorMarkersSize.Value);

        SpriteTools.sprite.Draw(UIRender.interfaceTex, edge,
            ArrowSrcRect, color,
            angle, ArrowOrigin, markerScale, SpriteEffects.None, 0f);
    }

    private static Vector2 ClampToEdge(Vector2 dir, Vector2 screenSize, Vector2 screenHalf)
    {
        var margin = (float)(Plugin.DoorMarkersMargin.Value * (screenSize.Y / 1080.0));
        var halfW = screenHalf.X - margin;
        var halfH = screenHalf.Y - margin;

        var v = dir * 9999f;

        if (v.X > halfW) v *= halfW / v.X;
        if (v.X < -halfW) v *= -halfW / v.X;
        if (v.Y > halfH) v *= halfH / v.Y;
        if (v.Y < -halfH) v *= -halfH / v.Y;

        return screenHalf + v;
    }

    [HarmonyReversePatch]
    [HarmonyPatch(typeof(PlayerMgr), "GetMainPlayer")]
    private static Player GetMainPlayer()
    {
        throw new NotImplementedException("Replaced by PlayerMgr.GetMainPlayer()");
    }

    [HarmonyReversePatch]
    [HarmonyPatch(typeof(PlayerMgr), "GetNamedMageKills")]
    [HarmonyPatch([])]
    private static int GetNamedMageKills()
    {
        throw new NotImplementedException("Replaced by PlayerMgr.GetNamedMageKills()");
    }
}
