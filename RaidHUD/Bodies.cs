using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.Ballistics;
using EFT.CameraControl;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RaidHUD;

/// <summary>Remembers where your own kills lie, until you have been to the body.</summary>
internal static class Bodies
{
    private const float VisitDistance = 3, VisitSeconds = 3, Refresh = 0.25f;

    private class Body
    {
        internal Player Player;
        internal Marker Marker;
        internal float Near;
    }

    /// <summary>Bodies to show now, nearest first.</summary>
    internal static readonly List<Marker> Shown = new();

    private static readonly List<Body> All = new();
    private static readonly Dictionary<IntPtr, Player> Watched = new();  // keeps hold of them, or a new bot could get the address of one that is gone
    private static readonly List<Delegate> Keep = new();  // so the game's side of an event always has something to call
    private static string _myId;
    private static float _nextWatch, _nextUpdate, _lastUpdate;
    private static int _count, _errors;
    private static bool _askedNotifier;
    private static IDictionary _notifierBosses;

    internal static void Clear()
    {
        Shown.Clear();
        All.Clear();
        Watched.Clear();
        Keep.Clear();
        _myId = null;
        _nextWatch = _nextUpdate = _lastUpdate = 0;
        _count = 0;
    }

    /// <summary>Runs even with the HUD hidden: looting a body opens the inventory, which hides it.</summary>
    internal static void Tick(GameWorld world, Player me, float now)
    {
        if (_errors >= 5) return;
        try
        {
            _myId ??= me.ProfileId;
            if (now >= _nextWatch)
            {
                _nextWatch = now + 1;
                Watch(world, me);
            }
            if (now < _nextUpdate) return;
            var passed = _lastUpdate == 0 ? 0 : now - _lastUpdate;
            _lastUpdate = now;
            _nextUpdate = now + Refresh;
            Update(me.Position, passed);
        }
        catch (Exception ex) { Fail(ex); }
    }

    internal static void Fail(Exception ex)
    {
        Shown.Clear();
        Plugin.Logger.LogError($"{(++_errors >= 5 ? "Too many errors, body markers stopped. " : "Body markers: ")}{ex}");
    }

    private static void Watch(GameWorld world, Player me)
    {
        var players = world.AllAlivePlayersList;
        if (players == null) return;
        for (var i = 0; i < players.Count; i++)
        {
            var player = players[i];
            if (player == null || player.Pointer == me.Pointer || !Watched.TryAdd(player.Pointer, player)) continue;
            Action<Player, IPlayer, DamageInfo, EBodyPart> died = (victim, killer, _, _) => OnDied(victim, killer);
            Keep.Add(died);
            player.OnPlayerDead += died;
        }
    }

    /// <summary>Called by the game, so nothing may throw out of here.</summary>
    private static void OnDied(Player victim, IPlayer killer)
    {
        try
        {
            if (victim is null || _myId == null || killer?.ProfileId != _myId) return;
            foreach (var known in All)
                if (known.Player is not null && known.Player.Pointer == victim.Pointer) return;
            var info = victim.Profile.Info;
            var role = info.Side == EPlayerSide.Savage ? info.Settings?.Role ?? WildSpawnType.assault : WildSpawnType.assault;
            var at = victim.Position;
            All.Add(new Body
            {
                Player = victim,
                Marker = new Marker { Name = NameOf(victim, info, role), Icon = Icon.Skull, Body = true, Position = at, OnBody = !MarkedByBossNotifier(info.Side, role) },
            });
            Plugin.Logger.LogInfo($"Body {++_count} marked: {role}, {info.Side}, at {at.x:0}, {at.y:0}, {at.z:0}");
        }
        catch (Exception ex) { Fail(ex); }
    }

    private static void Update(Vector3 here, float passed)
    {
        Shown.Clear();
        for (var i = All.Count - 1; i >= 0; i--)
        {
            var body = All[i];
            var marker = body.Marker;

            // Follows the body as it falls. If the game has removed it, the last known spot stays.
            if (body.Player != null)
            {
                var corpse = body.Player.Corpse;
                var bones = corpse == null ? null : corpse.TrackableTransform;
                marker.Position = bones != null ? bones.position : body.Player.Position;
            }

            float x = marker.Position.x - here.x, y = marker.Position.y - here.y, z = marker.Position.z - here.z;
            marker.Distance = (float)Math.Sqrt(x * x + z * z);
            if (marker.Distance < VisitDistance && Math.Abs(y) < VisitDistance) body.Near += passed;
            if (Plugin.BodyClear.Value && body.Near >= VisitSeconds)
            {
                All.RemoveAt(i);
                Plugin.Logger.LogInfo($"Body visited, marker cleared, {All.Count} left");
                continue;
            }
            if (marker.Distance <= Plugin.BodyRange.Value) Shown.Add(marker);
        }
        Shown.Sort((a, b) => a.Distance.CompareTo(b.Distance));
    }

    private static string NameOf(Player victim, ProfileInfo info, WildSpawnType role)
    {
        // The game puts PMC bots on the Scav side, so their role says what they are.
        if (info.Side == EPlayerSide.Usec || role == WildSpawnType.pmcUSEC) return $"USEC {info.Level}";
        if (info.Side == EPlayerSide.Bear || role == WildSpawnType.pmcBEAR) return $"BEAR {info.Level}";
        if (role.IsBoss())
        {
            var name = victim.Profile.Nickname;
            try { name = Transliteration.Transliterate(name); } catch { }
            return string.IsNullOrWhiteSpace(name) ? "Boss" : name;
        }
        if (role.IsFollower()) return "Guard";
        return role switch
        {
            WildSpawnType.pmcBot => "Raider",
            WildSpawnType.exUsec or WildSpawnType.exUsecFree => "Rogue",
            WildSpawnType.sectantWarrior or WildSpawnType.sectantPriest => "Cultist",
            _ => "Scav",
        };
    }

