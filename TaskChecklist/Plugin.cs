// Task Checklist for SPT 5.0: before a raid, lists the items your tasks need you to place on the map you picked.
// Two buttons can take those items from your stash and buy the missing ones from traders or the flea market. Nothing moves or is paid for without a press. No hooks.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using Comfort.Common;
using EFT;
using EFT.UI;
using EFT.UI.Matchmaker;
using Il2CppInterop.Runtime.Injection;
using SPTushonka.Reflection.Utils;
using UnityEngine;

namespace TaskChecklist;

[BepInPlugin("local.taskchecklist", "Task Checklist", "1.4.0")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> Enabled, AllowBuying, Unknown, Buttons, UseFlea, TaskNames, Folded;
    internal static ConfigEntry<KeyboardShortcut> Key;
    internal static ConfigEntry<float> X, Y, Size, Backing;
    internal static ConfigEntry<int> Most;
    internal static string ZoneFile;

    public override void Load()
    {
        Logger = Log;
        RuntimeHelpers.RunClassConstructor(typeof(KeyboardShortcut).TypeHandle);  // lets the settings file store keys
        const string g = "1. General", l = "2. Look";
        Enabled = Config.Bind(g, "Show the checklist", true, "Lists the items your tasks need on the map you picked.");
        Key = Config.Bind(g, "Show or hide key", new KeyboardShortcut(KeyCode.F9), "Press on the map screen to show or hide the list.");
        Unknown = Config.Bind(g, "Show tasks without a known map", true, "The game doesn't say where some items go. The mod learns the map when you play it.");
        Buttons = Config.Bind(g, "Show the Take and Buy buttons", true, "On the map screen only. Take puts the items from your stash on you. Buy asks once more, then pays the seller and packs the items.");
        AllowBuying = Config.Bind(g, "Allow buying", true, "Turns the Buy buttons on. The mod switches this off by itself if a purchase ever takes more than the price.");
        UseFlea = Config.Bind(g, "Check the flea market", true, "Also looks at other players' offers for what you are missing, and uses the cheapest. Needs the flea market to be open to you.");
        TaskNames = Config.Bind(l, "Show task names", false, "Adds a small line under each item with the tasks it is for.");
        Folded = Config.Bind(l, "Folded up", false, "Shows only the title. The + and - button does the same.");
        Most = Config.Bind(g, "Most items listed", 14, new ConfigDescription("Longer lists end with how many more there are.", new AcceptableValueRange<int>(3, 30)));
        X = Slide(l, "Distance from right", 24, 0, 1800, "How far left the window sits. Dragging its title does the same.");
        Y = Slide(l, "Distance from top", 110, 0, 1000, "How far down the window sits. Dragging its title does the same.");
        Size = Slide(l, "Size", 14, 9, 32, "Size of the whole window. Dragging its lower left corner does the same.");
        Backing = Slide(l, "Background darkness", 0.85f, 0, 1, "How dark the box behind the list is.");
        ZoneFile = Path.Combine(BepInEx.Paths.ConfigPath, "local.taskchecklist.zones.txt");
        Maps.Load();
        ClassInjector.RegisterTypeInIl2Cpp<ChecklistBehaviour>();
        AddComponent<ChecklistBehaviour>();
        Logger.LogInfo("Loaded");
    }

    private ConfigEntry<float> Slide(string section, string name, float value, float min, float max, string text) =>
        Config.Bind(section, name, value, new ConfigDescription(text, new AcceptableValueRange<float>(min, max)));
}

/// <summary>Lets Unity drive the mod. Nothing may throw out of here: native code calls it.</summary>
public class ChecklistBehaviour(IntPtr pointer) : MonoBehaviour(pointer)
{
    private static int _errors;
    private static float _next;

    public void Update()
    {
        if (_errors >= 5) return;
        try
        {
            var key = Plugin.Key.Value;
            if (Panel.OnScreen && key.MainKey != KeyCode.None && Input.GetKeyDown(key.MainKey))
            {
                Plugin.Enabled.Value = !Plugin.Enabled.Value;
                _next = 0;
            }
            Panel.Frame();
            var now = Time.unscaledTime;
            if (now < _next) return;
            _next = now + 0.25f;
            Screens.Tick(now);
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"{(++_errors >= 5 ? "Too many errors, checklist stopped. " : "")}{ex}");
            if (_errors >= 5) try { Panel.Show(false); } catch { }
        }
    }
}

