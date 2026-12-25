using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.GameTriggers;
using EFT.Interactive;
using EFT.InventoryLogic;
using EFT.Quests;
using UnityEngine;

namespace RaidHUD;

internal class Marker
{
    internal string Name, Note, Step;
    internal string Missing;            // what you need there and don't have on you
    internal Icon Icon;
    internal bool Story, Body, OnBody;
    internal Vector3 Position;
    internal float Below, Above;       // how far the spot reaches down and up from there
    internal ExfiltrationPoint Exit;   // null for a task
    internal float Distance;
}

/// <summary>Whether a spot is on another floor. Kept free of game code so it can be tested on its own.</summary>
internal static class Floors
{
    /// <summary>1 when the spot is above you, -1 below, 0 on your floor. From the floor you stand on, a high shelf is about 2 m up.</summary>
    internal static int Compare(float feet, float bottom, float top) => bottom > feet + 2.2f ? 1 : top < feet - 1.5f ? -1 : 0;
}

/// <summary>One place, and how far it reaches down and up.</summary>
internal readonly record struct Spot(Vector3 At, float Below = 0, float Above = 0);

/// <summary>Where the tasks and extracts are. Looks through them a few at a time, so it never causes a hitch.</summary>
internal static class Objectives
{
    private const int LootPerFrame = 25, QuestsPerFrame = 2, MaxTasks = 40;
    private const float Pause = 2f;

    internal static List<Marker> Tasks = new();
    internal static readonly List<Marker> Exits = new();

    private static readonly Dictionary<string, List<Spot>> Zones = new();
    private static readonly Dictionary<string, string> NameCache = new();
    private static readonly Dictionary<string, List<LootItem>> QuestItems = new();
    private static readonly HashSet<string> LoggedErrors = new(), Skipped = new();
    private static List<Marker> _found = new();
    private static bool _ready;
    private static int _stage, _index;
    private static float _resumeAt;
    private static string _lastLog, _map;

    internal static void Clear()
    {
        Tasks = new();
        _found = new();
        Exits.Clear();
        Zones.Clear();
        Flares.Clear();
        Targets.Clear();
        Switches.Clear();
        QuestItems.Clear();
        Skipped.Clear();
        NameCache.Clear();
        _ready = false;
        _stage = _index = 0;
        _resumeAt = 0;
        _lastLog = null;
    }

    internal static void Sweep(GameWorld world, Player me, float now)
    {
        if (!_ready)
        {
            _ready = true;
            FindZones();
            FindExits(world, me);
            _map = world.LocationId;
            Plugin.Logger.LogInfo($"Task items you already have: {(AtHome.Count == 0 ? "none" : string.Join(", ", AtHome.Select(h => $"{Text(h.Key + " Name") ?? h.Key} x{h.Value}")))}");
        }
        if (now < _resumeAt) return;

        if (_stage == 0)
        {
            var loot = world.LootItems?._iteration;
            var end = loot == null ? 0 : Math.Min(loot.Count, _index + LootPerFrame);
            for (; _index < end; _index++) AddQuestItem(loot[_index]);
            if (loot != null && _index < loot.Count) return;
            (_stage, _index) = (1, 0);
            try { Carry(me); }
            catch (Exception ex)
            {
                _carryKnown = false;
                LogOnce("reading what you carry", ex);
            }
            return;
        }

        var quests = me.QuestController?.Quests?.List;
        var last = quests == null ? 0 : Math.Min(quests.Count, _index + QuestsPerFrame);
        for (; _index < last; _index++)
        {
            try { AddQuest(quests[_index], me); }
            catch (Exception ex) { LogOnce("reading a task", ex); }
        }
        if (quests != null && _index < quests.Count) return;

        Tasks = _found.Take(MaxTasks).ToList();
        Hud.Resort();
        var before = _lastLog;
        var summary = $"{_found.Count} task markers: {string.Join(", ", _found.GroupBy(t => t.Name).Select(g => $"{g.Key} x{g.Count()}"))}";
        if (summary != _lastLog)
        {
            _lastLog = summary;
            Plugin.Logger.LogInfo($"{summary} ({quests?.Count ?? 0} tasks in profile, {QuestItems.Count} kinds of task item on the map)");
        }
        if (before != _lastLog)
            foreach (var m in _found)
                Plugin.Logger.LogInfo($"  {(m.Story ? "Story: " : "")}{m.Name}, {m.Icon} at {m.Position.x:0},{m.Position.y:0},{m.Position.z:0}, {m.Note}");
        if (Skipped.Count > 0 && before != _lastLog) Plugin.Logger.LogInfo($"  Not shown yet: {string.Join(", ", Skipped)}");
        Skipped.Clear();
        _found = new();
        QuestItems.Clear();
        (_stage, _index) = (0, 0);
        _resumeAt = now + Pause;
    }

