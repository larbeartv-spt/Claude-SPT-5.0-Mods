// PMC Gear for SPT 5.0: PMCs carry a proper main gun, ammo about as good as yours, and rarely a pistol on top.
// It only changes the copy of the gear list the server makes for each bot, never SPT's own data or your profile.

using System.Reflection;
using System.Text.Json.Serialization;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace PmcGear;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.larbeartv.pmcgear";
    public string Name { get; init; } = "PMC Gear";
    public string Author { get; init; } = "larbeartv-spt";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.0.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; }
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; } = false;
}

public class Settings
{
    [JsonPropertyName("sidearmChance")] public double SidearmChance { get; set; } = 10;
    [JsonPropertyName("sidearmChanceWhenYouCarryOne")] public double SidearmChanceMatched { get; set; } = 35;
    [JsonPropertyName("matchYourAmmo")] public bool Match { get; set; } = true;
    [JsonPropertyName("lowestPenetration")] public double Lowest { get; set; } = 35;
    [JsonPropertyName("highestPenetration")] public double Highest { get; set; } = 55;
    [JsonPropertyName("spread")] public double Spread { get; set; } = 6;
    [JsonPropertyName("lowLevelPenalty")] public double LowLevelPenalty { get; set; } = 8;
    [JsonPropertyName("smgWeight")] public double Smg { get; set; } = 0.35;
    [JsonPropertyName("shotgunWeight")] public double Shotgun { get; set; } = 0.2;
    [JsonPropertyName("logEveryPmc")] public bool LogAll { get; set; }
}

[Injectable(TypePriority = OnLoadOrder.TraderRegistration + 1)]
public class PmcGearMod(ISptLogger<PmcGearMod> logger, ModHelper modHelper, ProfileHelper profileHelper, TemplateTable templates, BotTable bots) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var folder = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        var settings = modHelper.GetJsonDataFromFile<Settings>(folder, "config.json") ?? new Settings();
        Gear.Set(settings, templates.Items, bots, profileHelper, text => logger.Info($"[PMC Gear] {text}"), text => logger.Error($"[PMC Gear] {text}"));
        new BuildPatch().Enable();
        logger.Info($"[PMC Gear] Ready, {Gear.Calibers} calibers known");
        return Task.CompletedTask;
    }
}

/// <summary>Runs just before the server equips a bot from its own copy of the gear list.</summary>
public class BuildPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod() =>
        typeof(BotGenerator).GetMethod("GenerateBot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, BotType botJsonTemplate, BotGenerationDetails botGenerationDetails)
    {
        // A PMC with SPT's normal gear is better than no PMC.
        try { Gear.Improve(sessionId, botJsonTemplate, botGenerationDetails); }
        catch (Exception ex) { Gear.Fail(ex); }
    }
}

public static class Gear
{
    private const string SmgClass = "5447b5e04bdc2d62278b4567", ShotgunClass = "5447b6094bdc2dc3278b4567";

    private record Loadout(double? Penetration, bool Sidearm, HashSet<string> Classes);

    private static Settings _s = new();
    private static Dictionary<MongoId, TemplateItem> _items = [];
    private static ProfileHelper _profiles = null!;
    private static Action<string> _log = _ => { }, _error = _ => { };
    private static readonly Dictionary<string, Dictionary<MongoId, double>> Rounds = [];  // caliber -> round -> penetration
    private static string? _said;
    private static int _failed;

    internal static int Calibers => Rounds.Count;

    internal static void Set(Settings s, Dictionary<MongoId, TemplateItem> items, BotTable bots, ProfileHelper profiles, Action<string> log, Action<string> error)
    {
        (_s, _items, _profiles, _log, _error) = (s, items, profiles, log, error);
        Rounds.Clear();
        // Every round SPT gives to PMCs of any kind. Nothing else, so no event or broken ammo gets in.
        foreach (var name in new[] { "pmcbear", "pmcusec" })
        {
            if (!bots.Types.TryGetValue(name, out var type) || type is null) continue;
            Learn(type.BotInventory);
            foreach (var variant in type.DifficultyVariants?.Values ?? Enumerable.Empty<BotTypeVariant>()) Learn(variant.BotInventory);
        }
    }

    private static void Learn(BotTypeInventory? inventory)
    {
        foreach (var (caliber, pool) in inventory?.Ammo ?? [])
        {
            if (!Rounds.TryGetValue(caliber, out var known)) Rounds[caliber] = known = [];
            foreach (var (round, weight) in pool)
                if (weight > 0 && Penetration(round) is { } p) known[round] = p;
        }
    }

