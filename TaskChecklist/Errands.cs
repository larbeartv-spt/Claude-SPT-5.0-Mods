using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.Trading;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Utils;
using UnityEngine;

namespace TaskChecklist;

/// <summary>
/// Buys and packs, only after a press on a button. One step at a time: the next starts once the game has confirmed the last,
/// and the first problem stops it all.
/// </summary>
internal static class Errands
{
    private const float AnswerTimeout = 20;
    private static readonly Queue<(Need Need, Offer Offer, int Count)> ToBuy = new();
    private static string _paying;  // what the last purchase was paid with, to check that only the price was taken
    private static long _had;
    private static int _cost;
    private static readonly Queue<(Need Need, int Count)> ToPack = new();
    private static readonly List<string> NoRoom = new(), NoMoney = new();
    private static Il2CppSystem.Threading.Tasks.Task<IResult> _step;
    private static string _doing;
    private static float _since;
    private static int _bought, _packed, _buying;
    private static Offer _from;
    private static bool _packAfter;

    internal static bool Busy { get; private set; }
    internal static string Message { get; private set; }

    internal static void Forget() { if (!Busy) Message = null; }

    /// <summary>For one item, or without it for everything on this map.</summary>
    internal static void Pack(Need only = null)
    {
        if (Busy) return;
        Begin(false, only);
        QueuePacking();
    }

    /// <param name="agreed">What the button said it would cost. Nothing is bought if that is no longer true.</param>
    internal static void Buy(Need only, string agreed)
    {
        if (Busy || !Plugin.AllowBuying.Value) return;
        if (Price(only) != agreed)
        {
            Message = "The price changed, nothing was bought";
            Plugin.Logger.LogInfo($"Not bought: agreed to {agreed}, now {Price(only)}");
            return;
        }
        Begin(true, only);
        foreach (var need in Wanted)
            foreach (var (offer, count) in need.Buying) ToBuy.Enqueue((need, offer, count));
    }

    /// <summary>What buying this, or without it everything on this map, costs now.</summary>
    internal static string Price(Need only) => string.Join(" + ", (only == null ? Checklist.Here : [only]).SelectMany(n => n.Buying)
        .GroupBy(b => b.Offer.Money).Select(g => Offers.Sum(g.Key, g.Sum(b => b.Offer.Cost(b.Count)))));

    private static Need _only;
    private static IEnumerable<Need> Wanted => _only == null ? Checklist.Here : [_only];

    private static void Begin(bool buying, Need only)
    {
        _only = only;
        ToBuy.Clear();
        ToPack.Clear();
        NoRoom.Clear();
        NoMoney.Clear();
        (_step, _from, _bought, _packed, _packAfter, Busy, Message) = (null, null, 0, 0, buying, true, "Working...");
    }

    private static void QueuePacking()
    {
        foreach (var need in Wanted)
            if (need.ToTake > 0) ToPack.Enqueue((need, need.ToTake));
    }

