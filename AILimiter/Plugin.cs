// Puts bots far from the player to sleep, so the game doesn't spend time on them.
// Same idea as dvize's AI Limit (github.com/dvize/SPT-AILimit), written from scratch for SPT 5.0.
//
// Asleep: the bot's object is off (so it's invisible and can't be hit), its brain isn't run, and it's marked with the
// game's own "paused" standby state, which SAIN understands. Waking undoes all three.

using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Utils;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace AILimiter;

[BepInPlugin("local.ailimiter", "AI Limiter", "1.0.2")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> Enabled, WakeInScope, LogEach;
    internal static ConfigEntry<float> Default;
    private static readonly Dictionary<string, ConfigEntry<float>> Maps = new(StringComparer.OrdinalIgnoreCase);

    public override void Load()
    {
        Logger = Log;
        Enabled = Config.Bind("1. General", "Enabled", true, "Put far away bots to sleep. Turning this off wakes them all.");
        WakeInScope = Config.Bind("1. General", "Wake bots you scope at", true, "Wakes sleeping bots near where you're aiming through a magnified scope, at any distance.");
        LogEach = Config.Bind("1. General", "Log every bot", true, "Logs each bot going to sleep or waking.");
        Default = Map("Other maps", 250);
        Alias(Map("Customs", 250), "bigmap");
        Alias(Map("Woods", 300), "woods");
        Alias(Map("Shoreline", 300), "shoreline");
        Alias(Map("Lighthouse", 300), "lighthouse");
        Alias(Map("Interchange", 250), "interchange");
        Alias(Map("Reserve", 250), "rezervbase");
        Alias(Map("Streets", 250), "tarkovstreets");
        Alias(Map("Ground Zero", 250), "sandbox", "sandbox_high");
        Alias(Map("Factory", 0), "factory4_day", "factory4_night");
        Alias(Map("Labs", 0), "laboratory");
        Alias(Map("Labyrinth", 0), "labyrinth");
        ClassInjector.RegisterTypeInIl2Cpp<Ticker>();
        AddComponent<Ticker>();
        try
        {
            new Harmony("local.ailimiter").Patch(AccessTools.Method(typeof(ActiveHealthController), nameof(ActiveHealthController.Kill)),
                new HarmonyMethod(typeof(Limiter), nameof(Limiter.BeforeDeath)));
        }
        catch (Exception ex) { Logger.LogError($"Bots that die asleep may leave no body: {ex}"); }
        Logger.LogInfo("Loaded");
    }

    private ConfigEntry<float> Map(string name, float distance) =>
        Config.Bind("2. Sleep distance in meters", name, distance, new ConfigDescription("Bots farther than this sleep. 0 = never.", new AcceptableValueRange<float>(0, 1000)));

    private static void Alias(ConfigEntry<float> entry, params string[] ids) { foreach (var id in ids) Maps[id] = entry; }

    internal static float Distance(string map) => (map != null && Maps.TryGetValue(map, out var e) ? e : Default).Value;
}

public class Ticker(IntPtr pointer) : MonoBehaviour(pointer)
{
    private static int _errors;

    public void Update()
    {
        if (_errors >= 5) return;
        try { Limiter.Tick(); }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"{(++_errors >= 5 ? "Stopped, waking everyone. " : "")}{ex}");
            if (_errors >= 5) Limiter.WakeAll("limiter stopped");
        }
    }
}

internal static class Limiter
{
    private const float SpawnGrace = 20f, HitGrace = 60f, MinAsleep = 3f, MinAwake = 10f, WakeFactor = 0.85f, ScopeAngle = 12f;

    private class Bot
    {
        internal Player Player;
        internal BotOwner Owner;
        internal string Name;
        internal bool Asleep, Exempt, CouldStandBy;
        internal float FirstActive = -1, Changed;
        internal BotStandByType StandBy;
    }

