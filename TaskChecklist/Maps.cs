using System;
using System.Collections.Generic;
using System.IO;
using EFT.Interactive;
using UnityEngine;

namespace TaskChecklist;

/// <summary>Which map a task or a task zone belongs to.</summary>
internal static class Maps
{
    // Maps with a second version count as one: a Factory task can be done by day or night.
    private static readonly Dictionary<string, string> ByInternalName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bigmap"] = "customs", ["factory4_day"] = "factory", ["factory4_night"] = "factory", ["Sandbox"] = "groundzero", ["Sandbox_high"] = "groundzero",
        ["Sandbox_start"] = "groundzero", ["Woods"] = "woods", ["Lighthouse"] = "lighthouse", ["Shoreline"] = "shoreline", ["RezervBase"] = "reserve",
        ["Interchange"] = "interchange", ["TarkovStreets"] = "streets", ["laboratory"] = "lab", ["Labyrinth"] = "labyrinth", ["Icebreaker"] = "icebreaker", ["Terminal"] = "terminal",
    };
    private static readonly Dictionary<string, string> ById = new()
    {
        ["56f40101d2720b2a4d8b45d6"] = "customs", ["55f2d3fd4bdc2d5f408b4567"] = "factory", ["59fc81d786f774390775787e"] = "factory",
        ["653e6760052c01c1c805532f"] = "groundzero", ["65b8d6f5cdde2479cb2a3125"] = "groundzero", ["68236e8153654e8c1200798a"] = "groundzero",
        ["5704e3c2d2720bac5b8b4567"] = "woods", ["5704e4dad2720bb55b8b4567"] = "lighthouse", ["5704e554d2720bac5b8b456e"] = "shoreline",
        ["5704e5fad2720bc05b8b4567"] = "reserve", ["5714dbc024597771384a510d"] = "interchange", ["5714dc692459777137212e12"] = "streets",
        ["5b0fc42d86f7744a585f9105"] = "lab", ["6733700029c367a3d40b02af"] = "labyrinth", ["69af492a4819ea4ba10a69c5"] = "icebreaker", ["65cc8f81a9aac3e77d0cfd3e"] = "terminal",
    };
    // Many zone names say their map, some in the makers' own spelling.
    private static readonly (string Part, string Map)[] Hints =
    {
        ("customs", "customs"), ("wood", "woods"), ("shoreline", "shoreline"), ("factory", "factory"), ("rezerv", "reserve"), ("reserve", "reserve"),
        ("lighthouse", "lighthouse"), ("streets", "streets"), ("interchange", "interchange"), ("sandbox", "groundzero"),
    };
    private static readonly Dictionary<string, string> Learned = new(), BuiltIn = new();

    internal static string OfId(string id) => id == null ? null : ById.TryGetValue(id, out var map) ? map : id;

    /// <summary>The map a zone is on; null if nobody knows yet. Zones seen in a raid count over guesses from the name.</summary>
    internal static string OfZone(string zone)
    {
        if (string.IsNullOrEmpty(zone)) return null;
        if (Learned.TryGetValue(zone, out var map) || BuiltIn.TryGetValue(zone, out map)) return map;
        foreach (var (part, hint) in Hints)
            if (zone.Contains(part, StringComparison.OrdinalIgnoreCase)) return hint;
        return null;
    }

    internal static void Load()
    {
        foreach (var (map, zones) in Zones.ByMap)
            foreach (var zone in zones) BuiltIn[zone] = map;
        try
        {
            if (!File.Exists(Plugin.ZoneFile)) return;
            foreach (var line in File.ReadAllLines(Plugin.ZoneFile))
            {
                var at = line.IndexOf('\t');
                if (at > 0) Learned[line[(at + 1)..]] = line[..at];
            }
            Plugin.Logger.LogInfo($"{Learned.Count} task zones known from earlier raids");
        }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Couldn't read the known task zones: {ex.Message}"); }
    }

    /// <summary>Remembers this map's task zones, once per raid.</summary>
    internal static void Learn(string location)
    {
        if (location == null || !ByInternalName.TryGetValue(location, out var map))
        {
            Plugin.Logger.LogInfo($"Not learning task zones on '{location}'");
            return;
        }
        var added = 0;
        foreach (var trigger in UnityEngine.Object.FindObjectsByType<TriggerWithId>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var id = trigger.Id;
            if (!string.IsNullOrEmpty(id) && Learned.TryAdd(id, map)) added++;
        }
        Plugin.Logger.LogInfo($"Learned {added} new task zones on {map}");
        if (added == 0) return;
        var lines = new List<string>();
        foreach (var (zone, on) in Learned) lines.Add($"{on}\t{zone}");
        try { File.WriteAllLines(Plugin.ZoneFile, lines); }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Couldn't save the known task zones: {ex.Message}"); }
    }
}