    /// <param name="open">Whether the map screen is still up.</param>
    /// <returns>True when what you own has changed and the list must be made again.</returns>
    internal static bool Tick(bool open)
    {
        if (!Busy) return false;
        try { return Step(open); }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"Stopped while {_doing ?? "starting"}: {ex}");
            // The game may have paid already. If that can't be checked, don't buy anything else.
            var tooMuch = false;
            try { tooMuch = PaidTooMuch(); }
            catch (Exception e)
            {
                Plugin.AllowBuying.Value = false;
                Plugin.Logger.LogError($"Couldn't check what was paid, buying is switched off: {e}");
            }
            return Finish(tooMuch ? "Too much money was taken! Buying is switched off now" : "Stopped after an error, see the log");
        }
    }

    private static bool Step(bool open)
    {
        if (_step != null)
        {
            if (!_step.IsCompleted)
            {
                // Never tried again: the server may have done it even if the answer is late.
                if (Time.unscaledTime - _since <= AnswerTimeout) return false;
                return Finish(PaidTooMuch() ? "Too much money was taken! Buying is switched off now" : "Stopped, the game didn't answer");
            }
            if (PaidTooMuch()) return Finish("Too much money was taken! Buying is switched off now");
            var bad = _step.IsFaulted || _step.IsCanceled || _step.Result == null || _step.Result.Failed;
            if (bad)
            {
                Plugin.Logger.LogInfo($"Refused while {_doing}: {(_step.IsFaulted ? _step.Exception?.Message : _step.Result?.Error)}");
                if (_from == null) return Finish("The game refused a move");
                return Finish((_bought > 0 ? $"Bought {_bought}, then " : "") + $"{_from.Trader} refused. Is your stash full, or the offer gone?");
            }
            if (_from != null)
            {
                _from.Taken += _buying;
                _bought += _buying;
                _from = null;
            }
            _step = null;
            Plugin.Logger.LogInfo($"Done {_doing}");
        }
        if (!open) return Finish(null);

        var controller = Controller();
        if (controller == null) return Finish("Your inventory isn't ready, try again");

        if (ToBuy.Count > 0)
        {
            var (need, offer, count) = ToBuy.Dequeue();
            count = Math.Min(count, offer.Left);  // another item on the list may have used up the same offer
            if (count <= 0) return false;
            var cost = offer.Cost(count);
            var money = Money(controller, offer.Money, cost);
            if (money == null)
            {
                Plugin.Logger.LogInfo($"Not enough money for {count} x {offer.Item}: {Offers.Sum(offer.Money, cost)}");
                NoMoney.Add(Checklist.ItemName(need));
                return false;
            }
            if (money.Sum(m => (long)m.Count) != cost || money.Any(m => m.Count <= 0 || m.Count > m.Item.StackObjectsCount || m.Item.StringTemplateId != offer.Money))
                throw new InvalidOperationException($"the payment doesn't add up to {cost}, nothing was sent");
            if (offer.Flea != null) Flea.Forget(offer.Item);
            (_paying, _had, _cost) = (offer.Money, Total(controller, offer.Money), cost);
            Start($"buying {count} x {offer.Item} from {offer.Trader} for {Offers.Sum(offer.Money, cost)}",
                offer.Flea == null ? PatchConstants.BackEndSession.ConfirmPurchase(offer.TraderId, offer.Id, count, 0, money) : FromPlayer(offer, count, money));
            (_from, _buying) = (offer, count);
            return false;
        }
        if (_packAfter)
        {
            _packAfter = false;
            Checklist.Recount();
            QueuePacking();
            return false;
        }
        while (ToPack.Count > 0)
        {
            var (need, count) = ToPack.Dequeue();
            var item = (need.TaskItem ? Checklist.TaskItems(controller.Inventory.QuestStashItems) : Items(controller, EPlayerItems.Stash)).FirstOrDefault(i => need.Takes(i) && Checklist.IsLoose(i));
            if (item == null) continue;
            int had = item.StackObjectsCount;
            var move = Place(item, controller);
            if (move == null)
            {
                NoRoom.Add(Checklist.ItemName(need));
                Plugin.Logger.LogInfo($"No room on you for {item.StringTemplateId}");
                continue;
            }
            Start($"packing {had} x {item.StringTemplateId}", move);
            _packed += had;
            if (count > had) ToPack.Enqueue((need, count - had));
            return false;
        }
        var said = (_bought > 0 ? $"Bought {_bought}. " : "") + (_packed > 0 ? $"Packed {_packed}. " : "");
        if (NoRoom.Count > 0) said += $"No room for {string.Join(", ", NoRoom.Distinct().Take(3))}. ";
        if (NoMoney.Count > 0) said += $"Not enough money for {string.Join(", ", NoMoney.Distinct().Take(3))}.";
        return Finish(said == "" ? "Nothing to do" : said.Trim());
    }

    private static Il2CppSystem.Threading.Tasks.Task<IResult> FromPlayer(Offer offer, int count, Il2CppReferenceArray<TradingItemReference> money)
    {
        var pay = new Il2CppSystem.Collections.Generic.List<ItemReference>();
        foreach (var part in money)
        {
            // Both numbers are the price. The game sends ExistingCount as the payment: with the size of the stack there
            // (up to version 1.3.1) the whole stack was taken, whatever the price was.
            pay.Add(new ItemReference { Id = part.Item.Id, TemplateId = offer.Money, ExistingCount = part.Count, RequiredCount = part.Count });
        }
        var order = new CommoditiesToPurchase();
        order.Add(new CommodityToPurchase(offer.Flea.Cast<IExchangeable>(), count, pay));
        return PatchConstants.BackEndSession.RagfairPurchaseOffers(order);
    }

    private static void Start(string doing, Il2CppSystem.Threading.Tasks.Task<IResult> step)
    {
        if (step == null) throw new InvalidOperationException("the game gave no answer to wait for");
        (_doing, _step, _since) = (doing, step, Time.unscaledTime);
        Plugin.Logger.LogInfo($"Started {doing}");
    }

    private static bool Finish(string message)
    {
        ToBuy.Clear();
        ToPack.Clear();
        _paying = null;
        if (_from != null) Offers.Forget();  // a purchase that failed or gave no answer
        (_step, Busy, Message) = (null, false, message);
        Plugin.Logger.LogInfo($"Errand over: {message ?? "the map screen closed"}");
        return true;
    }

    private static InventoryController Controller()
    {
        var app = Singleton<ClientApplication<IEftSession>>.Instantiated ? Singleton<ClientApplication<IEftSession>>.Instance : null;
        var controller = app?.TryCast<TarkovApplication>()?._menuOperation?.InventoryController;
        return controller?.Inventory?.Stash == null || controller.Inventory.Equipment == null ? null : controller;
    }

    private static List<Item> Items(InventoryController controller, EPlayerItems where) => Checklist.Items(controller.Inventory, where);

    /// <summary>Compares what you have now with what you had before the last purchase. If more than the price is gone, buying is switched off for good.</summary>
    private static bool PaidTooMuch()
    {
        if (_paying == null) return false;
        var controller = Controller();
        if (controller == null)
        {
            Plugin.Logger.LogError($"Couldn't check what was paid while {_doing}");
            return false;
        }
        var (money, paid, cost) = (_paying, _had - Total(controller, _paying), _cost);
        _paying = null;
        Plugin.Logger.LogInfo($"[diag] Paid {paid:N0} of {money}, the price was {cost:N0}");
        if (paid <= cost) return false;
        Plugin.AllowBuying.Value = false;
        Plugin.Logger.LogError($"That took {paid - cost:N0} more than the price. Buying is switched off, please report this.");
        return true;
    }

    private static long Total(InventoryController controller, string money) =>
        Items(controller, EPlayerItems.Stash).Where(i => i.StringTemplateId == money).Sum(i => (long)i.StackObjectsCount);

    /// <summary>Enough stacks of this money from the stash, smallest first; null if there isn't enough.</summary>
    private static Il2CppReferenceArray<TradingItemReference> Money(InventoryController controller, string money, int cost)
    {
        var pay = new List<TradingItemReference>();
        foreach (var stack in Items(controller, EPlayerItems.Stash).Where(i => i.StringTemplateId == money && Checklist.IsLoose(i)).OrderBy(i => i.StackObjectsCount))
        {
            var part = Math.Min(cost, stack.StackObjectsCount);
            pay.Add(new TradingItemReference(stack, part, 0));
            cost -= part;
            if (cost <= 0) return new Il2CppReferenceArray<TradingItemReference>(pay.ToArray());
        }
        return null;
    }

    /// <summary>Starts the move to the first free place on you: special slots, then an empty weapon slot, then the bags. Null if there is none.</summary>
    private static Il2CppSystem.Threading.Tasks.Task<IResult> Place(Item item, InventoryController controller)
    {
        if (item.QuestItem)  // these only fit in the task item tab on you
        {
            var tab = controller.Inventory.QuestRaidItems?.Grid;
            return tab?.FindLocationForItem(item) is { } free ? Move(item, free, controller) : null;
        }
        var worn = controller.Inventory.Equipment;
        var pockets = worn.GetSlot(EquipmentSlot.Pockets)?.ContainedItem?.TryCast<CompoundItem>();
        var slots = new List<Slot>();
        if (pockets?.Slots != null) slots.AddRange(pockets.Slots);
        if (item.TryCast<Weapon>() != null)
            slots.AddRange([worn.GetSlot(EquipmentSlot.FirstPrimaryWeapon), worn.GetSlot(EquipmentSlot.SecondPrimaryWeapon), worn.GetSlot(EquipmentSlot.Holster)]);
        foreach (var slot in slots)
            if (slot != null && slot.ContainedItem == null && !slot.Locked && slot.CheckCompatibility(item) && Move(item, slot.CreateItemAddress(), controller) is { } step) return step;

        // A flare can't be used from the backpack.
        EquipmentSlot[] bags = item.StringTemplateId is Checklist.YellowFlare or Checklist.RedFlare
            ? [EquipmentSlot.Pockets, EquipmentSlot.TacticalVest]
            : [EquipmentSlot.Backpack, EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.SecuredContainer];
        foreach (var name in bags)
        {
            var bag = worn.GetSlot(name)?.ContainedItem?.TryCast<CompoundItem>();
            if (bag?.Grids == null) continue;
            foreach (var grid in bag.Grids)
                if (grid.CheckCompatibility(item) && grid.FindLocationForItem(item) is { } to && Move(item, to, controller) is { } step) return step;
        }
        return null;
    }

    private static Il2CppSystem.Threading.Tasks.Task<IResult> Move(Item item, ItemAddress to, InventoryController controller)
    {
        var move = ItemManipulator.Move(item, to, controller, true);  // a trial run; the next line does it
        return move.Failed ? null : controller.TryRunNetworkTransaction(move, null);
    }
}
