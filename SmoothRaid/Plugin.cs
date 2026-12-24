// Stops the game's memory cleanup (garbage collection) from freezing the game mid-raid.
// EFT has its own switch for this (GigabytesRequiredToDisableGCDuringRaid), but 5.0 doesn't use it in local raids.
//
// In a raid, cleanup is off until a cleanup is wanted: lots of memory used and a menu/inventory open, or a hard
// limit reached. Then it's switched on for one normal cleanup and off again. Outside raids it's always on.

using System;
using System.Runtime.InteropServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using GcMode = UnityEngine.Scripting.GarbageCollector.Mode;
using UnityGc = UnityEngine.Scripting.GarbageCollector;

namespace SmoothRaid;

[BepInPlugin("local.smoothraid", "SmoothRaid", "1.0.1")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<float> MenuGb, MaxGb, MinFreeGb;

    public override void Load()
    {
        Logger = Log;
        Enabled = Config.Bind("Memory cleanup", "1. Pause cleanup in raids", true, "Stops the freezes the game's memory cleanup causes every half minute or so.");
        MenuGb = Config.Bind("Memory cleanup", "2. Clean up in inventory after (GB)", 2f, new ConfigDescription("Clean up while the inventory or a menu is open, once this much new memory has been used.", new AcceptableValueRange<float>(0.5f, 16f)));
        MaxGb = Config.Bind("Memory cleanup", "3. Always clean up after (GB)", 8f, new ConfigDescription("Clean up no matter what once this much new memory has been used.", new AcceptableValueRange<float>(1f, 24f)));
        MinFreeGb = Config.Bind("Memory cleanup", "4. Keep free (GB)", 10f, new ConfigDescription("Cleanup is left on whenever the PC has less free memory than this.", new AcceptableValueRange<float>(4f, 32f)));
        ClassInjector.RegisterTypeInIl2Cpp<Ticker>();
        AddComponent<Ticker>();
        Logger.LogInfo("Loaded");
    }
}

public class Ticker(IntPtr pointer) : MonoBehaviour(pointer)
{
    private static bool _failed;

    public void Update()
    {
        if (_failed) return;
        try { Cleaner.Tick(); }
        catch (Exception ex)
        {
            _failed = true;
            Plugin.Logger.LogError($"Stopped, cleanup is back to normal: {ex}");
            try { UnityGc.GCMode = GcMode.Enabled; } catch { }
        }
    }
}

internal static class Cleaner
{
    private const double Gb = 1024.0 * 1024 * 1024;
    private static bool _inRaid, _cleaning, _ramWarned;
    private static float _next, _nextLog, _cleanStart, _cleanDone;
    private static double _base, _highest;
    private static int _count, _cleanups;

    internal static void Tick()
    {
        var now = Time.realtimeSinceStartup;
        if (now < _next) return;
        _next = now + 0.5f;

        var raid = Plugin.Enabled.Value && InRaid();
        if (raid != _inRaid) { _inRaid = raid; if (raid) Start(now); else Stop(); }
        if (!_inRaid) return;

        var used = Used();
        _highest = Math.Max(_highest, used);
        var (freeRam, freeCommit) = Free();
        var free = Math.Min(freeRam, freeCommit);
        var low = free < Plugin.MinFreeGb.Value;

        if (_cleaning)
        {
            // Low memory keeps cleanup on; otherwise finish a few seconds after the cleanup completes.
            if (_cleanDone == 0 && Count() > _count) _cleanDone = now;
            if (!low && (_cleanDone > 0 && now - _cleanDone > 5f || now - _cleanStart > 60f))
            {
                Plugin.Logger.LogInfo($"Cleanup {(_cleanDone > 0 ? "done" : "timed out")} in {(_cleanDone > 0 ? _cleanDone : now) - _cleanStart:F1}s: memory {_base:F2} -> {used:F2} GB");
                _base = used;
                _cleaning = false;
                _cleanups++;
                Set(GcMode.Disabled);
            }
        }
        else
        {
            var grown = used - _base;
            var menu = Cursor.lockState != CursorLockMode.Locked;
            string why = low ? $"only {free:F1} GB free" : grown > Plugin.MaxGb.Value ? "limit reached" : menu && grown > Plugin.MenuGb.Value ? "menu open" : null;
            if (why != null)
            {
                if (!low || !_ramWarned) Plugin.Logger.LogInfo($"Cleaning up ({why}): {grown:F2} GB new, {free:F1} GB free");
                _ramWarned |= low;
                _base = used;
                _cleaning = true;
                _cleanStart = now;
                _cleanDone = 0;
                _count = Count();
                Set(GcMode.Enabled);
            }
            else if (UnityGc.GCMode != GcMode.Disabled)
            {
                Plugin.Logger.LogInfo($"The game set cleanup to {UnityGc.GCMode}, turning it off again");
                Set(GcMode.Disabled);
            }
        }

        if (now >= _nextLog)
        {
            _nextLog = now + 60f;
            Plugin.Logger.LogInfo($"Memory {used:F2} GB ({used - _base:+0.00;-0.00} since last cleanup), PC free {freeRam:F1} GB, commit free {freeCommit:F1} GB, cleanup {UnityGc.GCMode}, game cleanups so far {Count()}");
        }
    }

    private static bool InRaid()
    {
        if (!Singleton<GameWorld>.Instantiated) return false;
        var world = Singleton<GameWorld>.Instance;
        return world != null && world.MainPlayer != null && world.MainPlayer.TryCast<HideoutPlayer>() == null
            && world.MainPlayer.TryCast<NarratePlayer>() == null;  // a visit to a trader
    }

    private static void Start(float now)
    {
        _base = _highest = Used();
        _cleaning = _ramWarned = false;
        _cleanups = 0;
        _nextLog = now + 60f;
        Set(GcMode.Disabled);
        Plugin.Logger.LogInfo($"Raid: cleanup is now {UnityGc.GCMode}. Memory {_base:F2} GB, PC free {Free().Ram:F1} GB");
    }

    private static void Stop()
    {
        Set(GcMode.Enabled);
        Plugin.Logger.LogInfo($"Raid over: cleanup is now {UnityGc.GCMode}. {_cleanups} cleanups, peak memory {_highest:F2} GB");
    }

    private static void Set(GcMode mode) { if (UnityGc.GCMode != mode) UnityGc.GCMode = mode; }

    private static double Used() => Il2CppSystem.GC.GetTotalMemory(false) / Gb;

    private static int Count() => Il2CppSystem.GC.CollectionCount(0);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    private static (double Ram, double Commit) Free()
    {
        var s = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref s) ? (s.AvailPhys / Gb, s.AvailPage / Gb) : (0, 0);
    }
}