    private static void FindZones()
    {
        try
        {
            foreach (var trigger in UnityEngine.Object.FindObjectsByType<TriggerWithId>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (trigger != null) AddZone(trigger.Id, trigger);
            }
        }
        catch (Exception ex) { LogOnce("finding task zones", ex); }
        try
        {
            // Places to launch a signal flare are a kind of their own.
            foreach (var flare in UnityEngine.Object.FindObjectsByType<FlareShootDetectorZone>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (flare == null || string.IsNullOrEmpty(flare.zoneID)) continue;
                AddZone(flare.zoneID, flare);
                Flares[flare.zoneID] = flare.flareTypeForHandle;
            }
            Plugin.Logger.LogInfo($"Flare spots: {(Flares.Count == 0 ? "none" : string.Join(", ", Flares.Select(f => $"{f.Key} ({f.Value})")))}");
        }
        catch (Exception ex) { LogOnce("finding flare spots", ex); }
        try
        {
            // Things to shoot, such as cameras.
            foreach (var target in UnityEngine.Object.FindObjectsByType<ShootableQuestLocationObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (target != null && !string.IsNullOrEmpty(target.Id)) Targets[target.Id] = target;
            Plugin.Logger.LogInfo($"{Targets.Count} things to shoot for tasks");
        }
        catch (Exception ex) { LogOnce("finding things to shoot", ex); }
        try
        {
            // Switches, intercoms and the like say themselves which step they complete.
            foreach (var handler in UnityEngine.Object.FindObjectsByType<HandlerCompleteQuestCondition>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var step = handler == null ? null : handler._conditionId;
                // On Terminal some of these are kept together, away from the real spot.
                if (string.IsNullOrEmpty(step) || handler.transform.parent is { } parent && parent.name == "Terminal_quest_zone") continue;
                if (!Switches.TryGetValue(step, out var list)) Switches[step] = list = new();
                var at = handler.transform.position;
                if (!list.Any(p => (p.At - at).sqrMagnitude < 4)) list.Add(new(at));
            }
            Plugin.Logger.LogInfo($"{Switches.Count} task steps with a switch or device here");
        }
        catch (Exception ex) { LogOnce("finding switches", ex); }
        Plugin.Logger.LogInfo($"{Zones.Count} task zones on this map");
    }

    private static readonly Dictionary<string, FlareEventType> Flares = new();
    private static readonly Dictionary<string, ShootableQuestLocationObject> Targets = new();
    private static readonly Dictionary<string, List<Spot>> Switches = new();  // by the step they complete

    // The hand flares, and the cartridges for the signal pistol.
    private static readonly string[] Yellow = { "624c0b3340357b5f566e8766", "62389be94d5d474bf712e709" }, Red = { "62178c4d4ecf221597654e3d", "62389ba9a63f32501b1b4451" };

    /// <summary>The flare a step asks for, when you have none on you. The spot is shown all the same.</summary>
    private static string LacksFlare(Condition condition)
    {
        if (!_carryKnown || condition.TryCast<ConditionCounterCreator>()?.Conditions?.List is not { } list) return null;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i]?.TryCast<ConditionLaunchFlare>()?.zoneID is not { } zone || !Flares.TryGetValue(zone, out var kind)) continue;
            var (any, color) = kind switch { FlareEventType.Quest => (Yellow, "yellow"), FlareEventType.Airdrop => (Red, "red"), _ => (null, null) };
            if (any != null && !any.Any(Carried.ContainsKey)) return $"no {color} flare on you";
        }
        return null;
    }

    private static void AddZone(string id, Component holder)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (!Zones.TryGetValue(id, out var list)) Zones[id] = list = new();
        var spot = Measure(holder);
        if (!list.Any(p => Math.Abs(p.At.x - spot.At.x) + Math.Abs(p.At.z - spot.At.z) < 3 && Math.Abs(p.At.y - spot.At.y) < 2)) list.Add(spot);
    }

    /// <summary>The area you must stand in can lie metres away from the object that holds it.</summary>
    private static Spot Measure(Component holder)
    {
        var box = holder.GetComponent<BoxCollider>();
        if (box == null && holder is FlareShootDetectorZone) box = holder.GetComponentInChildren<BoxCollider>(true);
        if (box == null) return new(holder.transform.position);
        var (place, c, s) = (box.transform, box.center, box.size);
        var at = place.TransformPoint(c);
        var reach = 0f;  // half its height, also when it is tilted
        for (var i = 0; i < 4; i++)
        {
            var corner = place.TransformPoint(new Vector3 { x = c.x + s.x / 2 * (i < 2 ? 1 : -1), y = c.y + s.y / 2, z = c.z + s.z / 2 * (i % 2 == 0 ? 1 : -1) });
            reach = Math.Max(reach, Math.Abs(corner.y - at.y));
        }
        return new(at, -reach, reach);
    }

    private static void FindExits(GameWorld world, Player me)
    {
        try
        {
            var controller = world.ExfiltrationController;
            if (controller == null)
            {
                Plugin.Logger.LogInfo("No extracts on this map");
                return;
            }
            if (me.Side == EPlayerSide.Savage)
            {
                foreach (var point in controller.ScavExfiltrationPoints)
                    if (point != null && point.EligibleIds != null && point.EligibleIds.Contains(me.ProfileId)) AddExit(point);
            }
            else
            {
                foreach (var point in controller.EligiblePoints(me.Profile))
                    if (point != null) AddExit(point);
            }
        }
        catch (Exception ex) { LogOnce("reading the extracts", ex); }
        Plugin.Logger.LogInfo($"{Exits.Count} extracts: {string.Join(", ", Exits.Select(e => $"{e.Name} [{e.Exit.Status}]"))}");
    }

    private static void AddExit(ExfiltrationPoint point)
    {
        var (at, spot) = (point.transform.position, Measure(point));
        Exits.Add(new Marker { Name = Text(point.Settings?.Name) ?? "Extract", Position = at, Below = spot.At.y + spot.Below - at.y, Above = spot.At.y + spot.Above - at.y, Icon = Icon.Exit, Exit = point });
    }

    /// <summary>
    /// Things a story step asks for that the game doesn't count as task items: documents and tapes (added as the steps are read),
    /// and the two keycards that only lie on the icebreaker. Ordinary loot is left out on purpose, or this would be a loot radar.
    /// </summary>
    private static readonly HashSet<string> StoryItems = new() { "69bb3e54d6c67f6265004ab9", "69bb3f278af9f360ee010a7a" };

    private static void AddQuestItem(LootItem loot)
    {
        var item = loot == null ? null : loot.Item;
        if (item == null) return;
        var id = item.StringTemplateId;
        if (!item.QuestItem && !StoryItems.Contains(id)) return;
        if (!QuestItems.TryGetValue(id, out var list)) QuestItems[id] = list = new();
        list.Add(loot);
    }

    private static readonly Dictionary<string, int> AtHome = new();

    private static float _nextLook;

    /// <summary>
    /// Counts your task items while you are in the menu. The game never saves that such an item was found, it looks for the item,
    /// and in a raid the ones kept at home are gone from what it can see. So it would send you to the same one every raid.
    /// </summary>
    internal static void RememberHome(float now)
    {
        if (now < _nextLook) return;
        _nextLook = now + 3;
        try
        {
            var inventory = SPTushonka.Reflection.Utils.PatchConstants.BackEndSession?.Profile?.Inventory;
            if (inventory?.QuestStashItems == null) return;
            var kept = new Il2CppSystem.Collections.Generic.List<Item>();
            ItemExtensions.GetAllItemsFromCollectionNonAlloc(inventory.QuestStashItems, kept);
            var any = false;
            for (var i = 0; i < kept.Count; i++) any |= kept[i] is { QuestItem: true };
            // Nothing there also happens when a raid is loading; what was seen before still counts then.
            if (!any && AtHome.Count > 0) return;
            if (inventory.QuestRaidItems != null) ItemExtensions.GetAllItemsFromCollectionNonAlloc(inventory.QuestRaidItems, kept);
            AtHome.Clear();
            var seen = new HashSet<string>();
            for (var i = 0; i < kept.Count; i++)
            {
                if (kept[i] is not { QuestItem: true } item || !seen.Add(item.Id)) continue;
                AtHome.TryGetValue(item.StringTemplateId, out var n);
                AtHome[item.StringTemplateId] = n + item.StackObjectsCount;
            }
        }
        catch (Exception ex) { LogOnce("reading your task items", ex); }
    }

    /// <summary>True for a step to find a task item that you already found.</summary>
    private static bool HasItem(Condition condition)
    {
        if (condition.TryCast<ConditionFindItem>() is not { target: not null } find) return false;
        var have = 0;
        foreach (var id in find.target)
            if (id != null && AtHome.TryGetValue(id, out var n)) have += n;
        return have >= Math.Max(1, (int)condition.value);
    }

    private static readonly Dictionary<string, (int All, int FoundInRaid)> Carried = new();
    private static bool _carryKnown;

    /// <summary>Counts what is on you, task items included.</summary>
    private static void Carry(Player me)
    {
        _carryKnown = false;
        Carried.Clear();
        if (!Plugin.NeedItems.Value) return;
        var items = new Il2CppSystem.Collections.Generic.List<Item>();
        foreach (var where in new[] { EPlayerItems.Equipment, EPlayerItems.QuestItems })
        {
            items.Clear();
            // The game's QuestItems means both task item tabs, also the one in the stash. Only what is on you can be placed.
            if (where == EPlayerItems.QuestItems && me.Profile.Inventory.QuestRaidItems is { } onYou) ItemExtensions.GetAllItemsFromCollectionNonAlloc(onYou, items);
            else me.Profile.Inventory.GetPlayerItemsNonAlloc(items, where);
            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null) continue;
                var id = item.StringTemplateId;
                Carried.TryGetValue(id, out var had);
                int n = item.StackObjectsCount;
                Carried[id] = (had.All + n, had.FoundInRaid + (item.SpawnedInSession ? n : 0));
            }
        }
        _carryKnown = true;
    }

    /// <summary>True for a step that places something you don't have on you.</summary>
    private static bool LacksItem(Condition condition)
    {
        if (!_carryKnown || condition.TryCast<ConditionPlaceBeacon>() == null && condition.TryCast<ConditionLeaveItemAtLocation>() == null) return false;
        var wanted = condition.TryCast<ConditionMultipleTargets>()?.target;
        if (wanted == null || wanted.Length == 0) return false;
        var found = condition.TryCast<ConditionItem>()?.onlyFoundInRaid ?? false;
        var have = 0;
        foreach (var id in wanted)
            if (id != null && Carried.TryGetValue(id, out var n)) have += found ? n.FoundInRaid : n.All;
        return have < Math.Max(1, (int)condition.value);
    }

    /// <summary>True for a step with a document or tape you have on you already. It counts once you have opened it.</summary>
    private static bool ToRead(Condition condition) =>
        _carryKnown && condition.TryCast<ConditionCompletableItem>() is { target: not null } read && Carried.ContainsKey(read.target);

    private static void AddQuest(Quest quest, Player me)
    {
        if (quest == null || quest.QuestStatus != EQuestStatus.Started) return;
        var template = quest.Template;
        if (template == null) return;
        // Secret triggers that start the story's next part. They aren't in the task list, so they'd look like stray markers.
        var secret = quest._invisibleOnClient || template.IsInvisible;
        if ((template.PlayerGroup == EPlayerGroup.Scav) != (me.Side == EPlayerSide.Savage)) return;
        var all = template.Conditions;
        if (all == null || !all.TryGetValue(EQuestStatus.AvailableForFinish, out var collection) || collection == null) return;

        var conditions = collection.List;
        var moot = new HashSet<string>();  // steps that only lead up to one already done
        for (var i = 0; i < conditions.Count; i++)
        {
            var children = conditions[i]?.ChildConditions?.List;
            if (children == null || children.Count == 0 || !quest.IsConditionDone(conditions[i])) continue;
            for (var j = 0; j < children.Count; j++)
                if (children[j] != null) moot.Add(children[j].id.ToString());
        }
        for (var i = 0; i < conditions.Count; i++)
        {
            var condition = conditions[i];
            if (condition == null) continue;
            var places = Places(condition, me, out var icon);
            if (places.Count == 0 || quest.IsConditionDone(condition)) continue;
            var step = condition.id.ToString();
            var why = secret ? "secret" : moot.Contains(step) ? "no longer needed" : !quest.CheckVisibilityStatus(condition) ? "needs an earlier step" : LacksItem(condition) ? "item not on you" : ToRead(condition) ? "on you, open it to read it" : HasItem(condition) ? "you already have it" : null;
            if (why != null)
            {
                Skipped.Add($"{template.Id}/{step} ({why})");
                continue;
            }
            var name = QuestName(quest, template, condition);
            var missing = LacksFlare(condition);
            foreach (var place in places)
            {
                // One spot often has several steps, such as finding a thing and then marking it. Two things to place are two spots.
                if (_found.Any(m => m.Name == name && Near(m.Position, place.At) && !(icon == Icon.Place && m.Icon == Icon.Place && m.Step != step))) continue;
                _found.Add(new Marker { Name = name, Position = place.At, Below = place.Below, Above = place.Above, Icon = icon, Story = template.IsMainQuest, Note = $"{template.Id}/{step}{(missing == null ? "" : ", " + missing)}", Step = step, Missing = missing });
            }
        }
    }

    private static bool Near(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
        return x * x + z * z < 15 * 15 && Math.Abs(y) < 5;
    }

    private static List<Spot> Places(Condition condition, Player me, out Icon icon)
    {
        icon = Icon.Pin;
        var found = new List<Spot>();
        if (condition.TryCast<ConditionFindItem>() is { } find)
        {
            icon = Icon.Item;
            if (find.target == null) return found;
            foreach (var id in find.target)
                if (id != null && QuestItems.TryGetValue(id, out var items))
                    foreach (var item in items)
                        if (item != null && (!item.Item.QuestItem || item.IsValidForProfile(me.ProfileId))) found.Add(new(item.transform.position));
        }
        else if (condition.TryCast<ConditionCompletableItem>() is { target: not null } read)
        {
            icon = Icon.Item;
            StoryItems.Add(read.target);  // looked for from the next round on
            if (QuestItems.TryGetValue(read.target, out var items))
                foreach (var item in items)
                    if (item != null && (!item.Item.QuestItem || item.IsValidForProfile(me.ProfileId))) found.Add(new(item.transform.position));
        }
        else if (condition.TryCast<ConditionVisitPlace>() is { } go) Add(found, go.target);
        else if (condition.TryCast<ConditionLocationTrigger>() is { target.Length: > 3 } use) Add(found, use.target);  // one is only called "1", and so are other zones
        else if (condition.TryCast<ConditionZone>() is { } zone)
        {
            icon = Icon.Place;
            AddAll(found, zone.zoneIds);
        }
        else if (condition.TryCast<ConditionCounterCreator>() is { } counter)
        {
            var list = counter.Conditions?.List;
            // Several maps can have a zone of the same name, so a step that names its maps only counts there.
            for (var i = 0; list != null && i < list.Count; i++)
                if (list[i]?.TryCast<ConditionLocation>()?.target is { Length: > 0 } maps && !string.IsNullOrEmpty(_map) && !maps.Any(m => string.Equals(m, _map, StringComparison.OrdinalIgnoreCase)))
                    return found;
            for (var i = 0; list != null && i < list.Count; i++)
            {
                var part = list[i];
                if (part == null) continue;
                if (part.TryCast<ConditionKills>() != null) icon = Icon.Kill;
                if (part.TryCast<ConditionVisitPlace>() is { } visit) Add(found, visit.target);
                else if (part.TryCast<ConditionInZone>() is { } inZone) AddAll(found, inZone.zoneIds);
                else if (part.TryCast<ConditionLaunchFlare>() is { } flare) Add(found, flare.zoneID);
            }
        }
        else if (condition.TryCast<ConditionSearchAndDestroy>() is { target: not null } shoot)
        {
            icon = Icon.Kill;
            foreach (var id in shoot.target)
                if (id != null && Targets.TryGetValue(id, out var target) && target != null && !target._isBroken) found.Add(new(target.transform.position));
        }
        if (found.Count == 0 && Switches.TryGetValue(condition.id.ToString(), out var devices)) found.AddRange(devices);
        return found;
    }

    private static void AddAll(List<Spot> found, IEnumerable<string> ids)
    {
        if (ids == null) return;
        foreach (var id in ids) Add(found, id);
    }

    private static void Add(List<Spot> found, string id)
    {
        if (!string.IsNullOrEmpty(id) && Zones.TryGetValue(id, out var places)) found.AddRange(places);
    }

    private static string QuestName(Quest quest, QuestTemplate template, Condition condition)
    {
        var id = template.Id;
        if (!NameCache.TryGetValue(id, out var name)) NameCache[id] = name = Text(id + " name") ?? "";
        if (name.Length > 0) return name;
        var key = condition.id.ToString();  // story steps have no name of their own
        if (!NameCache.TryGetValue(key, out name)) NameCache[key] = name = Text(key) ?? (template.IsMainQuest && !string.IsNullOrWhiteSpace(quest.Name) ? quest.Name : "Task");
        return name;
    }

    /// <summary>Text in the game's language; null if it has none.</summary>
    internal static string Text(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        var text = LocalizationExtensions.Localized(key, EStringCase.None);
        var missing = text == key && key.Length >= 24 && key.Take(24).All(Uri.IsHexDigit);
        if (string.IsNullOrWhiteSpace(text) || missing) return null;
        return text.Length > 60 ? text.Substring(0, 59) + "..." : text;
    }

    private static void LogOnce(string where, Exception ex)
    {
        if (LoggedErrors.Add(where)) Plugin.Logger.LogError($"Error {where} (repeats aren't logged): {ex}");
    }
}