    /// <summary>BossNotifier draws its own skull on dead bosses. Two on one body would only be in the way.</summary>
    private static bool MarkedByBossNotifier(EPlayerSide side, WildSpawnType role)
    {
        if (side != EPlayerSide.Savage) return false;
        if (!_askedNotifier)
        {
            _askedNotifier = true;
            try
            {
                var plugin = IL2CPPChainloader.Instance.Plugins.Values.FirstOrDefault(p => p.Instance?.GetType().Namespace == "BossNotifier")?.Instance;
                const System.Reflection.BindingFlags any = (System.Reflection.BindingFlags)62;
                var names = plugin?.GetType().Assembly.GetType("BossNotifier.Names");
                _notifierBosses = names?.GetField("Bosses", any)?.GetValue(null) as IDictionary;
                Plugin.Logger.LogInfo($"BossNotifier {(plugin == null ? "not found" : _notifierBosses == null ? "found, but not its boss list" : $"found, leaving {_notifierBosses.Count} boss types to it")}");
            }
            catch (Exception ex) { Plugin.Logger.LogWarning($"Couldn't ask BossNotifier: {ex.Message}"); }
        }
        return _notifierBosses != null && _notifierBosses.Contains(role);
    }
}

/// <summary>The skulls that float over bodies. The ones on the compass are drawn with the other compass markers.</summary>
internal static partial class Hud
{
    private const int OnBodySlots = 12;
    private const float AboveBody = 0.8f, ScopeRadius = 0.4f;  // meters; part of the screen's height

    private static readonly Slot[] BodySlots = new Slot[Slots], OnBody = new Slot[OnBodySlots];
    private static bool _onBodyLogged;

    private static void BuildBodies(RectTransform root)
    {
        for (var i = Slots - 1; i >= 0; i--) BodySlots[i] = MakeBodySlot(_compass, 0.5f, 1f, true);
        var layer = Rect("Bodies", root, 0f, 0f);
        for (var i = OnBodySlots - 1; i >= 0; i--) OnBody[i] = MakeBodySlot(layer, 0f, 0f, false);
    }

    private static Slot MakeBodySlot(RectTransform parent, float ax, float ay, bool side)
    {
        var at = Rect("Body", parent, ax, ay);
        var slot = new Slot
        {
            At = at, Icon = Shape(at, Icon.Skull, Bone, 0, 0, side ? 26 : 30, 0.5f, 0.5f), Shape = Icon.Skull, Color = Bone,
            Distance = side ? Beside(at, Bone) : Make(at, 0, -30, 90, 22, 19, Bone, TextAlignmentOptions.Center, true),
            Arrow = side ? MakeArrow(at) : null,
        };
        slot.Show(false);
        return slot;
    }

    internal static void DrawBodies(Player me)
    {
        try
        {
            var used = 0;
            var camera = Plugin.OnBodies.Value && Bodies.Shown.Count > 0 ? GameCamera() : null;
            if (camera != null)
            {
                // The canvas is always 1080 units high, divided by the size setting.
                var height = 1080 / Math.Max(0.1f, Plugin.Scale.Value);
                var width = height * Screen.width / Screen.height;
                var aim = me.ProceduralWeaponAnimation;
                var scoped = aim != null && aim.IsAiming && aim.CurrentScope is { IsOptic: true };
                foreach (var body in Bodies.Shown)
                {
                    if (used == OnBodySlots || body.Distance > Plugin.OnBodyRange.Value) break;  // sorted, so the rest are farther
                    if (!body.OnBody || body.Distance < 2) continue;
                    var point = camera.WorldToScreenPoint(new Vector3 { x = body.Position.x, y = body.Position.y + AboveBody, z = body.Position.z });
                    if (point.z <= 0) continue;
                    float x = point.x / camera.pixelWidth * width, y = point.y / camera.pixelHeight * height;
                    if (x < 0 || y < 0 || x > width || y > height) continue;
                    float fromX = x - width / 2, fromY = y - height / 2, scope = height * ScopeRadius;
                    if (scoped && fromX * fromX + fromY * fromY < scope * scope) continue;

                    var slot = OnBody[used++];
                    slot.Show(true);
                    slot.At.anchoredPosition = V2(x, y);
                    var meters = (int)body.Distance;
                    if (slot.Meters != meters) slot.Distance.Set($"{slot.Meters = meters} m", Bone);
                    if (_onBodyLogged) continue;
                    _onBodyLogged = true;
                    Plugin.Logger.LogInfo($"First marker on a body: {meters} m away, at {x:0}, {y:0} of {width:0}x{height:0}");
                }
            }
            for (; used < OnBodySlots; used++) OnBody[used].Show(false);
        }
        catch (Exception ex) { Bodies.Fail(ex); }
    }

    private static Camera GameCamera()
    {
        var camera = CameraManager.Exist ? CameraManager.Instance?.Camera : null;
        return camera != null ? camera : Camera.main;
    }
}
