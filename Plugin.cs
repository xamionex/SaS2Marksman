using System;
using System.Collections.Generic;
using System.Globalization;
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
    public static ConfigEntry<string> MageMarkersStyle { get; private set; } // "Icon" | "Arrow" | "Disabled"
    public static ConfigEntry<string> MageMarkersColorInInventory { get; private set; } // "R,G,B,A" RGB 0-255, A 0-1
    public static ConfigEntry<string> MageMarkersColorOutside { get; private set; } // "R,G,B,A" RGB 0-255, A 0-1
    public static ConfigEntry<float> MageMarkersSize { get; private set; }
    public static ConfigEntry<float> MageMarkersMargin { get; private set; }
    public static ConfigEntry<float> MageMarkersFadeStrength { get; private set; }

    public static Color MageMarkersColorInInventoryParsed { get; private set; } = new(200, 200, 255, 255);
    public static Color MageMarkersColorOutsideParsed { get; private set; } = new(200, 200, 255, 255);

    // Door Markers
    public static ConfigEntry<bool> DoorMarkersEnabled { get; private set; }
    public static ConfigEntry<string> DoorMarkersStyle { get; private set; } // "Icon" | "Arrow" | "Disabled"
    public static ConfigEntry<string> DoorMarkersLockedColorInInventory { get; private set; }
    public static ConfigEntry<string> DoorMarkersLockedColorOutside { get; private set; }
    public static ConfigEntry<string> DoorMarkersUnlockedColorInInventory { get; private set; }
    public static ConfigEntry<string> DoorMarkersUnlockedColorOutside { get; private set; }
    public static ConfigEntry<float> DoorMarkersSize { get; private set; }
    public static ConfigEntry<float> DoorMarkersMargin { get; private set; }

    public static Color DoorMarkersLockedColorInInventoryParsed { get; private set; } = new(255, 64, 64, 255);
    public static Color DoorMarkersLockedColorOutsideParsed { get; private set; } = new(255, 64, 64, 255);
    public static Color DoorMarkersUnlockedColorInInventoryParsed { get; private set; } = new(64, 255, 64, 255);
    public static Color DoorMarkersUnlockedColorOutsideParsed { get; private set; } = new(64, 255, 64, 255);

    // Owned Markers
    public static ConfigEntry<string> OwnedMarkersShopsStyle { get; private set; } // "Off" | "Icon" | "Number" | "Roman"
    public static ConfigEntry<string> OwnedMarkersShopsColor { get; private set; }
    public static ConfigEntry<string> OwnedMarkersCraftingStyle { get; private set; } // "Off" | "Icon" | "Number" | "Roman"
    public static ConfigEntry<string> OwnedMarkersCraftingColor { get; private set; }
    public static ConfigEntry<string> OwnedMarkersOtherStyle { get; private set; } // "Off" | "Icon" | "Number" | "Roman"
    public static ConfigEntry<string> OwnedMarkersOtherColor { get; private set; }

    public static Color OwnedMarkersShopsColorParsed { get; private set; } = new(102, 255, 102, 255);
    public static Color OwnedMarkersCraftingColorParsed { get; private set; } = new(102, 255, 255, 255);
    public static Color OwnedMarkersOtherColorParsed { get; private set; } = new(255, 255, 255, 255);

    // Numbered Ranks
    public static ConfigEntry<bool> NumberedRanksEnabled { get; private set; }
    public static ConfigEntry<bool> NumberedRanksShowZero { get; private set; }
    public static ConfigEntry<float> NumberedRanksSize { get; private set; }
    public static ConfigEntry<string> NumberedRanksStyleInInventory { get; private set; } // "Default" | "Number" | "Roman" | "Disabled"
    public static ConfigEntry<string> NumberedRanksStyleOutside { get; private set; } // "Default" | "Number" | "Roman" | "Disabled"
    public static ConfigEntry<string> NumberedRanksColorInInventory { get; private set; }
    public static ConfigEntry<string> NumberedRanksColorOutside { get; private set; }

    public static Color NumberedRanksColorInInventoryParsed { get; private set; } = new(255, 255, 255, 255);
    public static Color NumberedRanksColorOutsideParsed { get; private set; } = new(255, 255, 255, 255);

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
            "Marker style: Icon (mage head sprite), Arrow (directional arrow like player markers), or Disabled (hide).");

        // Legacy single color, bound only to adopt its stored value before removal.
        var legacyMageColor = Config.Bind(
            "Mage Markers", "Color", "200,200,255,1",
            "Renamed to Color in Inventory and Color outside of Inventory.");

        MageMarkersColorInInventory = Config.Bind(
            "Mage Markers", "Color in Inventory", legacyMageColor.Value,
            "Marker tint while a menu is open (R,G,B 0-255, A 0-1). Distance-based fade is applied on top of the alpha.");

        MageMarkersColorOutside = Config.Bind(
            "Mage Markers", "Color outside of Inventory", legacyMageColor.Value,
            "Marker tint while no menu is open (R,G,B 0-255, A 0-1). Distance-based fade is applied on top of the alpha.");

        MageMarkersSize = Config.Bind(
            "Mage Markers", "Size", 1.0f,
            "Marker size multiplier (1.0 = default 64x64 pixels).");

        MageMarkersMargin = Config.Bind(
            "Mage Markers", "Margin", 60.0f,
            "Marker Hud Distance Margin (60.0 = default).");

        MageMarkersFadeStrength = Config.Bind(
            "Mage Markers", "Fade Strength", 1.0f,
            new ConfigDescription(
                "How strongly markers fade with distance (1.0 = default, 0 = always fully visible). Higher values make them fainter.",
                new AcceptableValueRange<float>(0f, 2f)));

        // Door Markers
        DoorMarkersEnabled = Config.Bind(
            "Door Markers", "Enabled", true,
            "Show icon/arrow markers pointing to off-screen locked doors.");

        DoorMarkersStyle = Config.Bind(
            "Door Markers", "Style", "Icon",
            "Marker style: Icon (door sprite), Arrow (directional arrow like player markers), or Disabled (hide).");

        // Legacy single colors, bound only to adopt their stored values before removal.
        var legacyDoorLockedColor = Config.Bind(
            "Door Markers", "Locked Color", "255,64,64,1",
            "Renamed to Locked Color in Inventory and Locked Color outside of Inventory.");
        var legacyDoorUnlockedColor = Config.Bind(
            "Door Markers", "Unlocked Color", "64,255,64,1",
            "Renamed to Unlocked Color in Inventory and Unlocked Color outside of Inventory.");

        DoorMarkersLockedColorInInventory = Config.Bind(
            "Door Markers", "Locked Color in Inventory", legacyDoorLockedColor.Value,
            "Marker tint for locked doors while a menu is open (R,G,B 0-255, A 0-1).");

        DoorMarkersLockedColorOutside = Config.Bind(
            "Door Markers", "Locked Color outside of Inventory", legacyDoorLockedColor.Value,
            "Marker tint for locked doors while no menu is open (R,G,B 0-255, A 0-1).");

        DoorMarkersUnlockedColorInInventory = Config.Bind(
            "Door Markers", "Unlocked Color in Inventory", legacyDoorUnlockedColor.Value,
            "Marker tint for unlocked doors while a menu is open (R,G,B 0-255, A 0-1).");

        DoorMarkersUnlockedColorOutside = Config.Bind(
            "Door Markers", "Unlocked Color outside of Inventory", legacyDoorUnlockedColor.Value,
            "Marker tint for unlocked doors while no menu is open (R,G,B 0-255, A 0-1).");

        DoorMarkersSize = Config.Bind(
            "Door Markers", "Size", 1.0f,
            "Marker size multiplier (1.0 = default 64x64 pixels).");

        DoorMarkersMargin = Config.Bind(
            "Door Markers", "Margin", 60.0f,
            "Marker Hud Distance Margin (60.0 = default).");

        // Owned Markers
        // Legacy section, bound only to adopt its stored values before removal.
        var legacyCraftedEnabled = Config.Bind(
            "Crafted Markers", "Enabled", true,
            "Renamed to Owned Markers.");
        var defaultOwnedStyle = legacyCraftedEnabled.Value ? "Number" : "Off";

        OwnedMarkersShopsStyle = Config.Bind("Owned Markers", "Shops Style", defaultOwnedStyle,
            "Owned marker style in shops: Off, Icon, Number (1-10+) or Roman (I-X).");

        OwnedMarkersShopsColor = Config.Bind("Owned Markers", "Shops Color", "102,255,102,1",
            "Owned count color in shops (R,G,B 0-255, A 0-1).");

        OwnedMarkersCraftingStyle = Config.Bind("Owned Markers", "Crafting Style", defaultOwnedStyle,
            "Owned marker style in crafting: Off, Icon, Number (1-10+) or Roman (I-X).");

        OwnedMarkersCraftingColor = Config.Bind("Owned Markers", "Crafting Color", "102,255,255,1",
            "Owned count color in crafting (R,G,B 0-255, A 0-1).");

        OwnedMarkersOtherStyle = Config.Bind("Owned Markers", "Other Menus Style", "Off",
            "Owned marker style in other item grids: Off, Icon, Number (1-10+) or Roman (I-X).");

        OwnedMarkersOtherColor = Config.Bind("Owned Markers", "Other Menus Color", "255,255,255,1",
            "Owned count color in other item grids (R,G,B 0-255, A 0-1).");

        // Numbered Ranks
        NumberedRanksEnabled = Config.Bind(
            "Numbered Ranks", "Enabled", true,
            "Replace the item rank dots with a text label.");

        NumberedRanksShowZero = Config.Bind(
            "Numbered Ranks", "Show Zero", false,
            "Also label weapons, armor and ranged weapons that have no rank yet. Applies to the Number and Roman styles.");

        NumberedRanksSize = Config.Bind(
            "Numbered Ranks", "Size", 1.0f,
            "Text size multiplier for the rank label.");

        // Legacy single style, bound only to adopt its stored value before removal.
        var legacyRankStyle = Config.Bind(
            "Numbered Ranks", "Style", "Number",
            "Renamed to Style in Inventory and Style outside of Inventory.");

        NumberedRanksStyleInInventory = Config.Bind(
            "Numbered Ranks", "Style in Inventory", legacyRankStyle.Value,
            "Rank label style while a menu is open: Default (original dots), Number (1-10), Roman (I-X), or Disabled (hide).");

        NumberedRanksStyleOutside = Config.Bind(
            "Numbered Ranks", "Style outside of Inventory", legacyRankStyle.Value,
            "Rank label style while no menu is open: Default (original dots), Number (1-10), Roman (I-X), or Disabled (hide).");

        NumberedRanksColorInInventory = Config.Bind(
            "Numbered Ranks", "Color in Inventory", "255,255,255,1",
            "Rank label color while a menu is open (R,G,B 0-255, A 0-1).");

        NumberedRanksColorOutside = Config.Bind(
            "Numbered Ranks", "Color outside of Inventory", "255,255,255,1",
            "Rank label color while no menu is open (R,G,B 0-255, A 0-1).");

        DropLegacyEntry("Mage Markers", "Color", "200,200,255,1");
        DropLegacyEntry("Door Markers", "Locked Color", "255,64,64,1");
        DropLegacyEntry("Door Markers", "Unlocked Color", "64,255,64,1");
        DropLegacyEntry("Mage Markers", "Hide in Menus", true);
        DropLegacyEntry("Door Markers", "Hide in Menus", true);
        DropLegacyEntry("Numbered Ranks", "Style", "Number");
        DropLegacyEntry("Numbered Ranks", "Hide in Menus", true);
        DropLegacyEntry("Crafted Markers", "Enabled", true);
        DropLegacyEntry("Crafted Markers", "Position", "TopLeft");
        DropLegacyEntry("Crafted Markers", "Inventory Color", "0,255,0,1");
        DropLegacyEntry("Crafted Markers", "Stockpile Color", "0,255,255,1");
        DropLegacyEntry("Crafted Markers", "Hide in Menus", true);
        Config.Save();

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

    /// <summary>
    /// Binds a legacy entry so a value stored on disk is adopted, then removes it so the next save
    /// no longer writes the stale key.
    /// </summary>
    private void DropLegacyEntry<T>(string section, string key, T fallback)
    {
        var definition = new ConfigDefinition(section, key);
        if (!Config.ContainsKey(definition))
            Config.Bind(definition, fallback);
        Config.Remove(definition);
    }

    private static void UpdateColorsFromConfig()
    {
        MageMarkersColorInInventoryParsed = ParseColor(
            MageMarkersColorInInventory.Value, MageMarkersColorInInventoryParsed);
        MageMarkersColorOutsideParsed = ParseColor(
            MageMarkersColorOutside.Value, MageMarkersColorOutsideParsed);
        DoorMarkersLockedColorInInventoryParsed = ParseColor(
            DoorMarkersLockedColorInInventory.Value, DoorMarkersLockedColorInInventoryParsed);
        DoorMarkersLockedColorOutsideParsed = ParseColor(
            DoorMarkersLockedColorOutside.Value, DoorMarkersLockedColorOutsideParsed);
        DoorMarkersUnlockedColorInInventoryParsed = ParseColor(
            DoorMarkersUnlockedColorInInventory.Value, DoorMarkersUnlockedColorInInventoryParsed);
        DoorMarkersUnlockedColorOutsideParsed = ParseColor(
            DoorMarkersUnlockedColorOutside.Value, DoorMarkersUnlockedColorOutsideParsed);
        OwnedMarkersShopsColorParsed = ParseColor(
            OwnedMarkersShopsColor.Value, OwnedMarkersShopsColorParsed);
        OwnedMarkersCraftingColorParsed = ParseColor(
            OwnedMarkersCraftingColor.Value, OwnedMarkersCraftingColorParsed);
        OwnedMarkersOtherColorParsed = ParseColor(
            OwnedMarkersOtherColor.Value, OwnedMarkersOtherColorParsed);
        NumberedRanksColorInInventoryParsed = ParseColor(
            NumberedRanksColorInInventory.Value, NumberedRanksColorInInventoryParsed);
        NumberedRanksColorOutsideParsed = ParseColor(
            NumberedRanksColorOutside.Value, NumberedRanksColorOutsideParsed);
    }

    /// <summary>Parses "R,G,B,A" (R,G,B 0-255, A 0-1) into a Color. Returns <paramref name="fallback"/> on failure.</summary>
    private static Color ParseColor(string value, Color fallback)
    {
        var parts = value.Split(',');
        if (parts.Length == 4 &&
            float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) &&
            float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var g) &&
            float.TryParse(parts[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var b) &&
            float.TryParse(parts[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var a))
        {
            return new Color(r / 255f, g / 255f, b / 255f, a);
        }

        Instance?.Log.LogWarning($"[SaS2Marksman] Could not parse color '{value}', keeping previous value.");
        return fallback;
    }

    /// <summary>Returns 0 = Default, 1 = Number, 2 = Roman, 3 = Disabled for a style name.</summary>
    public static int GetRankStyleIndex(string style)
    {
        return (style ?? "Default") switch
        {
            "Number" => 1,
            "Roman" => 2,
            "Disabled" => 3,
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
            "Style",
            order += 1,
            false, ["Icon", "Arrow", "Disabled"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersColorInInventory,
            mod, "Mage Markers",
            "Color in Inventory",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersColorOutside,
            mod, "Mage Markers",
            "Color outside of Inventory",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersSize,
            mod, "Mage Markers",
            "Size",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersMargin,
            mod, "Mage Markers",
            "Margin",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(MageMarkersFadeStrength,
            mod, "Mage Markers",
            "Fade Strength",
            order += 1);

        // Door Markers
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersEnabled,
            mod, "Door Markers",
            "Enabled",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersStyle,
            mod, "Door Markers",
            "Style",
            order += 1,
            false, ["Icon", "Arrow", "Disabled"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersLockedColorInInventory,
            mod, "Door Markers",
            "Locked Color in Inventory",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersLockedColorOutside,
            mod, "Door Markers",
            "Locked Color outside of Inventory",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersUnlockedColorInInventory,
            mod, "Door Markers",
            "Unlocked Color in Inventory",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersUnlockedColorOutside,
            mod, "Door Markers",
            "Unlocked Color outside of Inventory",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersSize,
            mod, "Door Markers",
            "Size",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(DoorMarkersMargin,
            mod, "Door Markers",
            "Margin",
            order += 1);

        // Owned Markers
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(OwnedMarkersShopsStyle,
            mod, "Owned Markers",
            "Shops Style",
            order += 1,
            false,
            ["Off", "Icon", "Number", "Roman"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(OwnedMarkersShopsColor,
            mod, "Owned Markers",
            "Shops Color",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(OwnedMarkersCraftingStyle,
            mod, "Owned Markers",
            "Crafting Style",
            order += 1,
            false,
            ["Off", "Icon", "Number", "Roman"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(OwnedMarkersCraftingColor,
            mod, "Owned Markers",
            "Crafting Color",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(OwnedMarkersOtherStyle,
            mod, "Owned Markers",
            "Other Menus Style",
            order += 1,
            false,
            ["Off", "Icon", "Number", "Roman"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(OwnedMarkersOtherColor,
            mod, "Owned Markers",
            "Other Menus Color",
            order += 1);

        // Numbered Ranks
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksEnabled,
            mod, "Numbered Ranks",
            "Enabled",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksShowZero,
            mod, "Numbered Ranks",
            "Show Zero",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksSize,
            mod, "Numbered Ranks",
            "Size",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksStyleInInventory,
            mod, "Numbered Ranks",
            "Style in Inventory",
            order += 1,
            false,
            ["Default", "Number", "Roman", "Disabled"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksStyleOutside,
            mod, "Numbered Ranks",
            "Style outside of Inventory",
            order += 1,
            false,
            ["Default", "Number", "Roman", "Disabled"]);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksColorInInventory,
            mod, "Numbered Ranks",
            "Color in Inventory",
            order += 1);
        SaS2ModOptions.SaS2ModOptions.RegisterConfig(NumberedRanksColorOutside,
            mod, "Numbered Ranks",
            "Color outside of Inventory",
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