/// <summary>Works out which screen is open and which map is picked.</summary>
internal static class Screens
{
    private static IntPtr _world, _location;
    private static float _learnAt, _nextSearch;
    private static bool _learned;
    private static string _shown, _why, _title, _message;
    private static List<Row> _list = new();
    private static MatchMakerSelectionLocationScreen _found;

    internal static void Tick(float now)
    {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        if (InRaid(world))
        {
            Close(null);
            if (_world != world.Pointer) (_world, _learnAt, _learned) = (world.Pointer, now + 10, false);
            if (_learned || now < _learnAt) return;
            _learned = true;
            Maps.Learn(world.LocationId);
            return;
        }
        _world = IntPtr.Zero;

        var menu = MonoBehaviourSingleton<MenuUI>.Instantiated ? MonoBehaviourSingleton<MenuUI>.Instance : null;
        if (menu == null) { Close(null); return; }
        var pick = menu.MatchMakerSelectionLocationScreen;
        var onPick = Open(pick);
        // The screens after the map is picked, up to pressing Ready.
        var later = !onPick && (Open(menu.MatchmakerInsuranceScreen) || Open(menu.MatchmakerOfflineRaidScreen) || Open(menu.MatchMakerAcceptScreen) || Open(menu.MatchmakerMapPoints));
        if (!onPick && !later)
        {
            // In case the game shows a map screen other than the one its menu knows.
            if (now >= _nextSearch)
            {
                _nextSearch = now + 2;
                _found = UnityEngine.Object.FindFirstObjectByType<MatchMakerSelectionLocationScreen>();
                if (_found != null) Why("found a map screen the menu doesn't list");
            }
            if (!Open(_found)) { Close(null); return; }
            (pick, onPick) = (_found, true);
        }
        if (pick == null) { Close("no map screen"); return; }

        var settings = pick._raidSettings;
        var location = pick._selectedLocation ?? settings?.SelectedLocation;
        if (location == null) { Close("no map picked yet"); return; }
        if (pick._chosenSideType == ESideType.Savage) { Close("playing as a scav"); return; }
        // The map screen's own profile can be the scav's, so the session's comes first.
        var profile = PatchConstants.BackEndSession?.Profile ?? pick._profile;
        if (profile == null) { Close("no profile"); return; }

        // Your items can only change on other screens, so the list is made once per visit and map.
        var visit = $"{location._Id}|{onPick}";
        if (_shown != visit || _location != location.Pointer)
        {
            (_shown, _location) = (visit, location.Pointer);
            if (!onPick) Errands.Forget();
            Remake(profile, location);
        }
        if (onPick && Plugin.Buttons.Value && !Errands.Busy) Offers.Refresh(PatchConstants.BackEndSession, now);
        var changed = Errands.Tick(onPick);
        if ((!Errands.Busy && Offers.Collect(now)) | (onPick && Plugin.Buttons.Value && !Errands.Busy && Flea.Tick(PatchConstants.BackEndSession, now)) | changed) Remake(profile, location);
        _message = Errands.Message;
        Panel.Set(_title, _message == null ? _list : _list.Append(new Row($"<b>{_message}</b>")).ToList(), onPick && Plugin.Buttons.Value && !Errands.Busy);
        Panel.OnScreen = true;
        Panel.Show(Plugin.Enabled.Value);
        Why(Plugin.Enabled.Value ? "showing" : "turned off in the settings");
    }

    private static void Remake(Profile profile, JsonType.LocationSettings.Location location) => (_title, _list) = Checklist.Make(profile, location);

    /// <summary>The hideout and visits to traders have a world and a player too, and stay loaded behind the menu.</summary>
    private static bool InRaid(GameWorld world)
    {
        var me = world == null ? null : world.MainPlayer;
        var game = Singleton<AbstractGame>.Instantiated ? Singleton<AbstractGame>.Instance : null;
        return me != null && game != null && game.Status == GameStatus.Started && me.TryCast<HideoutPlayer>() == null && me.TryCast<NarratePlayer>() == null;
    }

    private static bool Open(Component screen) => screen != null && screen.gameObject.activeInHierarchy;

    private static void Close(string why)
    {
        _shown = null;
        Offers.Forget();  // you may buy from a trader before you come back
        Errands.Tick(false);
        Errands.Forget();
        Panel.OnScreen = false;
        Panel.Show(false);
        Why(why);
    }

    private static void Why(string why)
    {
        if (_why == why) return;
        _why = why;
        if (why != null) Plugin.Logger.LogInfo($"Checklist: {why}");
    }
}
