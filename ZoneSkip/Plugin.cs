// Picks PvE Zone (or PvP) on the character screen when the game starts, by pressing the same button you would.
// Only once per start, so a problem never turns into a loop, and never when you open the screen from the menu.

using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using EFT.UI;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ZoneSkip;

public enum Zone { PvE, PvP }

[BepInPlugin("local.zoneskip", "Zone Skip", "1.0.0")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<Zone> Pick;

    public override void Load()
    {
        Logger = Log;
        Enabled = Config.Bind("General", "1. Skip the zone screen", true, "Picks a zone for you when the game starts. Hold Shift while the screen appears to choose yourself.");
        Pick = Config.Bind("General", "2. Zone", Zone.PvE, "The zone to pick.");
        ClassInjector.RegisterTypeInIl2Cpp<Picker>();
        AddComponent<Picker>();
        new Harmony("local.zoneskip").PatchAll(typeof(ScreenShown));
        Logger.LogInfo("Loaded");
    }
}

[HarmonyPatch(typeof(CharacterSelectionScreen), nameof(CharacterSelectionScreen.Show), typeof(CharacterSelectionScreen.CharacterSelectionScreenController))]
internal static class ScreenShown
{
    [HarmonyPostfix]
    private static void Postfix(CharacterSelectionScreen __instance, CharacterSelectionScreen.CharacterSelectionScreenController __0)
    {
        try { Picker.Shown(__instance, __0); }
        catch (Exception ex) { Plugin.Logger.LogError($"Couldn't look at the zone screen, pick it yourself: {ex}"); }
    }
}

public class Picker(IntPtr pointer) : MonoBehaviour(pointer)
{
    private const float Settle = 0.3f, GiveUp = 20f;
    private static CharacterSelectionScreen _screen;
    private static CharacterSelectionScreen.CharacterSelectionScreenController _controller;
    private static float _shown;
    private static bool _done;

    internal static void Shown(CharacterSelectionScreen screen, CharacterSelectionScreen.CharacterSelectionScreenController controller)
    {
        Plugin.Logger.LogInfo($"Zone screen shown, at game start: {controller.StartupFlow}, already picked: {_done}");
        if (_done || !Plugin.Enabled.Value || !controller.StartupFlow) return;
        (_screen, _controller, _shown) = (screen, controller, Time.realtimeSinceStartup);
    }

    public void Update()
    {
        if (_controller == null) return;
        try
        {
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) { Stop("Shift is held, the choice is yours"); return; }
            var waited = Time.realtimeSinceStartup - _shown;
            if (waited < Settle) return;  // the game is still opening the screen
            if (_screen == null || !_screen.isActiveAndEnabled) { Stop("the screen closed before anything was picked"); return; }

            var slot = Plugin.Pick.Value == Zone.PvE ? _screen._pveSlotView : _screen._pvpSlotView;
            var button = slot._actionButton;
            if (_controller.AwaitingSelection && !_controller.Reloading && slot.ProfileData?.HasProfile == true && button.isActiveAndEnabled && button.Interactable)
            {
                Stop($"picking {Plugin.Pick.Value} after {waited:0.0} s");
                button.OnClick.Invoke();
            }
            else if (waited > GiveUp)
                Stop($"{Plugin.Pick.Value} can't be picked (waiting {_controller.AwaitingSelection}, loading {_controller.Reloading}, status {slot.ProfileData?.Status}, button {button.isActiveAndEnabled}/{button.Interactable}), pick it yourself");
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"Stopped, pick the zone yourself: {ex}");
            Stop("an error");
        }
    }

    private static void Stop(string why)
    {
        _done = true;
        (_screen, _controller) = (null, null);
        Plugin.Logger.LogInfo($"Zone screen: {why}");
    }
}
