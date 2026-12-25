// Raid HUD for SPT 5.0: a compass with tasks and extracts, plus health and ammo panels. Written from scratch.
// Patches nothing: it only reads the running raid.

using System;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace RaidHUD;

[BepInPlugin("local.raidhud", "Raid HUD", "1.5.0")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> Enabled, Compass, Tasks, Names, Extracts, Health, Ammo;
    internal static ConfigEntry<bool> OnCompass, OnBodies, BodyClear, Group, Nearest, Counts, NeedItems, Levels;
    internal static ConfigEntry<int> MostTasks;
    internal static ConfigEntry<float> BodyRange, OnBodyRange;
    internal static ConfigEntry<KeyboardShortcut> Key;
    internal static ConfigEntry<float> Scale, Opacity, Width, Degrees, CompassY, HealthX, HealthY, AmmoX, AmmoY, TextSize, Backing, LevelRange;

    public override void Load()
    {
        Logger = Log;
        RuntimeHelpers.RunClassConstructor(typeof(KeyboardShortcut).TypeHandle);  // lets the settings file store keys
        const string g = "1. General", c = "2. Compass", h = "3. Health", a = "4. Ammo";
        Enabled = Config.Bind(g, "Show the HUD", true, "Turns the whole HUD on or off.");
        Key = Config.Bind(g, "Show or hide key", new KeyboardShortcut(KeyCode.F10), "Press in a raid to show or hide the HUD.");
        Scale = Slide(g, "Size", 1f, 0.5f, 2f, "Size of the whole HUD.");
        TextSize = Slide(g, "Text size", 1.2f, 0.8f, 1.6f, "Size of the HUD's text.");
        Backing = Slide(g, "Background darkness", 0.65f, 0f, 1f, "How dark the boxes behind the text are.");
        Opacity = Slide(g, "Opacity", 1f, 0.2f, 1f, "How solid the HUD is.");
        Compass = Config.Bind(c, "Show the compass", true, "The bar at the top of the screen.");
        Tasks = Config.Bind(c, "Show tasks", true, "Orange markers for tasks, purple for the story.");
        Names = Config.Bind(c, "Show names", true, "Shows a marker's name when you look toward it.");
        Group = Config.Bind(c, "Group close markers", true, "Markers that would overlap share one icon. Look right at it for the name of each.");
        Nearest = Config.Bind(c, "Nearest spot only", true, "A step that can be done in several places gets one marker, at the nearest one.");
        NeedItems = Config.Bind(c, "Hide tasks without their item", true, "A place where you must leave or mark something shows only while you carry what it needs.");
        MostTasks = Config.Bind(c, "Most tasks shown", 6, new ConfigDescription("Only the nearest tasks are marked. The story always is.", new AcceptableValueRange<int>(1, 40)));
        Counts = Config.Bind(c, "Show how many are grouped", true, "Adds +1, +2 and so on to an icon that stands for several markers.");
        Extracts = Config.Bind(c, "Show extracts", true, "Green markers for your extracts. Yellow means it needs something first.");
        Levels = Config.Bind(c, "Show up and down arrows", true, "An arrow beside a marker close by when it is on a floor above or below you.");
        LevelRange = Slide(c, "Arrow distance", 25, 5, 100, "How near a marker must be, in meters, for its arrow.");
        Width = Slide(c, "Width", 760, 300, 1200, "Width of the bar.");
        Degrees = Slide(c, "Degrees shown", 130, 60, 240, "How much of the horizon the bar covers.");
        CompassY = Slide(c, "Distance from top", 122, 0, 400, "How far down the bar sits. 122 clears the quick-use slots; 16 is the top edge.");
        Health = Config.Bind(h, "Show health", true, "Health, energy and water.");
        HealthX = Slide(h, "Distance from left", 16, 0, 1800, "How far right the panel sits.");
        HealthY = Slide(h, "Distance from bottom", 270, 0, 1000, "The game's own stance and stamina display is in the corner below.");
        Ammo = Config.Bind(a, "Show ammo", true, "Bullets in the gun, its name and fire mode.");
        AmmoX = Slide(a, "Distance from right", 16, 0, 1800, "How far left the panel sits.");
        AmmoY = Slide(a, "Distance from bottom", 110, 0, 1000, "How far up the panel sits.");
        const string b = "5. Bodies";
        OnCompass = Config.Bind(b, "Show kills on the compass", true, "A grey skull for each body you killed.");
        OnBodies = Config.Bind(b, "Show skulls over bodies", false, "A skull over each body you killed. It shows through walls.");
        BodyClear = Config.Bind(b, "Clear after a visit", true, "Removes a body's markers once you have stood by it for 3 seconds.");
        BodyRange = Slide(b, "Body distance", 500, 20, 2000, "Bodies farther away than this, in meters, are not marked.");
        OnBodyRange = Slide(b, "Skull over body distance", 150, 10, 500, "How near a body must be, in meters, for the skull over it.");
        ClassInjector.RegisterTypeInIl2Cpp<HudBehaviour>();
        AddComponent<HudBehaviour>();
        Logger.LogInfo("Loaded");
    }

    private ConfigEntry<float> Slide(string section, string name, float value, float min, float max, string text) =>
        Config.Bind(section, name, value, new ConfigDescription(text, new AcceptableValueRange<float>(min, max)));
}

