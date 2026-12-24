using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.Interactive;
using EFT.Quests;
using UnityEngine;

namespace RaidHUD;

internal class Marker
{
    internal string Name, Note;
    internal Icon Icon;
    internal bool Story;
    internal Vector3 Position;
    internal ExfiltrationPoint Exit;   // null for a task
    internal float Distance;
}

/// <summary>Where the tasks and extracts are. Looks through them a few at a time, so it never causes a hitch.</summary>
internal static class Objectives
{
    private const int LootPerFrame = 25, QuestsPerFrame = 2, MaxTasks = 40;
    private const float Pause = 2f;

    internal static List<Marker> Tasks = new();
    internal static readonly List<Marker> Exits = new();

    private static readonly Dictionary<string, List<Vector3>> Zones = new();
    private static readonly Dictionary<string, string> NameCache = new();
    private static readonly Dictionary<string, List<LootItem>> QuestItems = new();
    private static readonly HashSet<string> LoggedErrors = new(), Skipped = new();
    private static List<Marker> _found = new();
    private static bool _ready;
    private static int _stage, _index;
    private static float _resumeAt;
    private static string _lastLog;

    internal static void Clear()
    {
        Tasks = new();
        _found = new();
        Exits.Clear();
        Zones.Clear();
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
        }
        if (now < _resumeAt) return;

        if (_stage == 0)
        {
            var loot = world.LootItems?._iteration;
            var end = loot == null ? 0 : Math.Min(loot.Count, _index + LootPerFrame);
            for (; _index < end; _index++) AddQuestItem(loot[_index]);
            if (loot != null && _index < loot.Count) return;
            (_stage, _index) = (1, 0);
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
            foreach (var m in _found.Where(m => m.Story))
                Plugin.Logger.LogInfo($"  Story: {m.Name}, {m.Icon} at {m.Position.x:0},{m.Position.y:0},{m.Position.z:0}, {m.Note}");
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
                var id = trigger.Id;
                if (string.IsNullOrEmpty(id)) continue;
                if (!Zones.TryGetValue(id, out var list)) Zones[id] = list = new();
                var at = trigger.transform.position;
                if (!list.Any(p => Math.Abs(p.x - at.x) + Math.Abs(p.z - at.z) < 3)) list.Add(at);
            }
        }
        catch (Exception ex) { LogOnce("finding task zones", ex); }
        Plugin.Logger.LogInfo($"{Zones.Count} task zones on this map");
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

    private static void AddExit(ExfiltrationPoint point) =>
        Exits.Add(new Marker { Name = Text(point.Settings?.Name) ?? "Extract", Position = point.transform.position, Icon = Icon.Exit, Exit = point });

    private static void AddQuestItem(LootItem loot)
    {
        var item = loot == null ? null : loot.Item;
        if (item == null || !item.QuestItem) return;
        var id = item.StringTemplateId;
        if (!QuestItems.TryGetValue(id, out var list)) QuestItems[id] = list = new();
        list.Add(loot);
    }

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
            var why = secret ? "secret" : moot.Contains(step) ? "no longer needed" : !quest.CheckVisibilityStatus(condition) ? "needs an earlier step" : null;
            if (why != null)
            {
                Skipped.Add($"{template.Id}/{step} ({why})");
                continue;
            }
            var name = QuestName(quest, template, condition);
            foreach (var place in places)
            {
                // One spot often has several steps, such as finding a thing and then marking it.
                if (_found.Any(m => m.Name == name && Near(m.Position, place))) continue;
                _found.Add(new Marker { Name = name, Position = place, Icon = icon, Story = template.IsMainQuest, Note = $"{template.Id}/{step}" });
            }
        }
    }

    private static bool Near(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x, y = a.y - b.y, z = a.z - b.z;
        return x * x + z * z < 15 * 15 && Math.Abs(y) < 5;
    }

    private static List<Vector3> Places(Condition condition, Player me, out Icon icon)
    {
        icon = Icon.Pin;
        var found = new List<Vector3>();
        if (condition.TryCast<ConditionFindItem>() is { } find)
        {
            icon = Icon.Item;
            if (find.target == null) return found;
            foreach (var id in find.target)
                if (id != null && QuestItems.TryGetValue(id, out var items))
                    foreach (var item in items)
                        if (item != null && item.IsValidForProfile(me.ProfileId)) found.Add(item.transform.position);
        }
        else if (condition.TryCast<ConditionZone>() is { } zone)
        {
            icon = Icon.Place;
            AddAll(found, zone.zoneIds);
        }
        else if (condition.TryCast<ConditionCounterCreator>() is { } counter)
        {
            var list = counter.Conditions?.List;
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
        return found;
    }

    private static void AddAll(List<Vector3> found, IEnumerable<string> ids)
    {
        if (ids == null) return;
        foreach (var id in ids) Add(found, id);
    }

    private static void Add(List<Vector3> found, string id)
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