    private static double? Penetration(MongoId tpl) => _items.TryGetValue(tpl, out var item) ? item.Properties?.PenetrationPower : null;

    internal static void Fail(Exception ex)
    {
        if (Interlocked.Increment(ref _failed) <= 3) _error($"Couldn't improve a PMC, they keep SPT's gear: {ex}");
    }

    internal static void Improve(MongoId sessionId, BotType bot, BotGenerationDetails details)
    {
        if (!details.IsPmc || details.IsPlayerScav || bot?.BotInventory is null) return;
        var you = Read(sessionId);

        var target = Math.Clamp(_s.Match ? you.Penetration ?? _s.Lowest : _s.Lowest, _s.Lowest, Math.Max(_s.Lowest, _s.Highest));
        if (details.BotDifficulty == "easy") target -= _s.LowLevelPenalty;  // levels 1 to 20
        var sidearm = you.Sidearm ? _s.SidearmChanceMatched : _s.SidearmChance;

        if (bot.BotChances?.EquipmentChances is { } chances && chances.TryGetValue("Holster", out var usual)) chances["Holster"] = Math.Min(usual, sidearm);

        foreach (var (caliber, pool) in bot.BotInventory.Ammo ?? [])
        {
            if (!Rounds.TryGetValue(caliber, out var known) || known.Count == 0) continue;
            // Rounds near the target are likely, ones far from it are not. If a caliber has nothing near it, its closest rounds win.
            var closest = known.Values.Min(p => Math.Abs(p - target));
            pool.Clear();
            foreach (var (round, p) in known)
            {
                var off = (Math.Abs(p - target) - closest) / Math.Max(1, _s.Spread);
                var weight = Math.Round(100 * Math.Exp(-off * off));
                if (weight >= 1) pool[round] = weight;
            }
        }

        if (bot.BotInventory.Equipment.TryGetValue(EquipmentSlots.FirstPrimaryWeapon, out var guns))
            foreach (var gun in guns.Keys.ToList())
            {
                var kind = Class(gun);
                if (kind is null || you.Classes.Contains(kind)) continue;  // you carry one, so may they
                guns[gun] *= kind == SmgClass ? _s.Smg : kind == ShotgunClass ? _s.Shotgun : 1;
            }

        var text = $"You: ammo penetration {(you.Penetration is { } y ? y.ToString("0") : "unknown")}, sidearm {(you.Sidearm ? "yes" : "no")}. PMCs: around {target:0}, sidearm chance {sidearm:0}%";
        if (_s.LogAll) _log($"{details.Role} {details.BotDifficulty}: {text}");
        else if (details.BotDifficulty != "easy" && Interlocked.Exchange(ref _said, text) != text) _log(text);
    }

    private static string? Class(MongoId tpl) => _items.TryGetValue(tpl, out var item) ? item.Parent.ToString() : null;

    /// <summary>What you carry: the rounds loaded in your main guns, or loose in your gear if those are empty.</summary>
    private static Loadout Read(MongoId sessionId)
    {
        var inventory = _profiles.GetPmcProfile(sessionId)?.Inventory;
        var all = inventory?.Items;
        if (all is null || inventory!.Equipment is null) return new(null, false, []);
        var root = inventory.Equipment.Value.ToString();
        var worn = all.Where(i => i.ParentId == root).ToList();
        var guns = worn.Where(i => i.SlotId is "FirstPrimaryWeapon" or "SecondPrimaryWeapon").ToList();
        var children = all.Where(i => i.ParentId is not null).ToLookup(i => i.ParentId!);

        var pen = Average(guns, children) ?? Average(worn.Where(i => i.SlotId is "TacticalVest" or "Backpack" or "Pockets" or "SecuredContainer"), children);
        return new(pen, worn.Any(i => i.SlotId == "Holster"), guns.Select(g => Class(g.Template)).OfType<string>().ToHashSet());
    }

    private static double? Average(IEnumerable<Item> roots, ILookup<string, Item> children)
    {
        double sum = 0, count = 0;
        var open = new Stack<Item>(roots);
        while (open.Count > 0)
        {
            var item = open.Pop();
            foreach (var child in children[item.Id.ToString()]) open.Push(child);
            if (!_items.TryGetValue(item.Template, out var template) || string.IsNullOrEmpty(template.Properties?.Caliber)) continue;
            if (template.Parent.ToString() != "5485a8684bdc2da71d8b4567" || template.Properties.PenetrationPower is not { } p) continue;  // rounds only
            var n = item.Upd?.StackObjectsCount ?? 1;
            (sum, count) = (sum + p * n, count + n);
        }
        return count > 0 ? sum / count : null;
    }
}