/// <summary>Lets Unity drive the mod. Nothing may throw out of here: native code calls it.</summary>
public class HudBehaviour(IntPtr pointer) : MonoBehaviour(pointer)
{
    private static int _errors;

    public void LateUpdate()
    {
        if (_errors >= 5) return;
        try { Raid.Tick(); }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"{(++_errors >= 5 ? "Too many errors, HUD stopped. " : "")}{ex}");
            if (_errors >= 5) try { Hud.Show(false); } catch { }
        }
    }
}

internal static class Raid
{
    private static IntPtr _world;
    private static float _readyAt, _nextStats, _nextAmmo, _nextLayout;

    internal static void Tick()
    {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        var me = world == null ? null : world.MainPlayer;
        var game = Singleton<AbstractGame>.Instantiated ? Singleton<AbstractGame>.Instance : null;
        if (me == null || game == null || game.Status != GameStatus.Started || me.TryCast<HideoutPlayer>() != null || me.TryCast<NarratePlayer>() != null)
        {
            if (_world != IntPtr.Zero)
            {
                _world = IntPtr.Zero;
                Objectives.Clear();
                Bodies.Clear();
                Hud.Show(false);
                Plugin.Logger.LogInfo("Raid over");
            }
            Objectives.RememberHome(Time.unscaledTime);
            return;
        }

        var now = Time.unscaledTime;
        if (_world != world.Pointer)
        {
            _world = world.Pointer;
            _readyAt = now + 1f;
            Objectives.Clear();
            Bodies.Clear();
        }
        if (now < _readyAt) return;

        var key = Plugin.Key.Value;
        if (key.MainKey != KeyCode.None && Input.GetKeyDown(key.MainKey) && key.Modifiers.All(m => Input.GetKey(m)))
            Plugin.Enabled.Value = !Plugin.Enabled.Value;

        var health = me.ActiveHealthController;
        var visible = Plugin.Enabled.Value && health != null && health.IsAlive && !me.IsInventoryOpened;
        Hud.Show(visible);
        Objectives.Sweep(world, me, now);
        Bodies.Tick(world, me, now);
        if (!visible) return;

        if (now >= _nextLayout)
        {
            _nextLayout = now + 0.5f;
            Hud.Layout();
        }
        if (Plugin.Compass.Value) Hud.DrawCompass(me);
        Hud.DrawBodies(me);
        if (Plugin.Health.Value && now >= _nextStats)
        {
            _nextStats = now + 0.25f;
            float current = 0, maximum = 0;
            for (var part = EBodyPart.Head; part <= EBodyPart.RightLeg; part++)
            {
                var value = health.GetBodyPartHealth(part, false);
                current += value.Current;
                maximum += value.Maximum;
            }
            Hud.DrawHealth(current, maximum, health.Energy, health.Hydration);
        }
        if (Plugin.Ammo.Value && now >= _nextAmmo)
        {
            _nextAmmo = now + 0.05f;
            var hands = me.HandsController;
            Hud.DrawAmmo(hands == null ? null : hands.TryCast<Player.FirearmController>());
        }
    }
}
