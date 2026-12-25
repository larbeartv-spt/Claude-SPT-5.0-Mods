using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;

namespace TaskChecklist;

/// <summary>One line of the list. With an item to get, it has buttons for that item.</summary>
internal record Row(string Text, Need Need = null);

/// <summary>One kind of item to bring.</summary>
internal class Need
{
    internal string[] Items;  // any one of these will do
    internal string Key;
    internal bool FoundInRaid, TaskItem;  // TaskItem: only exists for the task, never for sale
    internal int Count, OnYou, InStash, Stuck;  // Stuck: fitted to a weapon or locked, so not taken for you
    internal List<(Offer Offer, int Count)> Buying = new();  // where to buy what is missing
    internal readonly List<string> Tasks = new();

    internal int ToTake => Math.Clamp(Count - OnYou, 0, InStash);
    internal int ToBuy => FoundInRaid || TaskItem ? 0 : Math.Max(0, Count - OnYou - InStash - Stuck);  // bought items never count as found in raid
    internal bool Takes(Item item) => Items.Contains(item.StringTemplateId) && (!FoundInRaid || item.SpawnedInSession);
}

/// <summary>Compares what your tasks need with what you have.</summary>
internal static class Checklist
{
    private class Owned { internal int OnYou, OnYouFound, Stash, StashFound, Stuck, StuckFound; }

    /// <summary>What the picked map needs.</summary>
    internal static readonly List<Need> Here = new();
    /// <summary>The same, and what goes somewhere the mod has no map for.</summary>
    internal static readonly List<Need> All = new();
    private static Profile _profile;

    /// <summary>Lies free in the stash or a case there.</summary>
    internal static bool IsLoose(Item item) =>
        item.PinLockState != EItemPinLockState.Locked && item.Parent?.Container?.TryCast<Grid>() != null && !ItemManipulator.HasLockedContent(item, out _);

    /// <summary>Looks again at what you have, for the same list.</summary>
    internal static void Recount()
    {
        var owned = Count(_profile);
        foreach (var need in All) Fill(need, owned);
    }

    private const string Good = "#97C45A", Warn = "#F2D94D", Bad = "#E34A4A", Dim = "#B0B0AA";

    internal static (string Title, List<Row> Rows) Make(Profile profile, JsonType.LocationSettings.Location location)
    {
        var map = Maps.OfId(location._Id);
        var here = new Dictionary<string, Need>();
        var unsure = new Dictionary<string, Need>();
        int started = 0, failed = 0;
        var tasks = profile.QuestsData;
        for (var i = 0; tasks != null && i < tasks.Count; i++)
        {
            var data = tasks[i];
            if (data == null || data.Status != EQuestStatus.Started) continue;
            started++;
            try { AddTask(data, map, here, unsure); }
            catch (Exception ex) { if (failed++ == 0) Plugin.Logger.LogError($"Couldn't read task {data.Id}: {ex}"); }
        }
        var owned = Count(profile);
        foreach (var need in here.Values.Concat(unsure.Values)) Fill(need, owned);
        _profile = profile;
        Here.Clear();
        Here.AddRange(here.Values);
        All.Clear();
        All.AddRange(here.Values.Concat(unsure.Values));

        var name = Text(location._Id + " Name") ?? location.Name ?? "This map";
        Plugin.Logger.LogInfo($"{name} [{location.Id}, {map}]: {started} active tasks, {here.Count} kinds of item to place here, {unsure.Count} with no known map, {failed} unreadable");
        foreach (var need in All) Plugin.Logger.LogInfo($"  {(Here.Contains(need) ? "" : "(map unknown) ")}{ItemName(need)}: need {need.Count}, on you {need.OnYou}, stash {need.InStash} (+{need.Stuck} fitted or locked), found in raid {need.FoundInRaid}, buying {(need.Buying.Count == 0 ? "none" : string.Join(" + ", need.Buying.Select(b => $"{b.Count} from {b.Offer.Trader} at {b.Offer.Price:N0} {b.Offer.Money}")))}, for {string.Join(", ", need.Tasks)}");

        var text = new List<Row>();
        var left = Plugin.Most.Value;
        if (here.Count == 0) text.Add(new Row($"<color={Good}>Nothing to place here</color>"));
        else List(text, here.Values, ref left);
        if (Plugin.Unknown.Value && unsure.Count > 0 && left > 0)
        {
            text.Add(new Row($"<color={Dim}>Map not known:</color>"));
            List(text, unsure.Values, ref left);
        }
        var missing = here.Values.Count(n => n.OnYou < n.Count);
        return (missing == 0 ? $"{name}: ready" : $"{name}: {missing} to bring", text);
    }