    private static readonly Dictionary<IntPtr, Bot> Bots = new();
    private static readonly Queue<(Bot Bot, bool Sleep, string Why)> Pending = new();
    private static IntPtr _world;
    private static float _next, _nextLog;
    private static int _slept, _woke;

    internal static void Tick()
    {
        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        var me = world == null ? null : world.MainPlayer;
        if (me == null || me.TryCast<HideoutPlayer>() != null || me.TryCast<NarratePlayer>() != null)
        {
            if (_world != IntPtr.Zero) { Bots.Clear(); Pending.Clear(); _world = IntPtr.Zero; }
            return;
        }

        var now = Time.time;
        if (_world != world.Pointer)
        {
            _world = world.Pointer;
            Bots.Clear();
            Pending.Clear();
            _slept = _woke = 0;
            _next = 0;
            _nextLog = now + 60;
            Plugin.Logger.LogInfo($"Raid on {world.LocationId}: sleep distance {Plugin.Distance(world.LocationId)} m");
        }

        // One change per frame, because switching a bot on or off isn't free.
        if (Pending.Count > 0)
        {
            var (bot, sleep, why) = Pending.Dequeue();
            if (bot.Player != null && bot.Asleep != sleep)
            {
                try { if (sleep) Sleep(bot, why); else Wake(bot, why); }
                catch (Exception ex) { bot.Exempt = true; Plugin.Logger.LogError($"{bot.Name}: {ex}"); if (sleep) TryShow(bot); }
            }
            return;
        }

        if (now < _next) return;
        _next = now + 0.5f;
        Check(world, me, now);

        if (now < _nextLog) return;
        _nextLog = now + 60;
        var alive = Bots.Values.Where(b => b.Player != null && b.Player.HealthController is { IsAlive: true }).ToList();
        Plugin.Logger.LogInfo($"{alive.Count} bots: {alive.Count(b => b.Asleep)} asleep, {alive.Count(b => !b.Asleep)} awake ({_slept} sleeps, {_woke} wakes so far)");
    }

    private static void Check(GameWorld world, Player me, float now)
    {
        var limit = Plugin.Enabled.Value && me.HealthController is { IsAlive: true } ? Plugin.Distance(world.LocationId) : 0;
        var from = me.Position;
        var scoped = Plugin.WakeInScope.Value && me.ProceduralWeaponAnimation is { IsAiming: true } w && w.CurrentScope is { IsOptic: true };
        var look = me.LookDirection;

        var players = world.AllAlivePlayersList;
        for (var i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (p == null || !p.IsAI || Bots.ContainsKey(p.Pointer)) continue;
            var owner = p.AIData?.BotOwner;
            if (owner == null) continue;
            var role = p.Profile?.Info?.Settings?.Role ?? WildSpawnType.assault;
            Bots[p.Pointer] = new Bot
            {
                Player = p, Owner = owner, Name = $"{p.Profile?.Nickname} ({role})",
                Exempt = role is WildSpawnType.shooterBTR or WildSpawnType.gifter || role.ToString().Contains("Zryachiy"),
            };
        }

        foreach (var key in Bots.Keys.ToList())
        {
            var bot = Bots[key];
            if (bot.Player == null || bot.Owner == null) { Bots.Remove(key); continue; }
            if (bot.Player.HealthController is not { IsAlive: true })
            {
                if (bot.Asleep) Pending.Enqueue((bot, false, "died")); else Bots.Remove(key);
                continue;
            }
            if (bot.Owner.BotState != EBotState.Active) continue;
            if (bot.FirstActive < 0) bot.FirstActive = now;

            var to = bot.Player.Position - from;
            var distance = to.magnitude;
            var inScope = scoped && Vector3.Angle(look, to) < ScopeAngle;

            if (bot.Asleep)
            {
                var why = limit <= 0 ? "limiter off" : inScope ? $"in scope at {distance:F0} m" : distance < limit * WakeFactor ? $"{distance:F0} m" : null;
                if (why != null && now - bot.Changed > (inScope ? 0.5f : MinAsleep)) Pending.Enqueue((bot, false, why));
            }
            else if (limit > 0 && distance > limit && !inScope && CanSleep(bot, me, now)) Pending.Enqueue((bot, true, $"{distance:F0} m"));
        }
    }

