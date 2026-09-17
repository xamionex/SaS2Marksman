using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Timers;
using BepInEx;
using BepInEx.NET.Common;
using BepInEx.Configuration;
using Common;
using HarmonyLib;
using ProjectMage.gamestate;
using ProjectMage.player;
using ProjectMage.player.menu;

namespace SaS2Marksman;

[BepInPlugin(PluginInfo.PluginGuid, PluginInfo.PluginName, PluginInfo.PluginVersion)]
[BepInDependency("amione.SaS2ModOptions", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BasePlugin
{
    public static Plugin Instance { get; private set; }

    // Mage Markers
    public static ConfigEntry<bool> MageMarkersEnabled { get; private set; }
    public static ConfigEntry<string> MageMarkersStyle { get; private set; } // "Icon" | "Arrow"
    public static ConfigEntry<string> MageMarkersColor { get; private set; } // "R,G,B,A" 0-255
    public static ConfigEntry<float> MageMarkersSize { get; private set; }
    public static ConfigEntry<float> MageMarkersMargin { get; private set; }

    public static Color MageMarkersColorParsed { get; private set; } = new(200, 200, 255, 255);

    // Door Markers
    public static ConfigEntry<bool> DoorMarkersEnabled { get; private set; }
    public static ConfigEntry<string> DoorMarkersStyle { get; private set; } // "Icon" | "Arrow"
    public static ConfigEntry<string> DoorMarkersLockedColor { get; private set; } // "R,G,B,A" 0-255
    public static ConfigEntry<string> DoorMarkersUnlockedColor { get; private set; } // "R,G,B,A" 0-255
    public static ConfigEntry<float> DoorMarkersSize { get; private set; }
    public static ConfigEntry<float> DoorMarkersMargin { get; private set; }

    public static Color DoorMarkersLockedColorParsed { get; private set; } = new(255, 64, 64, 255);
    public static Color DoorMarkersUnlockedColorParsed { get; private set; } = new(64, 255, 64, 255);

    // Crafted Markers
    public static ConfigEntry<bool> CraftedMarkersEnabled { get; private set; }
    public static ConfigEntry<string> CraftedMarkersPosition { get; private set; } // "TopLeft" | "BottomRight"

    // Numbered Ranks
    public static ConfigEntry<bool> NumberedRanksEnabled { get; private set; }
    public static ConfigEntry<string> NumberedRanksStyle { get; private set; } // "Default" | "Number" | "Roman"

    // Hide in Menus
    public static ConfigEntry<bool> MageMarkersHideInMenus { get; private set; }
    public static ConfigEntry<bool> DoorMarkersHideInMenus { get; private set; }
    public static ConfigEntry<bool> CraftedMarkersHideInMenus { get; private set; }
    public static ConfigEntry<bool> NumberedRanksHideInMenus { get; private set; }

    //

    private FileSystemWatcher _configWatcher;
    private Timer _debounceTimer;

    [MethodImpl(MethodImplOptions.NoOptimization | MethodImplOptions.NoInlining)]
    public override void Load()
    {
        Instance = this;

        // Mage Markers
        MageMarkersEnabled = Config.Bind(
            "Mage Markers", "Enabled", true,
            "Show icon/arrow markers pointing to off-screen mages.");

        MageMarkersStyle = Config.Bind(
            "Mage Markers", "Style", "Icon",
            "Marker style: Icon (mage head sprite) or Arrow (directional arrow like player markers).");

        MageMarkersColor = Config.Bind(
            "Mage Markers", "Color", "200,200,255,1",
            "Marker tint color (R,G,B,A in 0-255). Distance-based fade is applied on top of the alpha.");

        MageMarkersSize = Config.Bind(
            "Mage Markers", "Size", 1.0f,
            "Marker size multiplier (1.0 = default 64×64 pixels).");

        MageMarkersMargin = Config.Bind(
            "Mage Markers", "Margin", 60.0f,
            "Marker Hud Distance Margin (60.0 = default).");

        // Door Markers
        DoorMarkersEnabled = Config.Bind(
            "Door Markers", "Enabled", true,
            "Show icon/arrow markers pointing to off-screen locked doors.");

        DoorMarkersStyle = Config.Bind(
            "Door Markers", "Style", "Icon",
            "Marker style: Icon (door sprite) or Arrow (directional arrow like player markers).");

        DoorMarkersLockedColor = Config.Bind(
            "Door Markers", "Locked Color", "255,64,64,1",
            "Marker tint for locked doors (R,G,B,A in 0-255). Distance-based fade is applied on top of the alpha.");

        DoorMarkersUnlockedColor = Config.Bind(
            "Door Markers", "Unlocked Color", "64,255,64,1",
            "Marker tint for unlocked doors (R,G,B,A in 0-255). Distance-based fade is applied on top of the alpha.");

        DoorMarkersSize = Config.Bind(
            "Door Markers", "Size", 1.0f,
            "Marker size multiplier (1.0 = default 64×64 pixels).");

        DoorMarkersMargin = Config.Bind(
            "Door Markers", "Margin", 60.0f,
            "Marker Hud Distance Margin (60.0 = default).");

        // Crafted Markers
        CraftedMarkersEnabled = Config.Bind(
            "Crafted Markers", "Enabled", true,
            "Show crafted/stockpiled markers on items in the buy-sell menu.");

        CraftedMarkersPosition = Config.Bind("Crafted Markers", "Position", "BottomRight",
            "Corner of each item slot where the marker is drawn: TopLeft or BottomRight.");

        // Numbered Ranks
        NumberedRanksEnabled = Config.Bind(
            "Numbered Ranks", "Enabled", true,
            "Replace the item rank dots with a text label.");

        NumberedRanksStyle = Config.Bind(
            "Numbered Ranks", "Style", "Number",
            "Rank label style: Default (original dots), Number (1-10), or Roman (I-X).");

        // Hide in Menus
        MageMarkersHideInMenus = Config.Bind(
            "Mage Markers", "Hide in Menus", true,
            "Hide mage markers while any menu is open (including Mod Options and Dev Tools).");

        DoorMarkersHideInMenus = Config.Bind(
            "Door Markers", "Hide in Menus", true,
            "Hide door markers while any menu is open (including Mod Options and Dev Tools).");

        CraftedMarkersHideInMenus = Config.Bind(
            "Crafted Markers", "Hide in Menus", true,
            "Hide crafted/stockpiled markers while any menu is open (including Mod Options and Dev Tools).");

        NumberedRanksHideInMenus = Config.Bind(
            "Numbered Ranks", "Hide in Menus", true,
            "Hide rank labels while any menu is open (including Mod Options and Dev Tools).");

        UpdateColorsFromConfig();
        SetupFileWatcher();

        var modOptionsType = Type.GetType("SaS2ModOptions.SaS2ModOptions, amione.SaS2ModOptions");
        if (modOptionsType != null)
        {
            TryRegisterModOptions();
            Log.LogInfo("Registered configs with SaS2ModOptions.");
        }
        else
        {
            Log.LogInfo("SaS2ModOptions not present, config file only.");
        }

        new Harmony(PluginInfo.PluginGuid).PatchAll();
        Log.LogInfo($"{PluginInfo.PluginName} v{PluginInfo.PluginVersion} loaded.");
    }

    // Helpers

    private void SetupFileWatcher()
    {
        var configDir = Path.GetDirectoryName(Config.ConfigFilePath);
        var configFile = Path.GetFileName(Config.ConfigFilePath);
        if (string.IsNullOrEmpty(configDir)) return;

        _debounceTimer = new Timer(1000) { AutoReset = false };
        _debounceTimer.Elapsed += (_, _) =>
        {
            Config.Reload();
            UpdateColorsFromConfig();
        };

        _configWatcher = new FileSystemWatcher(configDir, configFile)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
            EnableRaisingEvents = true
        };
        _configWatcher.Changed += (_, _) =>
        {
            _debounceTimer?.Stop();
            _debounceTimer?.Start();
        };
    }

    private static void UpdateColorsFromConfig()
    {
        MageMarkersColorParsed = ParseColor(MageMarkersColor.Value, MageMarkersColorParsed);
        DoorMarkersLockedColorParsed = ParseColor(DoorMarkersLockedColor.Value, DoorMarkersLockedColorParsed);
        DoorMarkersUnlockedColorParsed = ParseColor(DoorMarkersUnlockedColor.Value, DoorMarkersUnlockedColorParsed);
    }

    /// <summary>Parses "R,G,B,A" (0-255 each) into a Color. Returns <paramref name="fallback"/> on failure.</summary>
    private static Color ParseColor(string value, Color fallback)
    {
        var parts = value.Split(',');
        if (parts.Length == 4 &&
            float.TryParse(parts[0].Trim(), out var r) &&
            float.TryParse(parts[1].Trim(), out var g) &&
            float.TryParse(parts[2].Trim(), out var b) &&
            float.TryParse(parts[3].Trim(), out var a))
        {
            return new Color(r / 255f, g / 255f, b / 255f, a);
        }

        Instance?.Log.LogWarning($"[SaS2Marksman] Could not parse color '{value}', keeping previous value.");
        return fallback;
    }

    /// <summary>Returns 0 = Default, 1 = Number, 2 = Roman based on the NumberedRanksStyle config.</summary>
    public static int GetRankStyleIndex()
    {
        return (NumberedRanksStyle?.Value ?? "Default") switch
        {
            "Number" => 1,
            "Roman" => 2,
            _ => 0
        };
    }

    /// <summary>
    /// Returns true when any local player has a modal menu open. Mirrors the detection used by
    /// SaS2Pauser: an active level whose screen carries uiFlag 9 (Modal). Mod Options and Dev
    /// Tools add that flag to their own screens, so they are covered too.
    /// </summary>
    private static readonly FieldInfo LevelListField = AccessTools.Field(typeof(PlayerMenu), "level");

    public static bool IsAnyMenuOpen()
    {
        if (GameState.state != 1) return false;

        var players = PlayerMgr.player;
        if (players == null || LevelListField == null) return false;

        foreach (var player in players)
        {
            if (player?.menu == null) continue;
            if (LevelListField.GetValue(player.menu) is not List<LevelBase> levelList) continue;

            foreach (var level in levelList)
            {
                if (level == null || !level.IsActive()) continue;
                if (level.screen?.uiFlag == null) continue;
                if (level.screen.uiFlag.Contains(9)) return true;
            }
        }

        return false;
    }

    // ReSharper disable RedundantAssignment
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TryRegisterModOptions()
    {
        var order = 0;
        const string mod = "Marksman";

        // Mage Markers
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersEnabled,
            mod, "Mage Markers",
            "Enabled",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersStyle,
            mod, "Mage Markers",
            "Style (Icon/Arrow)",
            order += 1,
            false, ["Icon", "Arrow"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersColor,
            mod, "Mage Markers",
            "Color (R,G,B,A)",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersSize,
            mod, "Mage Markers",
            "Size",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersMargin,
            mod, "Mage Markers",
            "Margin",
            order += 1);

        // Door Markers
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersEnabled,
            mod, "Door Markers",
            "Enabled",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersStyle,
            mod, "Door Markers",
            "Style (Icon/Arrow)",
            order += 1,
            false, ["Icon", "Arrow"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersLockedColor,
            mod, "Door Markers",
            "Locked Color (R,G,B,A)",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersUnlockedColor,
            mod, "Door Markers",
            "Unlocked Color (R,G,B,A)",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersSize,
            mod, "Door Markers",
            "Size",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersMargin,
            mod, "Door Markers",
            "Margin",
            order += 1);

        // Crafted Markers
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(CraftedMarkersEnabled,
            mod, "Crafted Markers",
            "Enabled",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(CraftedMarkersPosition,
            mod, "Crafted Markers",
            "Position (TopLeft/BottomRight)",
            order += 1,
            false,
            ["TopLeft", "BottomRight"]);

        // Numbered Ranks
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksEnabled,
            mod, "Numbered Ranks",
            "Enabled",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksStyle,
            mod, "Numbered Ranks",
            "Style (Default/Number/Roman)",
            order += 1,
            false,
            ["Default", "Number", "Roman"]);

        // Hide in Menus
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersHideInMenus,
            mod, "Mage Markers",
            "Hide in Menus",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersHideInMenus,
            mod, "Door Markers",
            "Hide in Menus",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(CraftedMarkersHideInMenus,
            mod, "Crafted Markers",
            "Hide in Menus",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksHideInMenus,
            mod, "Numbered Ranks",
            "Hide in Menus",
            order += 1);
    }
    // ReSharper restore RedundantAssignment

    public override bool Unload()
    {
        _configWatcher?.Dispose();
        _debounceTimer?.Dispose();
        return base.Unload();
    }
}