using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.UI.Ragfair;
using SPTushonka.Reflection.Il2Cpp;

namespace TaskChecklist;

/// <summary>Asks the flea market what other players want for the items you lack. One question at a time.</summary>
internal static class Flea
{
    private const float KeepFor = 300, RetryAfter = 30, AnswerTimeout = 15;
    private const int AlternativesAsked = 4, OffersAsked = 30, SortByPrice = 5, OnlyPlayers = 2;

    private static readonly Dictionary<string, (float At, List<Offer> Offers)> Known = new();
    private static readonly Queue<string> ToAsk = new();
    private static Il2CppSystem.Threading.Tasks.Task<Result<OffersList>> _task;
    private static readonly HashSet<string> Failed = new();  // no answer, which is not the same as no offers
    private static string _asking;
    private static float _askedAt;

    internal static bool Loading => _task != null || ToAsk.Count > 0;

    internal static bool NoAnswer(string[] items) => items.Any(Failed.Contains);

    internal static IEnumerable<Offer> For(string[] items) => items.Where(Known.ContainsKey).SelectMany(i => Known[i].Offers);

    /// <summary>The offers for this item have changed: ask again next time.</summary>
    internal static void Forget(string item) => Known.Remove(item);

    /// <returns>True when new offers are in and the list must be made again.</returns>
    internal static bool Tick(IEftSession session, float now)
    {
        if (!Plugin.UseFlea.Value || session?.RagFair is not { Available: true })
        {
            ToAsk.Clear();
            _task = null;
            return false;
        }
        if (_task != null)
        {
            var late = now - _askedAt > AnswerTimeout;
            if (!_task.IsCompleted && !late) return false;
            List<Offer> offers = null;
            try { if (_task.IsCompleted) offers = Read(_asking, _task); }
            catch (Exception ex) { Plugin.Logger.LogError($"Couldn't read the flea offers for {_asking}: {ex}"); }
            if (late) Plugin.Logger.LogInfo($"The flea market gave no answer for {_asking}");
            if (offers == null) Failed.Add(_asking);
            else Failed.Remove(_asking);
            Known[_asking] = (offers == null ? now - KeepFor + RetryAfter : now, offers ?? new());
            _task = null;
            if (ToAsk.Count == 0) return true;
        }
        if (ToAsk.Count == 0)
            foreach (var need in Checklist.All.Where(n => n.ToBuy > 0))
                foreach (var item in need.Items.Take(AlternativesAsked))
                    if (!ToAsk.Contains(item) && (!Known.TryGetValue(item, out var old) || now - old.At > KeepFor)) ToAsk.Enqueue(item);
        if (ToAsk.Count == 0) return false;

        (_asking, _askedAt) = (ToAsk.Dequeue(), now);
        // Page, how many, by price, cheapest first, any money, price, amount and condition, no swaps, players only, nothing broken.
        _task = session.GetOffers(0, OffersAsked, SortByPrice, false, 0, 0, 0, 0, 0, 0, 100, false, true, OnlyPlayers, true, _asking, "", "", new Il2CppSystem.Collections.Generic.Dictionary<string, int>(), 0, false);  // the server fails without the empty list
        return false;
    }

    private static List<Offer> Read(string item, Il2CppSystem.Threading.Tasks.Task<Result<OffersList>> task)
    {
        var list = new List<Offer>();
        var found = task.IsFaulted || task.IsCanceled ? null : task.Result?.Value?.offers;
        if (found == null)
        {
            Plugin.Logger.LogInfo($"The flea market sent no list for {item}: {(task.IsFaulted ? task.Exception?.Message : task.Result?.Error)}");
            return null;
        }
        foreach (var offer in found)
        {
            if (offer?.Item == null || offer.Item.StringTemplateId != item || offer.Locked || offer.NotAvailable || offer.Expired || offer.LimitsReached) continue;
            if (offer.Requirements is not { Length: 1 } price || offer.CurrentItemCount <= 0) continue;
            var money = price[0].TemplateId;
            if (money is not (Offers.Rub or Offers.Usd or Offers.Eur) || price[0].PreciseCount <= 0) continue;
            if (offer.SellInOnePiece && offer.CurrentItemCount > 1) continue;  // a whole lot for one price
            list.Add(new Offer(null, "flea", offer.Id, item, money, price[0].PreciseCount, offer.CurrentItemCount, offer));
        }
        Plugin.Logger.LogInfo($"Flea: {found.Length} offers for {item}, {list.Count} usable{(list.Count > 0 ? $", from {list.Min(o => o.Price):N0} to {list.Max(o => o.Price):N0}" : "")}");
        return list;
    }
}