    private static void AddTask(QuestStatusData data, string map, Dictionary<string, Need> here, Dictionary<string, Need> unsure)
    {
        var template = data.Template;
        if (template == null || template.IsInvisible || template.PlayerGroup == EPlayerGroup.Scav) return;
        var all = template.Conditions;
        if (all == null || !all.TryGetValue(EQuestStatus.AvailableForFinish, out var collection) || collection == null) return;
        var done = new HashSet<string>();
        if (data.CompletedConditions != null)
            foreach (var id in data.CompletedConditions) done.Add(id.ToString());

        var steps = collection.List;
        for (var i = 0; i < steps.Count; i++)  // steps that only lead up to one already done
        {
            var children = steps[i]?.ChildConditions?.List;
            if (children == null || !done.Contains(steps[i].id.ToString())) continue;
            for (var j = 0; j < children.Count; j++)
                if (children[j] != null) done.Add(children[j].id.ToString());
        }

        var taskMap = template.LocationId;
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step == null || done.Contains(step.id.ToString())) continue;
            if (step.TryCast<ConditionCounterCreator>() is { } counter)
            {
                AddFlare(counter, template, map, here, unsure);
                continue;
            }
            if (step.TryCast<ConditionPlaceBeacon>() == null && step.TryCast<ConditionLeaveItemAtLocation>() == null) continue;
            var items = step.TryCast<ConditionMultipleTargets>()?.target;
            if (items == null || items.Length == 0) continue;

