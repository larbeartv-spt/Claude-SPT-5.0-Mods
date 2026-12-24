using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Trading;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Utils;
using UnityEngine;

namespace TaskChecklist;

/// <summary>One thing a trader, or with Flea set another player, sells you for plain money.</summary>
internal record Offer(string TraderId, string Trader, string Id, string Item, string Money, double Price, int Stock = int.MaxValue, EFT.UI.Ragfair.Offer Flea = null)
{
    /// <summary>How many of Stock you have bought since the list came in.</summary>
    internal int Taken;
    /// <summary>When the trader gets new stock, in seconds since 1970.</summary>
    internal int Restock;
    internal int Left => Math.Max(0, Stock - Taken);

    internal int Cost(int count) => (int)Math.Ceiling(Price * count - 0.0001);
}

/// <summary>What the traders sell. The server only lists what you have unlocked, so all of it can be bought.</summary>
internal static class Offers
{
    internal const string Rub = "5449016a4bdc2d6f028b456f", Usd = "5696686a4bdc2da3298b456a", Eur = "569668774bdc2da2298b4568";
    private const string Fence = "579dc571d53a0658a154fbec";
    private const float KeepFor = 300, AnswerTimeout = 15, AskAgain = 3;

    private static readonly List<Offer> All = new();
    private static readonly List<(Trader Trader, Il2CppSystem.Threading.Tasks.Task<Result<TraderAssortment>> Task)> Asked = new();
    private static float _askedAt = -KeepFor;
    private static bool _stale;

    internal static bool Loading => Asked.Count > 0;

    /// <summary>What you may still buy can have changed: ask again soon.</summary>
    internal static void Forget() => _stale = true;

    /// <summary>Asks every trader for their list, unless that was done a moment ago.</summary>
    internal static void Refresh(IEftSession session, float now)
    {
        if (Loading || now - _askedAt < (_stale ? AskAgain : KeepFor)) return;
        (_askedAt, _stale) = (now, false);
        All.Clear();
        foreach (var trader in session.Traders.ToManagedList())
        {
            if (trader?.Settings == null || trader.Id == Fence || trader.Settings.AvailableInRaid) continue;
            if (trader.Info is not { } info || !info.Available || info.Disabled || !info.Unlocked) continue;
            Asked.Add((trader, session.GetTraderAssortment(trader.Id)));
        }
    }

    /// <summary>True once, when the last answer is in.</summary>
    internal static bool Collect(float now)
    {
        if (!Loading) return false;
        var late = now - _askedAt > AnswerTimeout;
        for (var i = Asked.Count - 1; i >= 0; i--)
        {
            var (trader, task) = Asked[i];
            if (task != null && !task.IsCompleted && !late) continue;
            Asked.RemoveAt(i);
            try { Read(trader, task); }
            catch (Exception ex) { Plugin.Logger.LogError($"Couldn't read what {trader.LocalizedName} sells: {ex}"); }
        }
        if (Loading) return false;
        Plugin.Logger.LogInfo($"Traders: {All.Count} offers for plain money, {All.Count(o => o.Stock < int.MaxValue)} with a limit, {All.Count(o => o.Left == 0)} used up");
        return true;
    }

    private static void Read(Trader trader, Il2CppSystem.Threading.Tasks.Task<Result<TraderAssortment>> task)
    {
        var goods = task == null || !task.IsCompleted || task.IsFaulted || task.IsCanceled ? null : task.Result?.Value;
        if (goods?.Items == null || goods.BarterScheme == null)
        {
            Plugin.Logger.LogInfo($"{trader.LocalizedName} sent no list");
            return;
        }
        foreach (var item in goods.Items)
        {
            if (item == null || item.slotId != "hideout") continue;  // parts of something else
            var id = item._id.ToString();
            if (goods.LoyaltyLevelItems != null && goods.LoyaltyLevelItems.TryGetValue(id, out var level) && level > trader.LoyaltyLevel) continue;
            if (!goods.BarterScheme.TryGetValue(id, out var ways) || ways == null || ways.Count == 0) continue;
            var way = ways[0];
            if (way == null || way.Count != 1) continue;  // a swap for several things
            var (money, price) = (way[0]._tpl, way[0].count);
            if (money is Rub or Usd or Eur && price > 0) All.Add(new Offer(trader.Id, trader.LocalizedName, id, item._tpl.ToString(), money, price, Stock(item.upd?.JToken)) { Restock = goods.NextResupply });
        }
    }

    /// <summary>How many the trader still sells you before new stock comes in.</summary>
    private static int Stock(Newtonsoft.Json.Linq.JToken about)
    {
        if (about == null) return int.MaxValue;
        var stock = about.SelectToken("UnlimitedCount")?.ToString() is "True" or "true" ? int.MaxValue : Number(about, "StackObjectsCount") ?? int.MaxValue;
        var max = Number(about, "BuyRestrictionMax") ?? 0;
        if (max <= 0) return stock;
        // The server gives these two editions a fifth more, rounded down, and leaves it to the game to know that.
        if (PatchConstants.BackEndSession?.Profile?.Info?.GameVersion is "edge_of_darkness" or "unheard_edition") max = (int)Math.Floor(max * 1.2);
        return Math.Clamp(max - (Number(about, "BuyRestrictionCurrent") ?? 0), 0, stock);
    }

    private static int? Number(Newtonsoft.Json.Linq.JToken about, string name)
        => double.TryParse(about.SelectToken(name)?.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) ? (int)Math.Min(n, int.MaxValue) : null;

    /// <summary>A trader who sells one of these, but no more to you until new stock comes in. Null if there is none.</summary>
    internal static string UsedUp(string[] items)
    {
        var offer = All.Where(o => o.Left == 0 && items.Contains(o.Item)).OrderBy(o => o.Restock).FirstOrDefault();
        if (offer == null) return null;
        var wait = DateTimeOffset.FromUnixTimeSeconds(offer.Restock) - DateTimeOffset.UtcNow;
        var when = wait.TotalMinutes < 1 ? "soon" : wait.TotalHours < 1 ? $"in {wait.Minutes}m" : $"in {(int)wait.TotalHours}h {wait.Minutes}m";
        return $"{offer.Trader} limit reached, restock {when}";
    }

    /// <summary>The cheapest way to buy this many of any of these items. Can be several offers, or fewer items than asked for.</summary>
    internal static List<(Offer Offer, int Count)> Plan(string[] items, int count)
    {
        var plan = new List<(Offer, int)>();
        foreach (var offer in All.Where(o => items.Contains(o.Item)).Concat(Flea.For(items)).OrderBy(o => o.Price * Roughly(o.Money)))
        {
            if (count <= 0) break;
            var part = Math.Min(count, offer.Left);
            if (part <= 0) continue;
            plan.Add((offer, part));
            count -= part;
        }
        return plan;
    }

    /// <summary>About what one is worth in roubles, only to compare prices.</summary>
    private static double Roughly(string money) => money switch { Usd => 122, Eur => 129, _ => 1 };

    internal static string Sum(string money, int amount) => money switch { Usd => $"${amount:N0}", Eur => $"€{amount:N0}", _ => $"₽{amount:N0}" };
}