    private static bool CanSleep(Bot bot, Player me, float now)
    {
        if (bot.Exempt || now - bot.FirstActive < SpawnGrace || now - bot.Changed < MinAwake) return false;
        var memory = bot.Owner.Memory;
        if (memory == null || bot.Owner.Brain?.Agent == null || bot.Owner.StandBy == null) return false;
        if (memory.LastTimeHit > 0 && now - memory.LastTimeHit < HitGrace) return false;
        if (memory.GoalEnemy is { } enemy && enemy.ProfileId == me.ProfileId) return false; // it's after you
        return !bot.Player.MovementContext.IsStationaryWeaponInHands;
    }

    private static void Sleep(Bot bot, string why)
    {
        var owner = bot.Owner;
        bot.Asleep = true;
        bot.Changed = Time.time;
        owner.Memory.GoalEnemy = null;
        owner.DecisionQueue?.Clear();
        owner.Mover?.Stop();
        bot.StandBy = owner.StandBy.standByType;
        bot.CouldStandBy = owner.StandBy.CanDoStandBy;
        owner.StandBy.CanDoStandBy = false;
        owner.StandBy.standByType = BotStandByType.paused;
        Controller()?.RemoveNodeController(owner.Brain.Agent);
        bot.Player.gameObject.SetActive(false);
        _slept++;
        if (Plugin.LogEach.Value) Plugin.Logger.LogInfo($"Asleep: {bot.Name}, {why}");
    }

    private static void Wake(Bot bot, string why)
    {
        var owner = bot.Owner;
        var asleepFor = Time.time - bot.Changed;
        bot.Asleep = false;
        bot.Changed = Time.time;
        bot.Player.gameObject.SetActive(true);
        _woke++;
        if (bot.Player.HealthController is { IsAlive: true })
        {
            owner.StandBy.standByType = bot.StandBy;
            owner.StandBy.CanDoStandBy = bot.CouldStandBy;
            var agent = owner.Brain?.Agent;
            if (agent != null) Controller()?.AddNodeController(agent);
            // Switching an object off ends its coroutines, and the game only starts this one when the bot spawns.
            if (bot.Player.UpdateQueue == EUpdateQueue.FixedUpdate) bot.Player.StartCoroutine(bot.Player.LateFixedUpdateRoutine());
        }
        if (Plugin.LogEach.Value) Plugin.Logger.LogInfo($"Awake: {bot.Name}, {why}, after {asleepFor:F0}s");
    }

    internal static void WakeAll(string why)
    {
        foreach (var bot in Bots.Values.Where(b => b.Asleep))
            try { if (bot.Player != null) Wake(bot, why); }
            catch (Exception ex) { Plugin.Logger.LogError($"{bot.Name}: {ex.Message}"); TryShow(bot); }
    }

    /// <summary>A sleeping bot can still bleed out, and the game can't make a body from an object that's off.</summary>
    internal static void BeforeDeath(ActiveHealthController __instance)
    {
        try
        {
            var player = __instance.Player;
            if (player == null || !Bots.TryGetValue(player.Pointer, out var bot) || !bot.Asleep) return;
            Wake(bot, "dying");
        }
        catch (Exception ex) { Plugin.Logger.LogError($"Waking a dying bot: {ex.Message}"); }
    }

    private static void TryShow(Bot bot)
    {
        try { bot.Player.gameObject.SetActive(true); } catch { }
        bot.Asleep = false;
    }

    private static AICoreController Controller() =>
        Singleton<IBotGame>.Instantiated ? Singleton<IBotGame>.Instance?.BotsController?.AICoreController : null;
}