            var on = string.IsNullOrEmpty(taskMap) || taskMap == "any" ? ZoneMap(step.TryCast<ConditionZone>()) : Maps.OfId(taskMap);
            if (on != null && on != map) continue;
            Add(on == null ? unsure : here, items.ToArray(), step.TryCast<ConditionItem>()?.onlyFoundInRaid ?? false, (int)step.value, template);
        }
    }

    private static void Add(Dictionary<string, Need> list, string[] ids, bool found, int count, QuestTemplate template)
    {
        var key = string.Join(",", ids.OrderBy(x => x)) + found;
        if (!list.TryGetValue(key, out var need)) list[key] = need = new Need { Key = key, Items = ids, FoundInRaid = found, TaskItem = IsTaskItem(ids[0]) };
        need.Count += Math.Max(1, count);
        var task = Text(template.Id + " name") ?? "Story";
        if (!need.Tasks.Contains(task)) need.Tasks.Add(task);
    }

    internal const string YellowFlare = "624c0b3340357b5f566e8766", RedFlare = "62178c4d4ecf221597654e3d";

    /// <summary>A step to launch a signal flare somewhere: one hand flare of the right color for each.</summary>
    private static void AddFlare(ConditionCounterCreator counter, QuestTemplate template, string map, Dictionary<string, Need> here, Dictionary<string, Need> unsure)
    {
        var parts = counter.Conditions?.List;
        for (var i = 0; parts != null && i < parts.Count; i++)
        {
            if (parts[i]?.TryCast<ConditionLaunchFlare>()?.zoneID is not { Length: > 0 } zone) continue;
            var on = Zones.Flares.TryGetValue(zone, out var known) ? known : Maps.OfZone(zone);
            if (on != null && on != map) continue;
            Add(on == null ? unsure : here, [Zones.RedFlares.Contains(zone) ? RedFlare : YellowFlare], false, (int)counter.value, template);
        }
    }

    private static bool IsTaskItem(string id)
        => Singleton<ItemFactory>.Instantiated && Singleton<ItemFactory>.Instance.ItemTemplates.TryGetValue(id, out var template) && template.QuestItem;

    private static string ZoneMap(ConditionZone zone)
    {
        var ids = zone?.zoneIds;
        for (var i = 0; ids != null && i < ids.Length; i++)
            if (Maps.OfZone(ids[i]) is { } map) return map;
        return null;
    }

    internal static List<Item> Items(Inventory inventory, EPlayerItems where)
    {
        var items = new Il2CppSystem.Collections.Generic.List<Item>();
        inventory.GetPlayerItemsNonAlloc(items, where);
        return ToList(items);
    }

    /// <summary>
    /// What is in one of the two task item tabs: on you, or in the stash. Only what is on you can be placed in a raid.
    /// The game's own EPlayerItems.QuestItems means both tabs together, so it can't tell them apart.
    /// </summary>
    internal static List<Item> TaskItems(Stash tab)
    {
        var items = new Il2CppSystem.Collections.Generic.List<Item>();
        if (tab == null) Plugin.Logger.LogWarning("A task item tab is missing");
        else ItemExtensions.GetAllItemsFromCollectionNonAlloc(tab, items);
        return ToList(items).Where(i => i.QuestItem).ToList();
    }

    private static List<Item> ToList(Il2CppSystem.Collections.Generic.List<Item> items)
    {
        var list = new List<Item>();
        for (var i = 0; i < items.Count; i++)
            if (items[i] != null) list.Add(items[i]);
        return list;
    }

    private static Dictionary<string, Owned> Count(Profile profile)
    {
        var owned = new Dictionary<string, Owned>();
        Add("On you", Items(profile.Inventory, EPlayerItems.Equipment), false);
        Add("Task items on you", TaskItems(profile.Inventory.QuestRaidItems), false);
        Add("Stash", Items(profile.Inventory, EPlayerItems.Stash), true);
        Add("Task items in the stash", TaskItems(profile.Inventory.QuestStashItems), true);
        return owned;

        void Add(string where, List<Item> items, bool stash)
        {
            Plugin.Logger.LogInfo($"{where}: {items.Count} items");
            foreach (var item in items)
            {
                var id = item.StringTemplateId;
                if (!owned.TryGetValue(id, out var o)) owned[id] = o = new Owned();
                int n = item.StackObjectsCount, found = item.SpawnedInSession ? n : 0;
                if (stash && !IsLoose(item)) (o.Stuck, o.StuckFound) = (o.Stuck + n, o.StuckFound + found);
                else if (stash) (o.Stash, o.StashFound) = (o.Stash + n, o.StashFound + found);
                else (o.OnYou, o.OnYouFound) = (o.OnYou + n, o.OnYouFound + found);
            }
        }
    }

    private static void Fill(Need need, Dictionary<string, Owned> owned)
    {
        (need.OnYou, need.InStash, need.Stuck) = (0, 0, 0);
        foreach (var id in need.Items)
        {
            if (!owned.TryGetValue(id, out var o)) continue;
            need.OnYou += need.FoundInRaid ? o.OnYouFound : o.OnYou;
            need.InStash += need.FoundInRaid ? o.StashFound : o.Stash;
            need.Stuck += need.FoundInRaid ? o.StuckFound : o.Stuck;
        }
        need.Buying = need.ToBuy > 0 ? Offers.Plan(need.Items, need.ToBuy) : new();
    }

    /// <summary>One line for each item still to get. What you already carry is one line together.</summary>
    private static void List(List<Row> text, IEnumerable<Need> needs, ref int left)
    {
        var all = needs.OrderBy(ItemName).ToList();
        var open = all.Where(n => n.OnYou < n.Count).OrderBy(n => n.ToTake < n.Count - n.OnYou).ToList();
        foreach (var need in open.Take(left))
        {
            var missing = need.Count - need.OnYou - need.InStash;
            var (color, state) = missing <= 0 ? need.TaskItem ? (Bad, "task item, still in stash") : (Warn, "in stash")
                : need.Stuck > 0 ? (Warn, "in stash, fitted or locked")
                : (Bad, (need.InStash > 0 ? $"{need.InStash} in stash, " : "") + Source(need));
            var count = need.Count > 1 ? $" {need.OnYou}/{need.Count}" : "";
            var line = $"{ItemName(need)}{count}  <color={color}>{state}</color>";
            if (Plugin.TaskNames.Value) line += $"  <size=75%><color={Dim}>{string.Join(", ", need.Tasks.Take(2))}{(need.Tasks.Count > 2 ? $" +{need.Tasks.Count - 2}" : "")}</color></size>";
            text.Add(new Row(line, need));
        }
        if (open.Count > left) text.Add(new Row($"<color={Dim}>and {open.Count - left} more</color>"));
        left = Math.Max(0, left - open.Count);
        if (all.Count > open.Count) text.Add(new Row($"<color={Good}>On you: {string.Join(", ", all.Except(open).Select(ShortName))}</color>"));
    }

    private static string Source(Need need)
    {
        if (need.TaskItem) return "task item, not for sale";
        if (need.FoundInRaid) return "must be found in raid";
        var usedUp = Offers.UsedUp(need.Items);
        if (need.Buying.Count == 0) return Offers.Loading || Flea.Loading ? "looking for offers..." : Flea.NoAnswer(need.Items) ? "the flea market didn't answer" : usedUp ?? "nobody sells it now";
        var cost = string.Join(" + ", need.Buying.GroupBy(b => b.Offer.Money).Select(g => Offers.Sum(g.Key, g.Sum(b => b.Offer.Cost(b.Count)))));
        var count = need.Buying.Sum(b => b.Count);
        return $"{string.Join(" and ", need.Buying.Select(b => b.Offer.Trader).Distinct())} {cost}{(count < need.ToBuy ? $" for {count}{(usedUp == null ? "" : $", {usedUp}")}" : "")}";
    }

    private static string ShortName(Need need)
    {
        var name = Text(need.Items[0] + " ShortName") ?? ItemName(need);
        return need.Count > 1 ? $"{name} x{need.Count}" : name;
    }

    internal static string ItemName(Need need)
    {
        var name = Text(need.Items[0] + " Name") ?? "Unknown item";
        return need.Items.Length > 1 ? name + " (or similar)" : name;
    }

    /// <summary>Text in the game's language; null if it has none.</summary>
    private static string Text(string key)
    {
        var text = LocalizationExtensions.Localized(key, EStringCase.None);
        if (string.IsNullOrWhiteSpace(text) || text == key) return null;
        return text.Length > 38 ? text[..36].TrimEnd() + "..." : text;
    }
}
